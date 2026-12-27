using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using MultiScreenCalc.Services;
using MultiScreenCalc.Views;

namespace MultiScreenCalc;

public partial class App : Application
{
    private bool _started, _telling;

    /// <summary>True once Windows is signing out or shutting down (an update waiting for the calculator to close then waits).</summary>
    internal static bool SessionIsEnding { get; private set; }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        SessionIsEnding = true;
        Log.Info("Windows is signing out or shutting down");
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

        var options = StartupOptions.Parse(e.Args);
        Log.Start(Storage.Root, problemsOnly: !options.Regular);
        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
        {
            Log.Error("The calculator crashed", a.ExceptionObject as Exception);
            Log.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, a) => Log.Error("Something went wrong in the background", a.Exception);
        Log.Info($"Started: {LogReport.CopyText} on {LogReport.WindowsText}");

        var window = new MainWindow(options);
        MainWindow = window;
        window.Show();
        _started = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Info("Closed");
        Log.Flush();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(_started ? "Something went wrong" : "The calculator couldn't start", e.Exception);
        Log.Flush();
        e.Handled = true;
        if (_telling) return; // one message at a time (the rest is in the log)
        _telling = true;
        try
        {
            if (_started)
            {
                MessageBox.Show(
                    "Something went wrong:\n\n" + e.Exception.Message + "\n\nYour screens are saved automatically. " +
                    "The details are in the log (☰ → Save logs…).",
                    AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            // There's no window, so no menu to save the logs from.
            if (MessageBox.Show("The calculator couldn't start:\n\n" + e.Exception.Message + "\n\nDo you want to save the logs to a file?",
                                AppInfo.Name, MessageBoxButton.YesNo, MessageBoxImage.Error) == MessageBoxResult.Yes)
                SaveLogsDialog.Show(null, Array.Empty<string>());
            Shutdown(1);
        }
        finally
        {
            _telling = false;
        }
    }
}
