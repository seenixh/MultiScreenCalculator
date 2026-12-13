using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MultiScreenCalc.Core;
using MultiScreenCalc.Services;
using MultiScreenCalc.Views;

namespace MultiScreenCalc;

/// <summary>
/// Updates: checks GitHub about once a day, and a new version either goes in by itself (downloaded and checked in the
/// background, then put in at a quiet moment or as the calculator is closed) or is offered with the toolbar's Update
/// button and the Updates window. Screens, sessions and settings are saved as always, so a restart loses nothing.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _updateTimer = new();
    private Version? _announcedUpdate;
    private bool _closingForUpdate;

    /// <summary>The newest release, when it's newer than this version.</summary>
    internal ReleaseInfo? AvailableUpdate { get; private set; }

    /// <summary>Something about updates changed (a check, a download, a setting): the Updates window shows it again.</summary>
    internal event Action? UpdateChanged;

    /// <summary>The settings the Updates window shows and changes (saved with <see cref="SaveUpdateSettings"/>).</summary>
    internal Models.AppSettings UpdateSettings => _vm.Settings;

    internal void SaveUpdateSettings()
    {
        SaveSettings();
        RaiseUpdateChanged();
    }

    /// <summary>The start's part in updates: tidy up after one, tell how the last one went, and start the daily checks.</summary>
    private void StartUpdates()
    {
        if (!_opts.Regular) return;
        CleanUpAfterUpdate();
        bool notInstalled = CheckLastUpdate(restarted: _opts.Updated);
        StartUpdateChecks(soon: notInstalled);
        if (!_opts.Updated) return;
        if (notInstalled)
        {
            // After a click the Updates window says why; after an automatic one, the Update button does.
            if (!_opts.Silent) Dispatcher.BeginInvoke(() => ShowUpdates(), DispatcherPriority.ApplicationIdle);
        }
        else
        {
            Storage.LogUpdate($"Updated to version {Updates.CurrentText}" + (_opts.Silent ? " automatically" : ""));
            if (!_opts.Silent) ShowToast($"Updated to version {Updates.CurrentText}");
        }
    }

    /// <summary>The copy an update replaced goes once it has closed, and so do downloads that aren't needed any more.</summary>
    private void CleanUpAfterUpdate()
    {
        _ = Task.Run(Updates.CleanUpDownloads);
        string exe = Environment.ProcessPath ?? "";
        if (exe.Length == 0 || Updates.CleanUp(exe)) return;
        int tries = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            if (Updates.CleanUp(exe) || ++tries >= 30) timer.Stop();
        };
        timer.Start();
    }

    /// <summary>
    /// After an installer an update started: did the new version go in? The installer starts the app again when it's
    /// done (<paramref name="restarted"/>), whether or not it did, unless it ran as the app was closed; so the old version
    /// finding itself here means it didn't. That's said once per version, and it isn't tried again by itself for a day.
    /// True when it didn't go in.
    /// </summary>
    private bool CheckLastUpdate(bool restarted)
    {
        var s = _vm.Settings;
        string? before = s.UpdateInstalling, failedBefore = s.UpdateFailed;
        var outcome = UpdateRecord.AfterStart(s, Updates.Current, restarted, Updates.InstallerRunning, DateTime.Now,
                                              out var wanted, out bool toldBefore);
        if (s.UpdateInstalling != before || s.UpdateFailed != failedBefore) SaveSettings();
        if (outcome == UpdateRecord.Outcome.Installed) Storage.LogUpdate($"Update {Releases.Text(wanted!)} installed");
        if (outcome != UpdateRecord.Outcome.NotInstalled) return false;

        string text = Releases.Text(wanted!);
        Storage.LogUpdate($"Update {text} didn't go in; the installer's log is in {Updates.Folder}");
        if (!toldBefore && _opts.Silent)
            Dispatcher.BeginInvoke(() => ShowToast($"Version {text} couldn't be installed. Click Update to try again"), DispatcherPriority.ApplicationIdle);
        return true;
    }

    internal bool RecentlyFailed(ReleaseInfo u) => UpdateRecord.RecentlyFailed(_vm.Settings, u.Version, DateTime.Now);

    internal bool Skipped(ReleaseInfo u) => UpdateRecord.Skipped(_vm.Settings, u.Version);

    /// <summary>True when a new version goes in by itself (so it isn't announced): allowed, not skipped, not failing.</summary>
    internal bool GoesInByItself(ReleaseInfo u)
    {
        var s = _vm.Settings;
        return s.CheckForUpdates && s.InstallUpdatesAutomatically && !Skipped(u) && !RecentlyFailed(u) && Updates.FileFor(u) != null;
    }

    /// <summary>
    /// Checks GitHub about once a day (if allowed), quietly. Something new is installed with nothing shown (if allowed),
    /// otherwise the Update button says so. <paramref name="soon"/>: the first check doesn't wait for a day to pass.
    /// </summary>
    private void StartUpdateChecks(bool soon)
    {
        _updateTimer.Interval = TimeSpan.FromSeconds(Updates.Quick ? 3 : 10);
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(3);
            if (_closingForUpdate || !_vm.Settings.CheckForUpdates) return;
            bool now = soon;
            soon = false;
            if (!now && !Updates.Quick && _vm.Settings.LastUpdateCheck is { } last && DateTime.Now - last < TimeSpan.FromHours(20)
                && last <= DateTime.Now) return;
            await CheckForUpdatesAsync(quiet: true);
        };
        _updateTimer.Start();
    }

    /// <summary>Asks GitHub for the newest release. Returns it (newer or not); quiet checks swallow errors.</summary>
    internal async Task<ReleaseInfo?> CheckForUpdatesAsync(bool quiet)
    {
        try
        {
            var u = await Updates.LatestAsync();
            _vm.Settings.LastUpdateCheck = DateTime.Now;
            SaveSettings();
            if (u.Version > Updates.Current)
            {
                AvailableUpdate = u;
                if (quiet && !Skipped(u) && !RecentlyFailed(u)) // one that didn't go in was said already
                {
                    if (GoesInByItself(u)) _ = DownloadSilentlyAsync(u);
                    else TellAboutUpdate(u);
                }
            }
            else
            {
                AvailableUpdate = null;
            }
            RaiseUpdateChanged();
            if (Updates.TestAction is { } action && action.StartsWith("render:", StringComparison.Ordinal) && !_rendered
                && !File.Exists(action["render:".Length..]))
            {
                _rendered = true;
                RenderUpdatesWindow(action["render:".Length..]);
            }
            if (Updates.TestAction == "install" && AvailableUpdate is { } click && !_testInstalling)
            {
                _testInstalling = true; // as if Download and install were clicked
                Storage.LogUpdate("Test: " + (await DownloadAndInstallAsync(click, null, CancellationToken.None) ?? "installing"));
            }
            return u;
        }
        catch (Exception ex) when (ex is UpdateException or OperationCanceledException or IOException or System.Net.Http.HttpRequestException)
        {
            Storage.LogUpdate("Update check failed: " + ex.Message);
            if (!quiet) throw;
            return null;
        }
    }

    private bool _testInstalling, _rendered;

    /// <summary>Test aid (render:&lt;file.png&gt;): draws the Updates window to a picture, off screen and never activated.</summary>
    private void RenderUpdatesWindow(string file)
    {
        var w = new UpdatesWindow(this)
        {
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            MaxHeight = double.PositiveInfinity,
        };
        w.Show();
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var content = (FrameworkElement)w.Content;
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
                var back = new System.Windows.Media.DrawingVisual();
                using (var dc = back.RenderOpen())
                    dc.DrawRectangle(w.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                bitmap.Render(back);
                bitmap.Render(content);
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var stream = File.Create(file);
                png.Save(stream);
                Storage.LogUpdate("Test: Updates window drawn to " + file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Storage.LogUpdate("Test: drawing the Updates window failed: " + ex.Message);
            }
            finally
            {
                w.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
    }

    internal void RaiseUpdateChanged()
    {
        RefreshUpdateButton();
        UpdateChanged?.Invoke();
    }

    /// <summary>Says once per version that there's a new one; the Update button stays while it's waiting to be installed.</summary>
    private void TellAboutUpdate(ReleaseInfo u)
    {
        RefreshUpdateButton();
        if (_announcedUpdate == u.Version) return;
        _announcedUpdate = u.Version;
        ShowToast($"Version {u.VersionText} is available. Click Update to see what's new");
    }

    /// <summary>The toolbar's Update button: shown for a new version that doesn't go in by itself and isn't skipped.</summary>
    private void RefreshUpdateButton()
    {
        bool show = AvailableUpdate is { } u && u.Version > Updates.Current && !Skipped(u) && !GoesInByItself(u);
        if (show)
            UpdateButton.ToolTip = RecentlyFailed(AvailableUpdate!)
                ? $"Version {AvailableUpdate!.VersionText} couldn't be installed last time. Click to try again."
                : $"Version {AvailableUpdate!.VersionText} is available (you have {Updates.CurrentText}). Click to see what's new.";
        UpdateButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateButton_Click(object sender, RoutedEventArgs e) => ShowUpdates();

    /// <summary>Opens the Updates window (Options › Updates…, the Update button).</summary>
    internal void ShowUpdates()
    {
        EndRenameIfAny();
        var open = OwnedWindows.OfType<UpdatesWindow>().FirstOrDefault();
        if (open != null) { open.Activate(); return; }
        new UpdatesWindow(this) { Owner = this }.ShowDialog();
        FocusRoot();
    }

    // ----- Updates that install themselves, with nothing shown -----

    private string? _silentFile;        // downloaded and checked, waiting for a quiet moment
    private Version? _silentVersion;
    private bool _silentDownloading;
    private DispatcherTimer? _silentTimer;

    /// <summary>True while an update is downloaded and waiting to go in at a quiet moment.</summary>
    internal bool UpdateWaiting => _silentFile != null;

    /// <summary>Downloads and checks the new version in the background, then waits for a quiet moment to put it in.</summary>
    private async Task DownloadSilentlyAsync(ReleaseInfo u)
    {
        if (_silentDownloading || (_silentFile != null && _silentVersion == u.Version)) return;
        _silentDownloading = true;
        try
        {
            string file = await Updates.DownloadAsync(u, null, CancellationToken.None);
            if (_silentFile != null && !string.Equals(_silentFile, file, StringComparison.OrdinalIgnoreCase))
                Updates.TryDelete(_silentFile); // an older one still waiting
            _silentFile = file;
            _silentVersion = u.Version;
            Storage.LogUpdate($"Update {u.VersionText} downloaded; it goes in at a quiet moment");
            RaiseUpdateChanged();
            if (Updates.TestAction == "exit")
            {
                _ = Dispatcher.BeginInvoke(Close);
                return;
            }
            if (_silentTimer == null)
            {
                _silentTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Updates.Quick ? 2 : 60) };
                _silentTimer.Tick += (_, _) => InstallIfQuiet();
            }
            _silentTimer.Start();
        }
        catch (Exception ex) when (ex is UpdateException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Storage.LogUpdate("Downloading the update failed: " + ex.Message); // tried again at the next check
        }
        finally
        {
            _silentDownloading = false;
        }
    }

    /// <summary>
    /// A quiet moment: the calculator isn't the window in front (or it's minimized), nothing of it is open but the main
    /// window (no dialog, menu-opened window, message or rename), no other copy of it is running, and nobody has used the
    /// keyboard or mouse for a few minutes. Restarting then loses nothing: it comes back as it was, with its screens.
    /// </summary>
    private bool QuietMoment() =>
        !_closingForUpdate && (!IsActive || WindowState == WindowState.Minimized)
        && OwnedWindows.Count == 0 && Application.Current.Windows.Count == 1
        && _renameBox == null && _drag == null
        && !Idle.MessageBoxOpen()
        && Idle.Time() >= TimeSpan.FromSeconds(Updates.Quick ? 5 : 180)
        && !Updates.OtherCopiesRunning();

    private void InstallIfQuiet()
    {
        if (_silentFile is not { } file) { _silentTimer?.Stop(); return; }
        // Turned off meanwhile: it waits (and goes in by itself again if they're turned back on).
        var s = _vm.Settings;
        if (!s.InstallUpdatesAutomatically || !s.CheckForUpdates || !QuietMoment()) return;
        _silentTimer?.Stop();
        _silentFile = null;
        string? error = ApplyUpdate(file, silently: true); // on success the app closes; the new version starts
        if (error == null) return;
        // It can't go in by itself (the installer can't be started, the folder can't be written to): it's offered
        // the usual way, and tried by itself again a day later.
        Storage.LogUpdate("Automatic update: " + error);
        NotInstalled(_silentVersion);
        Updates.TryDelete(file);
        RaiseUpdateChanged();
        if (AvailableUpdate is { } u) TellAboutUpdate(u);
    }

    private void NotInstalled(Version? v)
    {
        if (v == null) return;
        UpdateRecord.Failed(_vm.Settings, v, DateTime.Now);
        SaveSettings();
    }

    /// <summary>
    /// Downloads the new version (or uses the one already waiting) and puts it in, after a click. Returns what went wrong,
    /// or null (and the app restarts into the new version). Throws <see cref="UpdateException"/> or
    /// <see cref="OperationCanceledException"/> while downloading.
    /// </summary>
    internal async Task<string?> DownloadAndInstallAsync(ReleaseInfo u, IProgress<double>? progress, CancellationToken ct)
    {
        string file = _silentFile is { } waiting && _silentVersion == u.Version && File.Exists(waiting)
            ? waiting
            : await Updates.DownloadAsync(u, progress, ct);
        ct.ThrowIfCancellationRequested();
        return ApplyUpdate(file, silently: false);
    }

    /// <summary>
    /// Puts a downloaded, checked update in and restarts into it: an installer is started (it waits for the app to
    /// close, then starts the new version), or the program is swapped in and started. Everything is saved first.
    /// Returns what went wrong, or null (and the window closes). <paramref name="silently"/>: nothing is shown, and the
    /// new version comes back without taking the focus; otherwise the installer shows its progress.
    /// </summary>
    internal string? ApplyUpdate(string downloaded, bool silently)
    {
        string exe = Environment.ProcessPath ?? "";
        if (exe.Length == 0) return "This copy's location couldn't be found.";
        bool minimized = WindowState == WindowState.Minimized;
        EndRenameIfAny();
        _autosaveTimer.Stop();
        SaveAutosave();
        SaveSettings();
        if (Updates.IsInstaller(downloaded))
        {
            if (StartInstaller(downloaded, silently ? "auto" : "click", silently && minimized) is { } error) return error;
        }
        else
        {
            if (Updates.Install(downloaded, exe) is { } problem) return problem;
            try
            {
                string args = silently ? "--updated --silent" + (minimized ? " --minimized" : "") : "--updated";
                Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
            {
                Updates.Restore(exe);
                return "The new version couldn't be started (" + ex.Message + "), so nothing was changed.";
            }
        }
        if (_silentFile != null && !string.Equals(_silentFile, downloaded, StringComparison.OrdinalIgnoreCase))
        {
            Updates.TryDelete(_silentFile); // one waiting for a quiet moment isn't needed now
            _silentFile = null;
        }
        _silentTimer?.Stop();
        _closingForUpdate = true; // saved already: the new copy may be reading it
        Storage.LogUpdate("Closing for the update");
        foreach (var w in OwnedWindows.OfType<Window>().ToList()) w.Close();
        Dispatcher.BeginInvoke(Close);
        return null;
    }

    /// <summary>
    /// Starts a downloaded installer (see <see cref="Updates.RunInstaller"/>), noting which version it's for so the next
    /// start can tell whether it went in. Null once it has started, otherwise what went wrong.
    /// </summary>
    private string? StartInstaller(string setup, string mode, bool minimized)
    {
        var s = _vm.Settings;
        UpdateRecord.Starting(s, Updates.VersionOf(setup));
        try
        {
            s.UpdateInstallerPid = Updates.RunInstaller(setup, mode, minimized);
        }
        catch (Exception ex) when (ex is UpdateException or System.ComponentModel.Win32Exception or IOException)
        {
            Storage.LogUpdate("Starting the installer failed: " + ex.Message);
            s.UpdateInstalling = null;
            s.UpdateInstallerPid = 0;
            return "The installer couldn't be started (" + ex.Message + ").";
        }
        finally
        {
            SaveSettings();
        }
        Storage.LogUpdate($"Installer for {s.UpdateInstalling} started ({mode})");
        return null;
    }

    /// <summary>
    /// Closing the calculator (not for an update, and not because Windows is signing out), with an update downloaded and
    /// waiting for a quiet moment: it goes in now, with nothing shown, and the app isn't started again (the next start
    /// is the new version). Not while another copy is open: it waits for the last one.
    /// </summary>
    private void InstallOnExit()
    {
        if (_closingForUpdate || App.SessionIsEnding || _silentFile is not { } file) return;
        var s = _vm.Settings;
        if (!s.InstallUpdatesAutomatically || !s.CheckForUpdates || Updates.OtherCopiesRunning()) return;
        _silentFile = null;
        _silentTimer?.Stop();
        string? error;
        if (Updates.IsInstaller(file))
        {
            error = StartInstaller(file, "exit", minimized: false);
        }
        else
        {
            string exe = Environment.ProcessPath ?? "";
            error = exe.Length == 0 ? "this copy's location couldn't be found" : Updates.Install(file, exe);
        }
        if (error == null) Storage.LogUpdate($"Update {Releases.Text(_silentVersion!)} goes in as the app closes");
        else
        {
            Storage.LogUpdate("Update on exit: " + error);
            NotInstalled(_silentVersion);
        }
    }

    // ----- Coming back after an automatic update without taking the focus -----

    /// <summary>
    /// After an update that went in by itself (--silent), the window comes back without being activated and, unless it's
    /// always on top, just behind the window in front, so it doesn't cover what's being worked on.
    /// </summary>
    private void ComeBackQuietly()
    {
        if (_opts.Minimized)
        {
            WindowState = WindowState.Minimized; // (--minimized: also on its own)
            ShowActivated = false;
            return;
        }
        if (!_opts.Silent) return;
        ShowActivated = false;
        if (Topmost) return;
        void Behind()
        {
            IntPtr me = new WindowInteropHelper(this).Handle, front = GetForegroundWindow();
            if (me == IntPtr.Zero || front == IntPtr.Zero || front == me) return;
            if ((GetWindowLong(front, GwlExStyle) & WsExTopmost) != 0) return; // behind a topmost window it would turn topmost
            SetWindowPos(me, front, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
        SourceInitialized += (_, _) => Behind();
        ContentRendered += (_, _) => Behind();
    }

    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x8;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
