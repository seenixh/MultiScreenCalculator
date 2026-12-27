using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MultiScreenCalc.Core;
using MultiScreenCalc.Services;

namespace MultiScreenCalc.Views;

/// <summary>
/// Options › Updates…: the version and Check for updates, a card for a new version (what's new, Download and install,
/// Release page, Skip this version), the two switches for automatic updates, what a check sends, and links to the
/// source code. The switches apply right away, like the rest of the Options menu.
/// </summary>
public sealed class UpdatesWindow : Window
{
    private readonly MainWindow _main;
    private readonly Brush _secondary;
    private readonly Button _check;
    private readonly TextBlock _status;
    private readonly Border _card;
    private readonly TextBlock _cardTitle;
    private readonly TextBox _notes;
    private readonly ProgressBar _progress;
    private readonly TextBlock _problem;
    private readonly Button _install;
    private readonly Button _skip;
    private readonly TextBlock _how;
    private readonly CheckBox _autoCheck;
    private readonly CheckBox _autoInstall;
    private CancellationTokenSource? _downloading;

    public UpdatesWindow(MainWindow main)
    {
        _main = main;
        Title = "Updates";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height * 0.92;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("DialogBg");
        Foreground = (Brush)Application.Current.FindResource("TextPrimary");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        WindowTheming.UseDarkTitleBar(this);
        _secondary = (Brush)Application.Current.FindResource("TextSecondary");
        var accent = (Brush)Application.Current.FindResource("AccentLight");

        var panel = new StackPanel { Margin = new Thickness(22, 16, 22, 18) };
        panel.Children.Add(new TextBlock { Text = "Updates and source code", FontSize = 18, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(Hint($"New versions are published on GitHub. {AppInfo.Name} can look for them and install one for you. " +
                                "Your screens, sessions and settings are kept.", top: 2));

        // The version, and Check for updates.
        var versionRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        _check = new Button { Content = "Check for updates", Padding = new Thickness(14, 5, 14, 5), VerticalAlignment = VerticalAlignment.Center };
        _check.Click += async (_, _) => await CheckAsync();
        DockPanel.SetDock(_check, Dock.Right);
        versionRow.Children.Add(_check);
        var versionText = new StackPanel();
        versionText.Children.Add(new TextBlock { Text = $"Version {Updates.CurrentText}", FontSize = 15, FontWeight = FontWeights.SemiBold });
        _status = Hint("", top: 2);
        versionText.Children.Add(_status);
        versionRow.Children.Add(versionText);
        panel.Children.Add(versionRow);

        // A new version.
        var card = new StackPanel();
        _cardTitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold };
        card.Children.Add(_cardTitle);
        _notes = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 200,
            FontSize = 12.5,
            Margin = new Thickness(0, 8, 0, 0),
        };
        card.Children.Add(_notes);
        _progress = new ProgressBar { Height = 6, Margin = new Thickness(0, 10, 0, 0), Maximum = 1, Visibility = Visibility.Collapsed };
        card.Children.Add(_progress);
        _problem = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x80)), TextWrapping = TextWrapping.Wrap,
                                   Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        card.Children.Add(_problem);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        _install = new Button { Content = "Download and install", IsDefault = true, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accentStyle) _install.Style = accentStyle; // Fluent's
        _install.Click += async (_, _) => await InstallAsync();
        var page = new Button { Content = "Release page", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0) };
        page.Click += (_, _) =>
            AppInfo.OpenInBrowser(_main.AvailableUpdate is { PageUrl.Length: > 0 } u ? u.PageUrl : AppInfo.ReleasesUrl);
        _skip = new Button { Content = "Skip this version", Padding = new Thickness(14, 5, 14, 5) };
        _skip.Click += (_, _) => Skip();
        buttons.Children.Add(_install);
        buttons.Children.Add(page);
        buttons.Children.Add(_skip);
        card.Children.Add(buttons);
        _how = Hint("", top: 10);
        card.Children.Add(_how);
        _card = new Border
        {
            Background = (Brush)Application.Current.FindResource("PanelBg"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(16, 12, 16, 14),
            Margin = new Thickness(0, 14, 0, 0),
            Child = card,
        };
        panel.Children.Add(_card);

        // Automatic updates.
        panel.Children.Add(Group("Automatic updates", accent));
        var s = _main.UpdateSettings;
        _autoCheck = new CheckBox { Content = "Check for updates automatically", IsChecked = s.CheckForUpdates, Margin = new Thickness(0, 4, 0, 0) };
        panel.Children.Add(_autoCheck);
        panel.Children.Add(Hint("About once a day, in the background.", left: 28));
        _autoInstall = new CheckBox { Content = "Install updates by themselves", IsChecked = s.InstallUpdatesAutomatically, Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(_autoInstall);
        panel.Children.Add(Hint("A new version is downloaded, checked and put in with nothing shown, when the PC has been left alone for " +
                                "a few minutes and the calculator isn't the window in front (it comes back as it was, with your screens), " +
                                "or when you close it. Off: the Update button in the toolbar says when there's a new version, and nothing " +
                                "is downloaded until you choose to. A skipped version is never installed.", left: 28));
        _autoCheck.Click += (_, _) => SaveSwitches();
        _autoInstall.Click += (_, _) => SaveSwitches();

        // What a check sends.
        panel.Children.Add(new TextBlock { Text = "What a check sends", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 0) });
        panel.Children.Add(Hint("Only a request to GitHub for the newest release, like opening the releases page in a browser. " +
                                "Nothing about you, this PC or your calculations.", top: 2));

        // Source code.
        panel.Children.Add(Group("Source code", accent));
        AddLink(panel, $"{AppInfo.Name} on GitHub", AppInfo.RepoUrl, "The source code, open for anyone to read and build.", accent);
        AddLink(panel, "All releases", AppInfo.ReleasesUrl, "Every version, with installers and what changed.", accent);
        AddLink(panel, "Report a problem or suggest an idea", AppInfo.IssuesUrl, "Opens GitHub Issues (a free GitHub account is needed to post).", accent);

        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right,
                                 Margin = new Thickness(0, 18, 0, 0), Padding = new Thickness(14, 5, 14, 5) };
        close.Click += (_, _) => Close();
        panel.Children.Add(close);

        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        ShowChecked();
        ShowUpdate();
        _main.UpdateChanged += OnUpdateChanged;
        Closed += (_, _) =>
        {
            _main.UpdateChanged -= OnUpdateChanged;
            _downloading?.Cancel();
        };
    }

    private TextBlock Hint(string text, double top = 0, double left = 0) =>
        new() { Text = text, Foreground = _secondary, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(left, top, 0, 0) };

    private static TextBlock Group(string text, Brush accent) =>
        new() { Text = text, Foreground = accent, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 2) };

    private void AddLink(Panel panel, string text, string url, string hint, Brush accent)
    {
        var link = new Hyperlink(new Run(text)) { Foreground = accent };
        link.Click += (_, _) => AppInfo.OpenInBrowser(url);
        panel.Children.Add(new TextBlock(link) { Margin = new Thickness(0, 6, 0, 0) });
        panel.Children.Add(Hint(hint, top: 1));
    }

    private void OnUpdateChanged()
    {
        ShowChecked();
        if (_downloading == null) ShowUpdate();
    }

    private void ShowChecked() =>
        _status.Text = _main.UpdateSettings.LastUpdateCheck is { } last ? $"Last checked {When(last)}." : "Not checked yet.";

    /// <summary>"today at 3:04 PM", "yesterday at …" or "Dec 8 at …".</summary>
    private static string When(DateTime t)
    {
        var today = DateTime.Today;
        string date = t.Date == today ? "today" : t.Date == today.AddDays(-1) ? "yesterday" : t.ToString("MMM d");
        return $"{date} at {t:t}";
    }

    /// <summary>The card for a newer version (hidden when there's none).</summary>
    private void ShowUpdate()
    {
        var s = _main.UpdateSettings;
        if (_main.AvailableUpdate is not { } u || u.Version <= Updates.Current)
        {
            _card.Visibility = Visibility.Collapsed;
            return;
        }
        _cardTitle.Text = $"Version {u.VersionText} is available";
        string notes = Releases.NotesToPlainText(u.Notes);
        _notes.Text = notes.Length > 0 ? notes : "No notes came with this release.";
        string how = Updates.FileFor(u) is null
            ? "This release has nothing this copy can update with. The release page has its downloads."
            : Updates.UsesInstaller(u)
                ? "Downloads the new installer from GitHub, checks it and runs it (it shows its progress), then the calculator opens again."
                : $"Downloads the new {Releases.ProgramName} from GitHub, checks it, swaps it in and opens it again.";
        how += " Your screens, sessions and settings are kept.";
        if (u.VersionText == s.UpdateFailed)
            how += " It couldn't be installed last time" + (s.InstallUpdatesAutomatically ? ", and tries again by itself a day later." : ".");
        else if (_main.UpdateWaiting)
            how += " It's downloaded already, and goes in by itself the next time the PC is left alone for a few minutes with the " +
                   "calculator in the background, or when you close it.";
        _how.Text = how;
        _install.IsEnabled = Updates.FileFor(u) != null;
        _skip.Visibility = _main.Skipped(u) ? Visibility.Collapsed : Visibility.Visible;
        _card.Visibility = Visibility.Visible;
    }

    private async System.Threading.Tasks.Task CheckAsync()
    {
        _check.IsEnabled = false;
        _status.Text = "Asking GitHub…";
        try
        {
            var u = await _main.CheckForUpdatesAsync(quiet: false);
            if (u != null && u.Version > Updates.Current)
                _status.Text = $"Version {u.VersionText} is available.";
            else
                _status.Text = $"This is the newest version (checked {When(DateTime.Now)}).";
        }
        catch (Exception ex) when (ex is UpdateException or OperationCanceledException or System.IO.IOException or System.Net.Http.HttpRequestException)
        {
            _status.Text = ex is UpdateException ? ex.Message : "GitHub couldn't be reached. Check your internet connection.";
        }
        finally
        {
            _check.IsEnabled = true;
        }
    }

    private void Skip()
    {
        if (_main.AvailableUpdate is not { } u) return;
        _main.UpdateSettings.SkipVersion = u.VersionText;
        _main.SaveUpdateSettings();
        _how.Text = $"No more reminders about version {u.VersionText}. It stays here if you change your mind.";
        _skip.Visibility = Visibility.Collapsed;
    }

    private void SaveSwitches()
    {
        var s = _main.UpdateSettings;
        s.CheckForUpdates = _autoCheck.IsChecked == true;
        s.InstallUpdatesAutomatically = _autoInstall.IsChecked == true;
        _main.SaveUpdateSettings();
    }

    /// <summary>Download and install: the button turns into Cancel while it downloads.</summary>
    private async System.Threading.Tasks.Task InstallAsync()
    {
        if (_downloading != null)
        {
            _downloading.Cancel();
            return;
        }
        if (_main.AvailableUpdate is not { } u) return;
        _downloading = new CancellationTokenSource();
        _install.Content = "Cancel";
        _install.IsDefault = false;
        _progress.Value = 0;
        _progress.Visibility = Visibility.Visible;
        _problem.Visibility = Visibility.Collapsed;
        try
        {
            var progress = new Progress<double>(p => _progress.Value = p);
            string? error = await _main.DownloadAndInstallAsync(u, progress, _downloading.Token);
            if (error != null)
            {
                Log.Warn("Update after a click: " + error);
                ShowProblem(error);
            }
            // Otherwise the calculator is closing for the update (and closes this window).
        }
        catch (OperationCanceledException)
        {
            ShowProblem("The download was canceled.");
        }
        catch (Exception ex) when (ex is UpdateException or System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Warn("Downloading the update failed", ex);
            ShowProblem(ex.Message);
        }
        finally
        {
            _downloading?.Dispose();
            _downloading = null;
            _install.Content = "Download and install";
            _install.IsDefault = true;
            _progress.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowProblem(string text)
    {
        _problem.Text = text;
        _problem.Visibility = Visibility.Visible;
    }
}
