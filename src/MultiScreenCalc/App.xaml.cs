using System.Windows;
using System.Windows.Threading;
using MultiScreenCalc.Services;

namespace MultiScreenCalc;

public partial class App : Application
{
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
