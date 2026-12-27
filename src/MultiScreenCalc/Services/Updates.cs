using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MultiScreenCalc.Core;

namespace MultiScreenCalc.Services;

/// <summary>Where the app lives on GitHub, and which version is running.</summary>
public static class AppInfo
{
    public const string Name = "Multi-Screen Calculator";
    public const string Owner = "seenixh";
    public const string Repo = "MultiScreenCalculator";
    public const string RepoUrl = "https://github.com/" + Owner + "/" + Repo;
    public const string ReleasesUrl = RepoUrl + "/releases";
    public const string IssuesUrl = RepoUrl + "/issues";
    public const string LatestReleaseApi = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";

    public static Version Version { get; } =
        Releases.Normalize(typeof(AppInfo).Assembly.GetName().Version ?? new Version(1, 0, 0));

    public static string VersionText => Version.ToString(3);

    public static void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("A page couldn't be opened in the browser", ex); }
    }
}

/// <summary>
/// Checking GitHub for a newer Multi-Screen Calculator, downloading it, and putting it in, without an administrator.
/// A copy the installer put in its folder runs the release's installer (with nothing shown, or its progress after a
/// click), so Windows' list of apps shows the new version too; the installer starts the app again. A stand-alone copy
/// swaps the release's MultiScreenCalc.exe in for the running one (Windows allows renaming a running program, not
/// overwriting it). The check is a plain anonymous request: nothing about the user or their calculations is sent.
/// </summary>
internal static class Updates
{
    public const string ProductName = AppInfo.Name;
    private const string SetupPrefix = "MultiScreenCalculator-Setup-";
    private const string ExeName = "MultiScreenCalc";

    /// <summary>
    /// A test copy: one whose data folder comes from MULTISCREENCALC_DATA (never the real one). Only it reads the test
    /// aids: MULTISCREENCALC_TEST_VERSION pretends to be another version, MULTISCREENCALC_TEST_API asks another address
    /// for the latest release, and MULTISCREENCALC_TEST_QUICK=1 makes checks and quiet moments take seconds instead of
    /// hours and minutes. MULTISCREENCALC_TEST_ACTION=exit closes the app once an update has been downloaded, install
    /// installs a new version as Download and install does, and render:&lt;file.png&gt; draws the Updates window to a
    /// picture (off screen) after the first check.
    /// </summary>
    public static bool TestMode { get; } = Storage.IsCustomRoot;

    private static string? TestEnv(string name) => TestMode ? Environment.GetEnvironmentVariable(name) : null;

    public static bool Quick => TestEnv("MULTISCREENCALC_TEST_QUICK") == "1";

    public static string? TestAction => TestEnv("MULTISCREENCALC_TEST_ACTION");

    private static readonly HttpClient Http = MakeClient();

