using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiScreenCalc.Services;

/// <summary>
/// Keeps personal details out of the log. Every line is masked before it is written, and everything once more when the
/// logs are saved to a file. A path keeps only its drive and file type (C:\Users\Anna\Taxes.mscalc → C:\…\*.mscalc).
/// Also masked: the names of the user and this PC, email and IP addresses, account IDs, coordinates, web addresses other
/// than GitHub's, and what the user typed when an error message quotes it. The app itself never logs calculations, or
/// the names of screens and sessions.
/// </summary>
internal static class LogPrivacy
{
    public const string UserMark = "<user>", PcMark = "<pc>", NameMark = "<name>", EmailMark = "<email>", IpMark = "<ip>",
        AccountMark = "<account>", LocationMark = "<location>", ShareMark = "<share>", AddressMark = "<address>";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string PathStart = @"(?:file:/+)?(?:\\\\\?\\)?(?:[A-Z]:[\\/]|\\\\(?=[^\\\s]))";

    // A path in quotes, up to the last quote on the line: names may hold apostrophes themselves ('C:\Bob's\a.txt').
    // Or one without quotes, up to a character no path can hold.
    private static readonly Regex AnyPath = new(
        @"(?<q>['""])(?<p>" + PathStart + @"[^\r\n]*)\k<q>|(?<![A-Z])(?!\\\\<)(?<p>" + PathStart + @"[^\r\n""<>|*?:]*)", Options);

    // A path masked before stays as it is (and nothing else does: a real name may hold "…" too)
    private static readonly Regex MaskedPath = new(@"^(?:[A-Z]:|\\\\<share>)\\(?:…(?:\\(?:\*\.[a-z0-9]{1,8})?)?)?$", RegexOptions.CultureInvariant);

    // A file name on its own in quotes ('Taxes.mscalc'), but not a type's name or one of this app's own files
    private static readonly Regex QuotedName = new(
        @"(?<q>['""])(?!(?:System|Microsoft|Windows|MS|MultiScreenCalc|PresentationFramework|PresentationCore|WindowsBase)\.)(?<n>[^'""\r\n*]*\.(?<x>[A-Z0-9]{1,8}))\k<q>", Options);

    // Curly quotes are what the app puts around the names of screens and sessions
    private static readonly Regex CurlyQuoted = new("“[^”\r\n]*”", Options);

    // "The input string '12.50' was not in a correct format": what was typed
    private static readonly Regex InputString = new(@"(?<=\bstring )'[^\r\n]*'(?= was not)", Options);

    private static readonly Regex Email = new(@"[A-Z0-9._%+-]+@[A-Z0-9-]+(?:\.[A-Z0-9-]+)*\.[A-Z]{2,}", Options);
    private static readonly Regex Sid = new(@"\bS-1-(?:5-21|12-1)-[\d-]+", Options);

    // Hosts other than GitHub's (a company's proxy, say), in a web address or as "(host:port)" the way .NET writes it
    private const string OtherHost = @"(?!(?:[\w.-]+\.)?(?:github\.com|githubusercontent\.com)(?![\w.-])|localhost\b|127\.0\.0\.1\b|\[::1\])";
    private static readonly Regex WebAddress = new(@"\bhttps?://(?:[^\s/'""<>@]*@)?" + OtherHost + @"[^\s'""<>)]+", Options);
    private static readonly Regex HostAndPort = new(@"\(" + OtherHost + @"[\w.-]+:\d{1,5}\)", Options);

    // Not a version number (1.5.0.0, Version=10.0.0.0) and not this PC itself (127.x.x.x)
    private static readonly Regex Ipv4 = new(
        @"(?<![\w.-])(?<!version[\s=:]*)(?!127\.)(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?!\w|\.\d)", Options);
    private static readonly Regex Ipv6 = new(
        @"(?<![\w:.])(?!::1(?![\w:]))(?:(?:[0-9A-F]{1,4}:){7}[0-9A-F]{1,4}|(?:[0-9A-F]{1,4}:){0,6}[0-9A-F]{0,4}::(?:[0-9A-F]{1,4}:){0,6}[0-9A-F]{1,4})(?:%\w+)?(?![\w:]|\.\d)", Options);
    private static readonly Regex Coordinates = new(@"(?<![\w.])-?\d{1,3}\.\d{3,}\s*,\s*-?\d{1,3}\.\d{3,}(?![\w.])", Options);

