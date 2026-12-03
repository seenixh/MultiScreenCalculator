using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiScreenCalc.Core;
using MultiScreenCalc.Services;

namespace MultiScreenCalc.Views;

/// <summary>"A new version is available" dialog: shows what's new, then downloads, verifies and runs the installer.</summary>
public sealed class UpdateWindow : Window
{
    private readonly UpdateService _service;
    private readonly ReleaseInfo _release;
    private readonly Button _install;
    private readonly Button _later;
    private readonly ProgressBar _progress;
    private readonly TextBlock _status;
    private CancellationTokenSource? _cancel;

    /// <summary>True once the installer has been started; the app should close so it can be replaced.</summary>
    public bool InstallerStarted { get; private set; }

    public UpdateWindow(UpdateService service, ReleaseInfo release)
    {
        _service = service;
        _release = release;
        Title = "Update available";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("DialogBg");
        Foreground = (Brush)Application.Current.FindResource("TextPrimary");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        WindowTheming.UseDarkTitleBar(this);

        var secondary = (Brush)Application.Current.FindResource("TextSecondary");
        var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Multi-Screen Calculator {release.Version.ToString(3)} is available",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"You have version {AppInfo.VersionText}. Your screens, sessions and settings are kept.",
            Foreground = secondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 12),
        });

        if (!string.IsNullOrWhiteSpace(release.Notes))
        {
            panel.Children.Add(new TextBlock { Text = "What's new", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            panel.Children.Add(new TextBox
            {
                Text = Releases.NotesToPlainText(release.Notes),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 200,
                FontSize = 12.5,
            });
        }

        _progress = new ProgressBar { Height = 6, Margin = new Thickness(0, 14, 0, 0), Maximum = 1, Visibility = Visibility.Collapsed };
        panel.Children.Add(_progress);
        _status = new TextBlock { Foreground = secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(_status);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        _install = new Button { Content = "Install update", IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
        _install.Click += async (_, _) => await InstallAsync();
        var page = new Button { Content = "Release page", MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
        page.Click += (_, _) => UpdateService.OpenInBrowser(string.IsNullOrEmpty(release.PageUrl) ? AppInfo.ReleasesUrl : release.PageUrl);
        _later = new Button { Content = "Not now", IsCancel = true, MinWidth = 90 };
        _later.Click += (_, _) => { _cancel?.Cancel(); Close(); };
        buttons.Children.Add(_install);
        buttons.Children.Add(page);
        buttons.Children.Add(_later);
        panel.Children.Add(buttons);
        Content = panel;

        if (release.Installer == null)
        {
            _install.IsEnabled = false;
            ShowStatus("This release has no installer attached. Use the release page to download it.");
        }
    }

    private void ShowStatus(string text)
    {
        _status.Text = text;
        _status.Visibility = Visibility.Visible;
    }

    private async System.Threading.Tasks.Task InstallAsync()
    {
        _install.IsEnabled = false;
        _later.Content = "Cancel";
        _progress.Visibility = Visibility.Visible;
        _progress.Value = 0;
        ShowStatus("Downloading…");
        _cancel = new CancellationTokenSource();
        try
        {
            var progress = new Progress<double>(p =>
            {
                _progress.Value = p;
                ShowStatus($"Downloading… {p:P0}");
            });
            string path = await _service.DownloadInstallerAsync(_release, progress, _cancel.Token);
            ShowStatus("Verified. Starting the installer — the calculator will close and reopen.");
            UpdateService.LaunchInstaller(path);
            InstallerStarted = true;
            Close();
        }
        catch (OperationCanceledException)
        {
            ResetAfterFailure("Download cancelled.");
        }
        catch (Exception ex)
        {
            try { Storage.LogError(ex); } catch { /* ignore */ }
            ResetAfterFailure(ex is InvalidOperationException ? ex.Message : "The update couldn't be downloaded. Check your internet connection and try again.");
        }
    }

    private void ResetAfterFailure(string message)
    {
        _install.IsEnabled = true;
        _later.Content = "Not now";
        _progress.Visibility = Visibility.Collapsed;
        ShowStatus(message);
    }
}
