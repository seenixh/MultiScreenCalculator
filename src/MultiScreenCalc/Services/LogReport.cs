using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MultiScreenCalc.Services;

/// <summary>
/// The logs in one text file: what this copy is and how it's set up, then the app's log and the logs of the installers
/// that updates ran. Everything in it is masked for personal details (see <see cref="LogPrivacy"/>).
/// </summary>
internal static class LogReport
{
    /// <summary>"MultiScreenCalculator-logs-2026-12-26-1840.txt"</summary>
    public static string FileName => $"MultiScreenCalculator-logs-{DateTime.Now:yyyy-MM-dd-HHmm}.txt";

    public static void Save(string path, IEnumerable<string> setup)
    {
        var about = new List<string> { CopyText, WindowsText };
        about.AddRange(setup);
        File.WriteAllText(path, Build(about, Log.ReadAll(), InstallerLogs()), new UTF8Encoding(true));
    }

    public static string Build(IEnumerable<string> about, string log, IEnumerable<(string Name, string Text)> installers)
    {
        var text = new StringBuilder();
        text.AppendLine($"{AppInfo.Name} logs, saved {DateTime.Now:yyyy-MM-dd HH:mm}");
        text.AppendLine("Personal details are masked: marks such as " + string.Join(", ", LogPrivacy.UserMark, LogPrivacy.PcMark, LogPrivacy.EmailMark, LogPrivacy.IpMark) +
                        " stand in for them, and files are");
        text.AppendLine(@"shown only by drive and type (C:\…\*.mscalc). Calculations, and the names of screens and sessions, are never logged.");
        text.AppendLine();
        text.AppendLine("== This copy ==");
        foreach (string line in about) text.AppendLine(line);
        text.AppendLine();
        text.AppendLine("== The app's log (oldest first) ==");
        text.AppendLine(log.Trim() is { Length: > 0 } lines ? lines : "(empty)");
        foreach (var (name, content) in installers)
        {
            text.AppendLine();
            text.AppendLine($"== {name} ==");
            text.AppendLine(content.Trim());
        }
        return LogPrivacy.Scrub(text.ToString()); // the log is masked already; the installers' own logs aren't
    }

    /// <summary>What Windows this is: "Windows 11 25H2 (build 26200.1234), X64".</summary>
    public static string WindowsText
    {
        get
        {
            Version v = Environment.OSVersion.Version;
            string name = v.Major == 10 ? v.Build >= 22000 ? "Windows 11" : "Windows 10" : $"Windows {v.Major}.{v.Minor}";
            string build = v.Build.ToString();
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key?.GetValue("DisplayVersion") is string release) name += " " + release;
                if (key?.GetValue("UBR") is int revision) build += "." + revision;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // The build alone will do.
            }
            return $"{name} (build {build}), {RuntimeInformation.OSArchitecture}";
        }
    }

    /// <summary>What this copy is: "Multi-Screen Calculator 1.5.0 (installed), .NET 10.0.1".</summary>
    public static string CopyText =>
        $"{AppInfo.Name} {AppInfo.VersionText} ({(Updates.Installed ? "installed" : "stand-alone")}{(Storage.IsCustomRoot ? ", with a data folder of its own" : "")}), " +
        RuntimeInformation.FrameworkDescription;

    /// <summary>The logs of the last installers that updates ran (each one's last part).</summary>
    private static List<(string, string)> InstallerLogs()
    {
        try
        {
            if (!Directory.Exists(Updates.Folder)) return new();
            return new DirectoryInfo(Updates.Folder).GetFiles("*.log").OrderByDescending(f => f.LastWriteTime).Take(2)
                .Select(f => ("Update installer: " + f.Name, LogFile.Tail(LogFile.Read(f.FullName), 128 * 1024))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }
}
