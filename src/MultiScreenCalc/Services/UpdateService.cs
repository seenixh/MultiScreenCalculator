using System;
using System.Diagnostics;
using System.IO;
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
    public const string Owner = "seenixh";
    public const string Repo = "MultiScreenCalculator";
    public const string RepoUrl = "https://github.com/" + Owner + "/" + Repo;
    public const string ReleasesUrl = RepoUrl + "/releases";
    public const string LatestReleaseApi = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";

    public static Version Version { get; } =
        Releases.Normalize(typeof(AppInfo).Assembly.GetName().Version ?? new Version(1, 0, 0));

    public static string VersionText => Version.ToString(3);
}

public enum UpdateCheckOutcome
{
    UpToDate,
    UpdateAvailable,
    NoReleases,
    Failed,
}

public sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, ReleaseInfo? Release = null, string? Error = null);

/// <summary>
/// Checks GitHub Releases for a newer version, downloads its installer, verifies the SHA-256 checksum published
/// next to it, and runs it. The check is a plain anonymous request to the public GitHub API; nothing about the
/// user or their calculations is sent.
/// </summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    public ReleaseInfo? Available { get; private set; }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MultiScreenCalculator-Updater/{AppInfo.VersionText}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public async Task<UpdateCheckResult> CheckAsync(Version? currentVersion = null)
    {
        try
        {
            using var response = await Http.GetAsync(AppInfo.LatestReleaseApi);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(UpdateCheckOutcome.NoReleases);
            if (!response.IsSuccessStatusCode)
                return new(UpdateCheckOutcome.Failed, Error: $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.");

            var release = Releases.Parse(await response.Content.ReadAsStringAsync());
            if (release is null || !Releases.IsNewer(release.Version, currentVersion ?? AppInfo.Version))
                return new(UpdateCheckOutcome.UpToDate, release);

            Available = release;
            return new(UpdateCheckOutcome.UpdateAvailable, release);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            try { Storage.LogError(ex); } catch { /* ignore */ }
            return new(UpdateCheckOutcome.Failed, Error: "Couldn't reach GitHub. Check your internet connection and try again.");
        }
    }

    /// <summary>Downloads the release's installer and verifies it. Returns the path of the verified file.</summary>
    public async Task<string> DownloadInstallerAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken cancel)
    {
        var asset = release.Installer ?? throw new InvalidOperationException("This release has no installer to download.");
        var folder = Path.Combine(Path.GetTempPath(), "MultiScreenCalculator-Update");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Path.GetFileName(asset.Name));

        using (var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? asset.Size;
            await using var source = await response.Content.ReadAsStreamAsync(cancel);
            await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        if (asset.Size > 0 && new FileInfo(path).Length != asset.Size)
        {
            File.Delete(path);
            throw new InvalidOperationException("The download was incomplete. Please try again.");
        }

        if (release.Checksum is { } checksumAsset)
        {
            var expected = Releases.ParseSha256(await Http.GetStringAsync(checksumAsset.DownloadUrl, cancel));
            string actual;
            await using (var file = File.OpenRead(path)) actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel));
            if (expected is null || !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidOperationException("The downloaded installer didn't match its published checksum, so it wasn't run.");
            }
        }

        return path;
    }

    /// <summary>Starts the installer (it shows its own progress, replaces the app, and starts it again).</summary>
    public static void LaunchInstaller(string path)
    {
        Process.Start(new ProcessStartInfo(path, "/SILENT /SP- /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true,
        });
    }

    public static void OpenInBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { try { Storage.LogError(ex); } catch { /* ignore */ } }
    }

    /// <summary>
    /// Diagnostic used by tests: checks GitHub as if the app were <paramref name="pretendVersion"/>, optionally
    /// downloads and verifies the installer (never runs it), and writes the outcome to a file.
    /// </summary>
    public static async Task<int> RunDiagnosticAsync(string outPath, Version pretendVersion, bool download)
    {
        var log = new System.Text.StringBuilder();
        int code = 0;
        try
        {
            var service = new UpdateService();
            var result = await service.CheckAsync(pretendVersion);
            log.AppendLine($"pretend={pretendVersion.ToString(3)} outcome={result.Outcome} latest={result.Release?.Tag} " +
                           $"installer={result.Release?.Installer?.Name} checksum={result.Release?.Checksum?.Name} error={result.Error}");
            if (result.Outcome == UpdateCheckOutcome.Failed) code = 2;
            if (download && result.Outcome == UpdateCheckOutcome.UpdateAvailable)
            {
                double last = 0;
                var path = await service.DownloadInstallerAsync(result.Release!, new Progress<double>(p => last = p), CancellationToken.None);
                log.AppendLine($"downloaded+verified={path} bytes={new FileInfo(path).Length} progress={last:P0}");
                File.Delete(path);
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
}