    private static HttpClient MakeClient()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MultiScreenCalculator/{AppInfo.VersionText}");
        return client;
    }

    /// <summary>This version (or the one a test copy or the --update-check diagnostic pretends to be).</summary>
    public static Version Current =>
        _pretend ?? Releases.ParseVersion(TestEnv("MULTISCREENCALC_TEST_VERSION")) ?? AppInfo.Version;

    private static Version? _pretend;

    public static string CurrentText => Releases.Text(Current);

    /// <summary>Asks GitHub for the newest release. Throws with a readable message when it can't.</summary>
    public static async Task<ReleaseInfo> LatestAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, TestEnv("MULTISCREENCALC_TEST_API") ?? AppInfo.LatestReleaseApi);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        HttpResponseMessage response;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            response = await Http.SendAsync(request, timeout.Token);
        }
        catch (HttpRequestException ex) { throw new UpdateException("GitHub couldn't be reached. Check your internet connection.", ex); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new UpdateException("GitHub didn't answer in time. Try again later."); }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) throw new UpdateException("No releases have been published on GitHub yet.");
            if ((int)response.StatusCode is 403 or 429) throw new UpdateException("GitHub is limiting how often this network can check. Try again in an hour.");
            if (!response.IsSuccessStatusCode)
                throw new UpdateException($"GitHub answered with an error ({(int)response.StatusCode} {response.ReasonPhrase}).");
            string json = await response.Content.ReadAsStringAsync(ct);
            try
            {
                return Releases.Parse(json) ?? throw new UpdateException("The newest release's version couldn't be read.");
            }
            catch (System.Text.Json.JsonException ex) { throw new UpdateException("GitHub's answer couldn't be read.", ex); }
        }
    }

    /// <summary>
    /// True for a copy the installer put in its folder (its uninstaller is beside it): it updates with the release's
    /// installer. False for a stand-alone copy, which swaps in the release's program.
    /// </summary>
    public static bool Installed { get; } = IsInstalled();

    private static bool IsInstalled()
    {
        try
        {
            string? dir = Path.GetDirectoryName(Environment.ProcessPath);
            return dir != null && Directory.EnumerateFiles(dir, "unins???.exe").Any() && Directory.EnumerateFiles(dir, "unins???.dat").Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("Whether this copy was installed couldn't be found out", ex);
            return false;
        }
    }

    /// <summary>What this copy updates with: the installer for an installed copy (the program, if the release has no installer).</summary>
    public static ReleaseAsset? FileFor(ReleaseInfo u) => Installed && u.Installer != null ? u.Installer : u.Program;

    /// <summary>True when this copy updates by running the release's installer (rather than swapping in the program).</summary>
    public static bool UsesInstaller(ReleaseInfo u) => FileFor(u) is { } f && f == u.Installer;

    /// <summary>Where updates are downloaded to, and the installer writes its log.</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), TestMode ? "MultiScreenCalculator-Update-Test" : "MultiScreenCalculator-Update");

    /// <summary>True for a downloaded installer (rather than the program on its own).</summary>
    public static bool IsInstaller(string file) => Path.GetFileName(file).StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The log an installer writes when an update runs it.</summary>
    public static string LogFor(string setup) => Path.ChangeExtension(setup, ".log");

    private static readonly SharedDownload Downloads = new();

    /// <summary>
    /// Downloads what this copy updates with (see <see cref="FileFor"/>) and checks it. Returns the file's path. While
    /// it's being downloaded already (by itself, or after a click), this waits for that download.
    /// </summary>
    public static async Task<string> DownloadAsync(ReleaseInfo u, IProgress<double>? progress, CancellationToken ct)
    {
        var asset = FileFor(u) ?? throw new UpdateException("This release has nothing to update with. Use the release page instead.");
        string file = Path.Combine(Folder, asset == u.Installer ? $"{SetupPrefix}{u.VersionText}.exe" : $"{ExeName}-{u.VersionText}.exe");
        return await Downloads.Get(file, (p, stop) => DownloadAsync(u, asset, file, p, stop), progress, ct);
    }

    private static int _parts;

    private static async Task<string> DownloadAsync(ReleaseInfo u, ReleaseAsset asset, string file, IProgress<double> progress, CancellationToken ct)
    {
        // GitHub's own checksum of the file, or else the .sha256 file published next to the installer.
        string? expected = asset.Sha256;
        if (expected is null && asset == u.Installer && u.Checksum is { } sums)
        {
            try { expected = Releases.ParseSha256(await Http.GetStringAsync(sums.DownloadUrl, ct)); }
            catch (HttpRequestException ex) { throw new UpdateException("GitHub couldn't be reached. Check your internet connection.", ex); }
        }
        if (expected is null) throw new UpdateException("GitHub gave no checksum for this release's download, so it wasn't used.");

        Directory.CreateDirectory(Folder);
        // Another copy of the calculator (several can be open) may have downloaded and checked it already: it's used as it
        // is, never written over. A download goes to a name of its own first, so two at once don't get in each other's way.
        if (File.Exists(file))
        {
            try
            {
                Verify(file, asset.Size, expected);
                progress.Report(1);
                return file;
            }
            catch (Exception ex) when (ex is UpdateException or IOException or UnauthorizedAccessException)
            {
                Log.Warn("An update downloaded before can't be used, so it's downloaded again", ex);
            }
        }
        string part = $"{file}.{Environment.ProcessId}-{++_parts}.part"; // (one that was just canceled may still have its own)
        try
        {
            using var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new UpdateException($"The download failed ({(int)response.StatusCode} {response.ReasonPhrase}).");
            long total = response.Content.Headers.ContentLength ?? asset.Size;
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = File.Create(part))
            {
                var buffer = new byte[1 << 16];
                long done = 0;
                int n;
                while ((n = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress.Report((double)done / total);
                }
            }
            Verify(part, asset.Size, expected);
            try
            {
                File.Move(part, file, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new UpdateException("The update is in use by another copy of the calculator. It's tried again later.", ex);
            }
            return file;
        }
        catch (HttpRequestException ex)
        {
            TryDelete(part);
            throw new UpdateException("GitHub couldn't be reached. Check your internet connection.", ex);
        }
        catch
        {
            TryDelete(part);
            throw;
        }
    }

    /// <summary>Only a complete, untampered, newer Multi-Screen Calculator (or its installer) gets put in.</summary>
    public static void Verify(string file, long size, string sha256)
    {
        if (size > 0 && new FileInfo(file).Length != size) throw new UpdateException("The download is incomplete. Try again.");
        using (var stream = File.OpenRead(file))
        {
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            if (!hash.Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException("The download doesn't match GitHub's checksum, so it wasn't used.");
        }
        var info = FileVersionInfo.GetVersionInfo(file);
        // (An installer's version strings are padded with spaces.)
        if (!string.Equals(info.ProductName?.Trim(), ProductName, StringComparison.Ordinal))
            throw new UpdateException($"The downloaded file isn't {ProductName}.");
        var v = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        if (v <= Current) throw new UpdateException($"The downloaded file is version {Releases.Text(v)}, which isn't newer than this one ({CurrentText}).");
    }

    /// <summary>The version a downloaded file says it is.</summary>
    public static Version VersionOf(string file)
    {
        var info = FileVersionInfo.GetVersionInfo(file);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    /// <summary>
    /// Starts a downloaded, checked installer for this copy's folder and returns its process ID. <paramref name="mode"/>
    /// says how it was asked for: "auto" (nothing shown; the app comes back without taking the focus, minimized if
    /// <paramref name="minimized"/>), "click" (its progress shown; the app comes back) or "exit" (nothing shown, as the
    /// app closes; it isn't started again). The installer waits for this process to end before it puts anything in, so
    /// the caller closes right after. (A test copy's MULTISCREENCALC_DATA passes on to the copy the installer starts.)
    /// </summary>
    public static int RunInstaller(string setup, string mode, bool minimized)
    {
        string dir = Path.GetDirectoryName(Environment.ProcessPath) ?? throw new UpdateException("this copy's folder couldn't be found");
        string quiet = mode == "click" ? "/SILENT" : "/VERYSILENT";
        string args = $"{quiet} /SUPPRESSMSGBOXES /NORESTART /NOCANCEL /SP- /DIR=\"{dir}\" /LOG=\"{LogFor(setup)}\" " +
                      $"/UPDATE={mode} /UPDATEPID={Environment.ProcessId}";
        if (minimized) args += " /MINIMIZED=1";
        using var process = Process.Start(new ProcessStartInfo(setup, args) { UseShellExecute = false })
                            ?? throw new UpdateException("Windows didn't start it");
        return process.Id;
    }

    /// <summary>True while the installer an update started (by its process ID) is still at work.</summary>
    public static bool InstallerRunning(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited && process.ProcessName.StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// True when another copy of this program (from the same file) is running. An update waits for it to close: the
    /// installer would close it too, and it may be in use.
    /// </summary>
    public static bool OtherCopiesRunning()
    {
        string? me = Environment.ProcessPath;
        foreach (var p in Process.GetProcessesByName(ExeName))
        {
            using (p)
            {
                if (p.Id == Environment.ProcessId) continue;
                try
                {
                    if (me == null || string.Equals(p.MainModule?.FileName, me, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    return true; // can't tell: assume it's one
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Removes downloads that aren't needed any more (this version or older) and the logs of earlier installers; the log
    /// of the update that brought this version stays, and so does one for a newer version that didn't go in.
    /// </summary>
    public static void CleanUpDownloads()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var f in Directory.EnumerateFiles(Folder, "*.*"))
            {
                if (f.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.GetLastWriteTime(f) < DateTime.Now.AddHours(-1)) TryDelete(f); // a download that was cut off
                    continue;
                }
                string name = Path.GetFileNameWithoutExtension(f);
                if (!name.StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase) && !name.StartsWith(ExeName + "-", StringComparison.OrdinalIgnoreCase)) continue;
                if (Releases.ParseVersion(name[(name.LastIndexOf('-') + 1)..]) is not { } v) continue;
                string ext = Path.GetExtension(f);
                if ((ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) && v <= Current) ||
                    (ext.Equals(".log", StringComparison.OrdinalIgnoreCase) && v < Current)) TryDelete(f);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("Old downloads couldn't be removed", ex);
        }
    }

    /// <summary>The copy an update replaced (removed the next time the app starts).</summary>
    public static string OldCopyOf(string exe) => exe + ".old";

    /// <summary>Puts <paramref name="downloaded"/> in place of <paramref name="target"/>. Null on success, otherwise what went wrong (with everything put back).</summary>
    public static string? Install(string downloaded, string target)
    {
        string old = OldCopyOf(target);
        try
        {
            if (File.Exists(old)) { File.SetAttributes(old, FileAttributes.Normal); File.Delete(old); }
            File.Move(target, old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"The update couldn't be installed, because {Path.GetFileName(target)} can't be replaced in its folder ({ex.Message}). " +
                   "The release page has an installer instead.";
        }
        try
        {
            File.Copy(downloaded, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Move(old, target); }
            catch (Exception undo) { Log.Error("The program couldn't be put back after an update that didn't work", undo); }
            return "The update couldn't be installed (" + ex.Message + ").";
        }
        try { File.SetAttributes(old, FileAttributes.Hidden); } catch (Exception) { /* only cosmetic */ }
        TryDelete(downloaded);
        return null;
    }

    /// <summary>Undoes <see cref="Install"/> (the new copy couldn't be started).</summary>
    public static void Restore(string target)
    {
        string old = OldCopyOf(target);
        try
        {
            if (!File.Exists(old)) return;
            if (File.Exists(target)) File.Delete(target);
            File.Move(old, target);
            File.SetAttributes(target, FileAttributes.Normal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("The previous version couldn't be put back", ex);
        }
    }

    /// <summary>Removes the copy an update replaced. False while it's still in use (the old copy is closing).</summary>
    public static bool CleanUp(string target)
    {
        string old = OldCopyOf(target);
        if (!File.Exists(old)) return true;
        try
        {
            File.SetAttributes(old, FileAttributes.Normal);
            File.Delete(old);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Diagnostic (--update-check out.txt [version] [--download]): checks GitHub as if this were
    /// <paramref name="pretendVersion"/>, optionally downloads and checks the update (never runs it), and writes the outcome.
    /// </summary>
    public static async Task<int> RunDiagnosticAsync(string outPath, Version pretendVersion, bool download)
    {
        var log = new System.Text.StringBuilder();
        int code = 0;
        _pretend = pretendVersion; // (what a download is checked against too; the app closes after this)
        try
        {
            var u = await LatestAsync();
            bool newer = u.Version > pretendVersion;
            log.AppendLine($"pretend={Releases.Text(pretendVersion)} latest={u.VersionText} newer={newer} installed={Installed} " +
                           $"installer={u.Installer?.Name} program={u.Program?.Name} file={FileFor(u)?.Name} digest={FileFor(u)?.Sha256 != null}");
            if (download && newer)
            {
                double last = 0;
                string path = await DownloadAsync(u, new Progress<double>(p => last = p), CancellationToken.None);
                log.AppendLine($"downloaded+checked={path} bytes={new FileInfo(path).Length} progress={last:P0}");
                TryDelete(path);
            }
        }
        catch (Exception ex)
        {
            log.AppendLine("ERROR " + ex.Message);
            code = 1;
        }
        await File.WriteAllTextAsync(outPath, log.ToString());
        return code;
    }

    public static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left for the next clean-up */ }
    }
}

/// <summary>An update step that didn't work, with a message to show as it is.</summary>
internal sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);
