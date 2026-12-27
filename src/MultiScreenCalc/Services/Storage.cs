using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using MultiScreenCalc.Models;

namespace MultiScreenCalc.Services;

/// <summary>Reads and writes settings, the autosave and named sessions under %APPDATA%\MultiScreenCalc.</summary>
public static class Storage
{
    public const string SessionExtension = ".mscalc";

    /// <summary>Data folder; MULTISCREENCALC_DATA overrides it (handy for testing or a portable setup).</summary>
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("MULTISCREENCALC_DATA") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MultiScreenCalc");

    /// <summary>True when MULTISCREENCALC_DATA gives the data folder (a test copy, for updates).</summary>
    public static bool IsCustomRoot { get; } = Environment.GetEnvironmentVariable("MULTISCREENCALC_DATA") is { Length: > 0 };

    public static string SessionsDir => Path.Combine(Root, "Sessions");
    public static string AutosavePath => Path.Combine(Root, "autosave.json");
    public static string SettingsPath => Path.Combine(Root, "settings.json");

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>Null when there's no such file, or it can't be read (<paramref name="what"/> says in the log what it was).</summary>
    public static T? ReadJson<T>(string path, string what) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex)
        {
            Log.Warn(what + " couldn't be read", ex);
            return null;
        }
    }

    public static void WriteJson<T>(string path, T value)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Pretty));
        File.Move(tmp, path, true);
    }

    public static AppSettings? LoadSettings() => ReadJson<AppSettings>(SettingsPath, "The settings");
    public static void SaveSettings(AppSettings s) => WriteJson(SettingsPath, s);

    public static SessionState? LoadAutosave() => ReadSessionFile(AutosavePath);
    public static void SaveAutosave(SessionState s) => WriteJson(AutosavePath, s);

    public static SessionState? ReadSessionFile(string path)
    {
        string what = path == AutosavePath ? "The autosave" : "A session file"; // (never its name)
        var st = ReadJson<SessionState>(path, what);
        if (st is { Screens: null }) Log.Warn(what + " has no screens in it");
        return st?.Screens == null ? null : st;
    }

    public static void WriteSessionFile(string path, SessionState st) => WriteJson(path, st);

    public static string SessionPath(string name) => Path.Combine(SessionsDir, SafeFileName(name) + SessionExtension);

    public static bool SessionExists(string name) => File.Exists(SessionPath(name));

    public static void SaveSession(SessionState st)
    {
        if (string.IsNullOrWhiteSpace(st.Name)) throw new InvalidOperationException("A session needs a name.");
        st.SavedAt = DateTime.Now;
        st.Dirty = false;
        WriteJson(SessionPath(st.Name), st);
    }

    public static List<SessionInfo> ListSessions()
    {
        var list = new List<SessionInfo>();
        if (!Directory.Exists(SessionsDir)) return list;
        foreach (string path in Directory.GetFiles(SessionsDir, "*" + SessionExtension))
        {
            var st = ReadSessionFile(path);
            if (st == null) continue;
            list.Add(new SessionInfo
            {
                Name = string.IsNullOrWhiteSpace(st.Name) ? Path.GetFileNameWithoutExtension(path) : st.Name!,
                Path = path,
                Modified = File.GetLastWriteTime(path),
                ScreenCount = st.Screens.Count,
            });
        }
        return list.OrderByDescending(s => s.Modified).ToList();
    }

    public static void RenameSession(string path, string newName)
    {
        var st = ReadSessionFile(path) ?? throw new IOException("The session file could not be read.");
        string target = SessionPath(newName);
        bool sameFile = string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(target)) throw new IOException($"A session named “{newName}” already exists.");
        st.Name = newName;
        WriteJson(target, st);
        if (!sameFile) File.Delete(path);
    }

    public static string SafeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (char c in name.Trim()) sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        string s = sb.ToString().TrimEnd('.', ' ');
        return s.Length == 0 ? "Session" : s;
    }
}
