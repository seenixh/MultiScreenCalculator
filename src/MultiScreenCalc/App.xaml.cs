using System;
using System.Windows;
using System.Windows.Threading;
using MultiScreenCalc.Services;

namespace MultiScreenCalc;

public partial class App : Application
{
    /// <summary>True once Windows is signing out or shutting down (an update waiting for the calculator to close then waits).</summary>
    internal static bool SessionIsEnding { get; private set; }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        SessionIsEnding = true;
        base.OnSessionEnding(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        ThemeMode = ThemeMode.Dark; // Windows 11 Fluent styling for menus, dialogs, scrollbars and tooltips
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        if (e.Args.Length > 0 && e.Args[0] == "--selftest")
        {
            int failures = SelfTest.Run(e.Args.Length > 1 ? e.Args[1] : "selftest.txt");
            Shutdown(failures == 0 ? 0 : 1);
            return;
        }

        // Diagnostic: --update-check <out.txt> <pretend-version> [--download]
        // Checks GitHub as if this were an older version; optionally downloads and checks the update (never runs it).
        if (e.Args.Length > 0 && e.Args[0] == "--update-check")
        {
            string outPath = e.Args.Length > 1 ? e.Args[1] : "update-check.txt";
            var pretend = Core.Releases.ParseVersion(e.Args.Length > 2 ? e.Args[2] : null) ?? AppInfo.Version;
            bool download = Array.IndexOf(e.Args, "--download") >= 0;
            Dispatcher.InvokeAsync(async () => Shutdown(await Updates.RunDiagnosticAsync(outPath, pretend, download)));
            return;
        }

        var window = new MainWindow(StartupOptions.Parse(e.Args));
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try { Storage.LogError(e.Exception); } catch { /* ignore */ }
        MessageBox.Show(
            "Something went wrong:\n\n" + e.Exception.Message + "\n\nYour screens are saved automatically.",
            "Multi-Screen Calculator", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
