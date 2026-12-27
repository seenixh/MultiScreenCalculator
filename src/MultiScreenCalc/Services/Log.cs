using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;

namespace MultiScreenCalc.Services;

/// <summary>
/// The app's log (app.log in the data folder): errors and crashes with their details, warnings, and what updates do.
/// Never what's on the screens: no calculations, and no names of screens or sessions.
/// </summary>
internal static class Log
{
    private static LogFile? _file;
    private static bool _problemsOnly;

    /// <summary>Starts the log. A copy that doesn't save (a demo, a screenshot) only notes problems in it.</summary>
    public static void Start(string folder, bool problemsOnly)
    {
        if (_file != null) return;
        _problemsOnly = problemsOnly;
        _file = new LogFile(folder);
        if (problemsOnly) return;
        _file.TakeOver("error.log"); // versions up to 1.5.0 kept two logs, without masking them
        _file.TakeOver("updates.log");
    }

    public static void Info(string message)
    {
        if (!_problemsOnly) _file?.Write("INFO", message);
    }

    /// <summary>Something that didn't work, and that the app deals with.</summary>
    public static void Warn(string message, Exception? ex = null) => _file?.Write("WARN", ex == null ? message : $"{message}: {Describe(ex)}");

    /// <summary>Something that shouldn't happen, with where it happened.</summary>
    public static void Error(string message, Exception? ex = null) => _file?.Write("ERROR", ex == null ? message : $"{message}: {ex}");

    /// <summary>Waits (briefly) until everything noted so far is in the file.</summary>
    public static void Flush(int milliseconds = 1500) => _file?.Flush(milliseconds);

    /// <summary>The whole log, oldest first.</summary>
    public static string ReadAll() => _file?.ReadAll() ?? "";

    private static string Describe(Exception ex)
    {
        string text = $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}";
        return ex.InnerException is { } inner ? $"{text} ← {Describe(inner)}" : text;
    }
}

/// <summary>
/// A log file that can't grow without end: at its size limit it becomes app.log.old (replacing the one before) and a new
/// one is started. Lines are masked (<see cref="LogPrivacy"/>) and written on a thread of their own, so logging never
/// holds up the calculator. Several copies of the calculator can write to the same one.
/// </summary>
internal sealed class LogFile
{
    public const string FileName = "app.log";
    private const int MaxMessage = 16 * 1024;

    private readonly BlockingCollection<Action> _work = new(10_000);
    private readonly string _folder;
    private readonly long _maxBytes;
    private readonly Func<string, string> _mask;
    private string? _last;
    private int _repeats;

    public LogFile(string folder, long maxBytes = 512 * 1024, Func<string, string>? mask = null)
    {
        _folder = folder;
        _maxBytes = maxBytes;
        _mask = mask ?? LogPrivacy.Scrub;
        new Thread(() => { foreach (var step in _work.GetConsumingEnumerable()) Try(step); }) { IsBackground = true, Name = "Log" }.Start();
    }

    public string FilePath => Path.Combine(_folder, FileName);
    public string OldPath => FilePath + ".old";

    public void Write(string level, string message)
    {
        DateTime now = DateTime.Now;
        if (message.Length > MaxMessage) message = message[..MaxMessage] + " … (cut short)";
        _work.TryAdd(() =>
        {
            string line = $"[{level}] {message}";
            if (line == _last) { _repeats++; return; } // the same problem over and over takes one line, not the whole log
            WriteRepeats();
            _last = line;
            Append($"{now:yyyy-MM-dd HH:mm:ss} #{Environment.ProcessId} {line}");
        });
    }

    /// <summary>Waits until everything written so far is in the file. False when that takes too long.</summary>
    public bool Flush(int milliseconds)
    {
        var done = new ManualResetEventSlim();
        return _work.TryAdd(() => { try { WriteRepeats(); } finally { done.Set(); } }) && done.Wait(milliseconds);
    }

    public string ReadAll()
    {
        Flush(3000);
        return Read(OldPath) + Read(FilePath);
    }

    /// <summary>Moves what an earlier version's log says (its last part) into this one, masked, and removes that log.</summary>
    public void TakeOver(string oldLog) => _work.TryAdd(() => OneAtATime(() =>
    {
        string path = Path.Combine(_folder, oldLog);
        if (!File.Exists(path)) return;
        string text = Read(path);
        if (text.Length == 0 && new FileInfo(path).Length > 0) return; // can't be read now: next time
        text = Tail(text, (int)Math.Min(64 * 1024, _maxBytes / 4));
        Append($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [INFO] From {oldLog}, kept by an earlier version:{Environment.NewLine}{text.TrimEnd()}{Environment.NewLine}(end of {oldLog})");
        File.Delete(path);
    }));

    private void WriteRepeats()
    {
        if (_repeats == 0) return;
        int n = _repeats;
        _repeats = 0;
        Append($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} #{Environment.ProcessId} (the line above came {n} more time{(n == 1 ? "" : "s")})");
    }

    private void Append(string text)
    {
        string masked = _mask(text) + Environment.NewLine;
        OneAtATime(() =>
        {
            Directory.CreateDirectory(_folder);
            if (new FileInfo(FilePath) is { Exists: true } f && f.Length + Encoding.UTF8.GetByteCount(masked) > _maxBytes)
                File.Move(FilePath, OldPath, overwrite: true);
            File.AppendAllText(FilePath, masked);
        });
    }

    /// <summary>Not while another copy of the calculator is at the log.</summary>
    private static void OneAtATime(Action step)
    {
        using var others = new Mutex(false, "MultiScreenCalculator-Log");
        bool mine;
        try { mine = others.WaitOne(1000); }
        catch (AbandonedMutexException) { mine = true; }
        try { step(); }
        finally { if (mine) others.ReleaseMutex(); }
    }

    private static void Try(Action step)
    {
        try { step(); }
        catch (Exception) { /* a log that can't be written mustn't take the calculator down */ }
    }

    /// <summary>The last part of a long text, from the start of a line (half a path or a name wouldn't be masked).</summary>
    public static string Tail(string text, int most)
    {
        if (text.Length <= most) return text;
        int line = text.IndexOf('\n', text.Length - most);
        return line < 0 ? "" : text[(line + 1)..];
    }

    public static string Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return "";
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }
}