    // Words too common to mask as a name: a user called "calc" mustn't make the log unreadable
    private static readonly HashSet<string> CommonWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "user", "users", "admin", "administrator", "owner", "guest", "default", "public", "windows", "microsoft", "system", "desktop",
        "app", "the", "and", "error", "warn", "info", "multi", "screen", "calc", "calculator", "multiscreencalc", "github",
    };

    private static readonly Lazy<(Regex Pattern, string Mark)[]> Names = new(ThisUsersNames);

    /// <summary>The text with the personal details in it masked, line by line.</summary>
    public static string Scrub(string? text) => Scrub(text, Names.Value);

    public static string Scrub(string? text, (Regex Pattern, string Mark)[] names)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Contains('\n') ? string.Join('\n', text.Split('\n').Select(line => ScrubLine(line, names))) : ScrubLine(text, names);
    }

    private static string ScrubLine(string line, (Regex Pattern, string Mark)[] names)
    {
        try
        {
            line = InputString.Replace(line, "'…'");
            line = CurlyQuoted.Replace(line, "“…”");
            line = AnyPath.Replace(line, m => m.Groups["q"].Value + HidePath(m.Groups["p"].Value) + (m.Groups["q"].Success ? m.Groups["q"].Value : m.Value.EndsWith(' ') ? " " : ""));
            line = QuotedName.Replace(line, m => $"{m.Groups["q"].Value}*.{m.Groups["x"].Value}{m.Groups["q"].Value}");
            line = WebAddress.Replace(line, AddressMark);
            line = HostAndPort.Replace(line, $"({AddressMark})");
            line = Sid.Replace(line, AccountMark);
            line = Email.Replace(line, EmailMark);
            line = Coordinates.Replace(line, LocationMark);
            line = Ipv4.Replace(line, IpMark);
            line = Ipv6.Replace(line, IpMark);
            foreach (var (pattern, mark) in names) line = pattern.Replace(line, mark);
            return line;
        }
        catch (Exception)
        {
            return "(a line that couldn't be checked for personal details was left out)"; // never let through as it is
        }
    }

    /// <summary>C:\Users\Anna\Taxes.mscalc → C:\…\*.mscalc</summary>
    private static string HidePath(string path)
    {
        string clean = path.Trim();
        if (MaskedPath.IsMatch(clean)) return clean;
        if (clean.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) clean = clean[5..].TrimStart('/');
        if (clean.StartsWith(@"\\?\", StringComparison.Ordinal)) clean = clean[4..];
        bool drive = clean.Length >= 2 && clean[1] == ':';
        string root = drive ? char.ToUpperInvariant(clean[0]) + ":" : @"\\" + ShareMark;
        if (drive && clean.Length <= 3) return root + @"\";
        var type = Regex.Match(clean, @"[^\\/]\.([A-Za-z0-9]{1,8})\W*$");
        return root + @"\…" + (type.Success ? @"\*." + type.Groups[1].Value.ToLowerInvariant() : "");
    }

    /// <summary>What to mask as whole words (words of one or two letters and common ones are left alone).</summary>
    public static (Regex, string)[] NamesFor(params (string? Word, string Mark)[] words) =>
        words.Select(w => (Word: w.Word?.Trim() ?? "", w.Mark))
             .Where(w => w.Word.Length >= 3 && !CommonWords.Contains(w.Word))
             .OrderByDescending(w => w.Word.Length) // "Anna Smith" before "Anna"
             .Select(w => (new Regex(@"(?<!\w)" + Regex.Escape(w.Word) + @"(?!\w)", Options), w.Mark))
             .ToArray();

    private static (Regex, string)[] ThisUsersNames()
    {
        var words = new List<(string?, string)>();
        void Add(Func<string?> word, string mark)
        {
            try { words.Add((word(), mark)); } catch (Exception) { /* the other masks still apply */ }
        }
        Add(() => Environment.UserName, UserMark);
        Add(() => Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), UserMark);
        Add(() => Environment.MachineName, PcMark);
        Add(() => Environment.UserDomainName, PcMark);
        string? full = null;
        Add(() => full = FullName(), NameMark);
        foreach (string part in (full ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) words.Add((part, NameMark));
        return NamesFor(words.ToArray());
    }

    /// <summary>The account's full name ("Anna Smith"), if Windows knows it.</summary>
    private static string? FullName()
    {
        var buffer = new StringBuilder(256);
        uint size = 256;
        return GetUserNameExW(3, buffer, ref size) ? buffer.ToString() : null;
    }

    [DllImport("secur32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool GetUserNameExW(int format, StringBuilder name, ref uint size);
}
