using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;
using MultiScreenCalc.Services;
using MultiScreenCalc.ViewModels;
using MultiScreenCalc.Views;

namespace MultiScreenCalc;

public partial class MainWindow : Window
{
    /// <summary>Palette for backgrounds (screens and keys).</summary>
    private static readonly string[] FillSwatches =
    {
        "#2A4BA5", "#1E6FD9", "#0F7B8A", "#1F8A4C", "#5E8A1F", "#B7791F",
        "#C2571A", "#B3261E", "#A3245A", "#7B3FB5", "#4B3FB5", "#6B4F3A",
        "#F2C94C", "#D9D9DE", "#3E3E44", "#3B3B3B", "#323232", "#1E1E1E",
    };

    /// <summary>Palette for text (digits, names, key labels, tape).</summary>
    private static readonly string[] TextSwatches =
    {
        "#FFFFFF", "#E6E6E6", "#B0B0B0", "#7A7A7A", "#3A3A3A", "#000000",
        "#FFE08A", "#F2C94C", "#F38064", "#FF6B6B", "#FF8AD8", "#C9A7FF",
        "#9CB8FF", "#6FD3FF", "#7BE0C3", "#8FE388", "#2A4BA5", "#1F8A4C",
    };

    private static readonly (string Label, int Places)[] DecimalOptions =
    {
        ("Automatic", -1), ("0", 0), ("1", 1), ("2   (0.00)", 2), ("3", 3), ("4", 4), ("6", 6), ("8", 8),
    };

    /// <summary>Six screens of this height fit in the default window before scrolling starts.</summary>
    private const double MinScreenHeight = 52;
    private const double DefaultTapeWidth = 220;
    private const double TapeMinWidth = 150;
    private const double BaseMinWidth = 300;

    private static readonly (string Label, double Size)[] TapeSizes =
    {
        ("Small", 12), ("Medium", 13.5), ("Large", 15.5), ("Extra large", 18), ("Huge", 22),
    };

    private readonly MainViewModel _vm;
    private readonly StartupOptions _opts;
    private readonly DispatcherTimer _autosaveTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly Dictionary<string, Button> _keyButtons = new();
    private Action<string?>? _colorApply;
    private string[] _keyLayout = KeypadLayout.Default.ToArray();
    private readonly Dictionary<string, Style> _keyHomeStyle = new();
    private string? _movingKey;
    private ScreenViewModel? _dragCandidate;
    private Point _dragStart;
    private DragState? _drag;
    private DispatcherTimer? _autoScrollTimer;
    private TextBox? _renameBox;
    private string _shownTapeSide = "Off";
    private bool _tapeTransition;
    private readonly bool _firstRun;

    public MainWindow(StartupOptions opts)
    {
        _opts = opts;
        InitializeComponent();
        WindowTheming.UseDarkTitleBar(this);

        AppSettings settings = opts.NoSave ? new AppSettings() : (Storage.LoadSettings() ?? new AppSettings { Version = AppSettings.CurrentVersion });
        if (settings.Version < 2)
        {
            // Version 1 windows were shorter; the fixed-size keypad needs this height for six screens.
            if (settings.WindowHeight is double oldHeight && oldHeight < Height) settings.WindowHeight = Height;
        }
        if (settings.Version < 3)
        {
            // Version 3 matches the Windows Calculator's width; narrow wider saved windows to it.
            double target = Width + (settings.TapeSide is "Left" or "Right" ? DefaultTapeWidth : 0);
            if (settings.WindowWidth is double oldWidth && oldWidth > target) settings.WindowWidth = target;
        }
        settings.Version = AppSettings.CurrentVersion;
        if (opts.Tape != null) settings.TapeSide = opts.Tape;
        _vm = new MainViewModel(settings);

        SessionState? state = null;
        if (opts.OpenFile != null)
        {
            state = Storage.ReadSessionFile(opts.OpenFile);
            if (state != null && string.IsNullOrWhiteSpace(state.Name)) state.Name = Path.GetFileNameWithoutExtension(opts.OpenFile);
        }
        else if (opts.Demo) state = DemoData.Create();
        else if (!opts.NoSave)
        {
            state = Storage.LoadAutosave();
            _firstRun = state == null && !File.Exists(Storage.SettingsPath);
        }
        if (state != null) _vm.LoadSession(state, undoable: false, keepDirty: true);

        DataContext = _vm;

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _autosaveTimer.Tick += (_, _) => { _autosaveTimer.Stop(); SaveAutosave(); };
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(350)));
        };

        _vm.StateChanged += () =>
        {
            if (_opts.NoSave) return;
            _autosaveTimer.Stop();
            _autosaveTimer.Start();
        };
        _vm.SettingsChanged += SaveSettings;
        _vm.ToastRequested += ShowToast;
        _vm.ActiveChanged += () => Dispatcher.BeginInvoke(new Action(() => { if (_drag == null) GetCard(_vm.Active)?.BringIntoView(); }), DispatcherPriority.Loaded);
        _vm.PropertyChanged += Vm_PropertyChanged;
        _vm.Screens.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(new Action(UpdateScreenLayout), DispatcherPriority.Loaded);

        ApplyWindowSettings(settings);
        ApplyTapeSide(settings.TapeSide, adjustWindow: opts.Width == null && settings.WindowWidth == null);
        BuildScientificKeypad();
        BuildProgrammerKeypad();
        BuildDatePanel();
        BuildTimeKeypad();
        BuildGraphingKeypad();
        BuildGraphPanel();
        _vm.GraphChanged += () => Dispatcher.BeginInvoke(new Action(RefreshGraph), DispatcherPriority.Render);
        _vm.ActiveChanged += RefreshGraph;
        // A saved window height already fits the saved keypad; otherwise grow for the taller scientific keypad.
        // A --mode option goes through ApplyMode → SetMode so the engine switches mode too (not just the setting).
        ApplyMode(opts.Mode ?? settings.Mode, adjustWindow: opts.Height == null && settings.WindowHeight == null);
        Loaded += OnLoaded;
        ContentRendered += OnContentRendered;
        Closing += OnClosing;
    }

    // ===================== Lifecycle =====================

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        CollectKeyButtons(Keypad);
        foreach (var (tag, b) in _keyButtons) _keyHomeStyle[tag] = b.Style;
        _keyLayout = KeypadLayout.Normalize(_vm.Settings.KeyLayout);
        ApplyKeyLayout();
        DecimalKey.Content = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        UpdatePin();
        UpdateTitle();
        UpdateScreenLayout();
        FocusRoot();

        if (_opts.Keys != null)
        {
            foreach (char ch in _opts.Keys)
            {
                if (ch == 'N') _vm.AddScreen();
                else if (MapChar(ch, _mode) is { } k) _vm.Press(k);
            }
        }
        if (_firstRun) ShowToast("Tip: press F1 to see all keyboard shortcuts");
        _ = CheckForUpdatesInBackgroundAsync();
    }

    private void OnContentRendered(object? sender, EventArgs e)
    {
        if (_opts.ScreenshotPath is not { } path) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { SaveScreenshot(path); }
            finally { Close(); }
        }), DispatcherPriority.ApplicationIdle);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        EndRenameIfAny();
        if (_opts.NoSave) return;
        _autosaveTimer.Stop();
        SaveAutosave();
        SaveSettings();
    }

    private void ApplyWindowSettings(AppSettings s)
    {
        if (_opts.Width is int w && _opts.Height is int h)
        {
            Width = w;
            Height = h;
        }
        else if (s.WindowWidth is double ww && s.WindowHeight is double wh && s.WindowLeft is double wl && s.WindowTop is double wt
                 && ww >= MinWidth && wh >= MinHeight)
        {
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                  SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (screen.IntersectsWith(new Rect(wl + 40, wt, Math.Max(40, ww - 80), 30)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Width = ww;
                Height = Math.Min(wh, screen.Height);
                Left = wl;
                // Keep the bottom edge on screen if the window grew.
                Top = Math.Max(screen.Top, Math.Min(wt, screen.Bottom - Height));
            }
            if (s.WindowMaximized) WindowState = WindowState.Maximized;
        }
        Topmost = s.AlwaysOnTop;
    }

    private void SaveAutosave()
    {
        if (_opts.NoSave) return;
        try { Storage.SaveAutosave(_vm.ToState()); }
        catch (Exception ex) { TryLog(ex); }
    }

    private void SaveSettings()
    {
        if (_opts.NoSave) return;
        var s = _vm.Settings;
        Rect b = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (!b.IsEmpty && b.Width > 0 && b.Height > 0)
        {
            s.WindowLeft = b.Left;
            s.WindowTop = b.Top;
            s.WindowWidth = b.Width;
            s.WindowHeight = b.Height;
        }
        s.WindowMaximized = WindowState == WindowState.Maximized;
        try { Storage.SaveSettings(s); }
        catch (Exception ex) { TryLog(ex); }
    }

    private static void TryLog(Exception ex)
    {
        try { Storage.LogError(ex); } catch { /* ignore */ }
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SessionTitle)) UpdateTitle();
        else if (e.PropertyName == nameof(MainViewModel.TapeLines))
            Dispatcher.BeginInvoke(new Action(TapeScroll.ScrollToEnd), DispatcherPriority.Loaded);
    }

    private void UpdateTitle() =>
        Title = _vm.SessionName is { } n ? $"{n} – Multi-Screen Calculator" : "Multi-Screen Calculator";

    private void FocusRoot() => Keyboard.Focus(Root);

    /// <summary>A menu's Closed event can arrive after its action already focused a rename box or opened the color popup.</summary>
    private void FocusRootAfterMenu()
    {
        if (_renameBox == null && !ColorPopup.IsOpen && Keyboard.FocusedElement is not TextBox) FocusRoot();
    }

    // ===================== Layout =====================

    private void ScreensScroll_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateScreenLayout();

    /// <summary>Screens share the display area equally, and scroll once they'd get too small.</summary>
    private void UpdateScreenLayout()
    {
        if (_drag != null) return;
        double vh = ScreensScroll.ActualHeight;
        if (vh <= 0) return;
        int n = Math.Max(1, _vm.Screens.Count);
        double h = Math.Max(MinScreenHeight, Math.Floor(vh / n));
        ScreensList.Height = h * n;
        _vm.SetCardHeight(h);
        // Keep the active screen visible when the window is resized or screens are added/removed.
        Dispatcher.BeginInvoke(new Action(() => { if (_drag == null) GetCard(_vm.Active)?.BringIntoView(); }), DispatcherPriority.Loaded);
    }

    private FrameworkElement? GetCard(ScreenViewModel s) =>
        ScreensList.ItemContainerGenerator.ContainerFromItem(s) as FrameworkElement;

    // ===================== Tape =====================

    /// <summary>
    /// Shows the tape on the left or right ("Off" hides it). The window grows on that side so the calculator stays put.
    /// While it's shown the calculator column keeps a fixed width and the tape column takes the rest, so dragging
    /// the window's outer edge resizes only the tape.
    /// </summary>
    private void ApplyTapeSide(string side, bool adjustWindow = true)
    {
        if (side is not ("Left" or "Right")) side = "Off";
        if (side != "Off" && _mode == "Graphing")
        {
            ShowToast("The graph takes the tape's place in Graphing mode");
            return;
        }
        var s = _vm.Settings;
        string old = _shownTapeSide;
        bool wasVisible = old != "Off", nowVisible = side != "Off";
        bool measured = IsLoaded && Root.ActualWidth > 0;

        if (wasVisible && TapePanel.ActualWidth >= TapeMinWidth) s.TapeWidth = TapePanel.ActualWidth;
        double tapeWidth = s.TapeWidth >= TapeMinWidth ? s.TapeWidth : DefaultTapeWidth;

        // While the window resizes for the tape opening/closing, the tape briefly gets squeezed;
        // don't let those in-between sizes overwrite the width the user chose.
        _tapeTransition = true;
        Dispatcher.BeginInvoke(new Action(() => _tapeTransition = false), DispatcherPriority.ContextIdle);
        double chrome = measured ? Math.Max(0, ActualWidth - Root.ActualWidth) : 16;
        double calcWidth = !measured
            ? (s.CalcWidth >= BaseMinWidth - chrome ? s.CalcWidth : 320)
            : wasVisible ? MainCol.ActualWidth : Root.ActualWidth;
        if (measured && !wasVisible && nowVisible && WindowState != WindowState.Normal)
            calcWidth = Math.Max(BaseMinWidth - chrome, Root.ActualWidth - tapeWidth); // maximized: share the space

        MinWidth = BaseMinWidth;
        if (adjustWindow && !measured && !wasVisible && nowVisible)
            Width += tapeWidth; // starting up with the tape shown and no saved window size
        if (adjustWindow && measured && WindowState == WindowState.Normal && old != side)
        {
            if (!wasVisible && nowVisible)
            {
                if (side == "Left") Left -= tapeWidth;
                Width = ActualWidth + tapeWidth;
            }
            else if (wasVisible && !nowVisible)
            {
                double current = TapePanel.ActualWidth;
                Width = Math.Max(BaseMinWidth, ActualWidth - current);
                if (old == "Left") Left += current;
            }
            else if (wasVisible && nowVisible)
            {
                Left += side == "Left" ? -TapePanel.ActualWidth : TapePanel.ActualWidth;
            }
        }

        if (nowVisible)
        {
            MainCol.Width = new GridLength(calcWidth);
            (side == "Left" ? TapeColLeft : TapeColRight).Width = new GridLength(1, GridUnitType.Star);
            (side == "Left" ? TapeColRight : TapeColLeft).Width = GridLength.Auto;
            s.CalcWidth = calcWidth;
            MinWidth = calcWidth + TapeMinWidth + chrome;
        }
        else
        {
            MainCol.Width = new GridLength(1, GridUnitType.Star);
            TapeColLeft.Width = GridLength.Auto;
            TapeColRight.Width = GridLength.Auto;
        }
        Grid.SetColumn(TapePanel, side == "Left" ? 0 : 2);
        TapePanel.BorderThickness = side == "Left" ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        TapePanel.Visibility = nowVisible ? Visibility.Visible : Visibility.Collapsed;
        TapeButton.Background = nowVisible ? new SolidColorBrush(Color.FromArgb(0x55, 0x2A, 0x4B, 0xA5)) : Brushes.Transparent;
        _shownTapeSide = side;
        _vm.SetTapeSide(side);
    }

    private void TapePanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_tapeTransition && _shownTapeSide != "Off" && TapePanel.ActualWidth >= TapeMinWidth) _vm.Settings.TapeWidth = TapePanel.ActualWidth;
    }

    private void ToggleTape()
    {
        ApplyTapeSide(_shownTapeSide == "Off" ? _vm.Settings.LastTapeSide : "Off");
    }

    private void TapeToggle_Click(object sender, RoutedEventArgs e) => ToggleTape();
    private void TapeClose_Click(object sender, RoutedEventArgs e) => ApplyTapeSide("Off");

    private void TapeCopy_Click(object sender, RoutedEventArgs e)
    {
        string text = _vm.TapeText();
        if (text.Length == 0) { ShowToast("The tape is empty."); return; }
        SetClipboard(text, "Copied the tape");
    }

    private void TapeClear_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Active.History.Count == 0) return;
        _vm.ClearHistory(_vm.Active);
        ShowToast("Tape cleared — Ctrl+Z to undo");
    }

    private void TapeLine_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || (sender as FrameworkElement)?.DataContext is not TapeLine { Value: decimal v }) return;
        _vm.InsertValue(_vm.Active, v);
        ShowToast($"Inserted {_vm.Format(v)}");
        e.Handled = true;
    }

    /// <summary>Right-click anywhere on the tape: line actions (when on a line), text color and size, and tape actions.</summary>
    private void TapePanel_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        EndRenameIfAny();
        var line = (e.OriginalSource as FrameworkElement)?.DataContext as TapeLine;
        var cm = new ContextMenu { PlacementTarget = TapePanel, Placement = PlacementMode.MousePoint };
        if (line != null)
        {
            if (line.Value is decimal v) cm.Items.Add(Item("Insert this value", () => _vm.InsertValue(_vm.Active, v), "Double-click", ""));
            if (line.Item is { } h)
            {
                var screen = _vm.Active;
                cm.Items.Add(Item("Show this calculation on the screen", () => _vm.RestoreFromHistory(screen, h)));
                cm.Items.Add(Item("Copy calculation", () => SetClipboard($"{_vm.FormatExpr(h.Expression)} = {_vm.Format(h.Result)}", "Copied the calculation"), null, ""));
            }
            if (cm.Items.Count > 0) cm.Items.Add(new Separator());
        }

        cm.Items.Add(Item("Text color…", () => OpenColorPicker("Tape text color", _vm.Settings.TapeTextColor, TextSwatches, _vm.SetTapeTextColor),
            null, ""));
        var size = Submenu("Text size", "");
        foreach (var (label, pts) in TapeSizes)
        {
            double sz = pts;
            size.Items.Add(Item(label, () => _vm.SetTapeFontSize(sz), null, null, true, Math.Abs(_vm.TapeFontSize - sz) < 0.01));
        }
        cm.Items.Add(size);
        cm.Items.Add(new Separator());
        cm.Items.Add(Item("Copy the whole tape", () => TapeCopy_Click(this, new RoutedEventArgs()), null, line == null ? "" : null));
        cm.Items.Add(Item("Clear tape", () => TapeClear_Click(this, new RoutedEventArgs()), null, "", _vm.Active.History.Count > 0));
        var side = Submenu("Show on", "");
        side.Items.Add(Item("Left", () => ApplyTapeSide("Left"), null, null, true, _shownTapeSide == "Left"));
        side.Items.Add(Item("Right", () => ApplyTapeSide("Right"), null, null, true, _shownTapeSide == "Right"));
        cm.Items.Add(side);
        cm.Items.Add(Item("Hide tape", () => ApplyTapeSide("Off"), "Ctrl+T", ""));
        cm.Closed += (_, _) => FocusRootAfterMenu();
        cm.IsOpen = true;
        e.Handled = true;
    }

    // ===================== Keyboard =====================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0;
        bool shift = (mods & ModifierKeys.Shift) != 0;
        bool alt = (mods & ModifierKeys.Alt) != 0;

        if (_drag != null)
        {
            if (key == Key.Escape) EndDrag(commit: false);
            e.Handled = true;
            return;
        }
        if (ColorPopup.IsOpen && key == Key.Escape)
        {
            ColorPopup.IsOpen = false;
            e.Handled = true;
            return;
        }
        if (_movingKey != null && key == Key.Escape)
        {
            CancelKeyMove();
            ShowToast("Key move cancelled");
            e.Handled = true;
            return;
        }
        if (alt && !ctrl && (key is >= Key.D1 and <= Key.D6 or >= Key.NumPad1 and <= Key.NumPad6))
        {
            // Alt+1…6: Standard, Scientific, Programmer, Date calculation, Time calculation, Graphing.
            ApplyMode(key switch
            {
                Key.D2 or Key.NumPad2 => "Scientific",
                Key.D3 or Key.NumPad3 => "Programmer",
                Key.D4 or Key.NumPad4 => "Date",
                Key.D5 or Key.NumPad5 => "Time",
                Key.D6 or Key.NumPad6 => "Graphing",
                _ => "Standard",
            }, true);
            e.Handled = true;
            return;
        }
        if (alt) return;
        if (ctrl)
        {
            e.Handled = HandleCtrlKey(key, shift);
            return;
        }

        string? press = key switch
        {
            Key.Enter => "=",
            Key.Back => "back",
            Key.Escape => "C",
            Key.Delete => "CE",
            Key.F9 => "neg",
            _ => null,
        };
        if (press != null)
        {
            PressFromKeyboard(press);
            e.Handled = true;
            return;
        }

        switch (key)
        {
            case Key.Up: _vm.SelectRelative(-1); break;
            case Key.Down: _vm.SelectRelative(+1); break;
            case Key.Tab: _vm.SelectRelative(shift ? -1 : +1); break;
            case Key.F2: StartRename(_vm.Active); break;
            case Key.F1: ShowHelp(); break;
            default: return;
        }
        e.Handled = true;
    }

    private bool HandleCtrlKey(Key key, bool shift)
    {
        switch (key)
        {
            case Key.Z: if (shift) _vm.Redo(); else _vm.Undo(); return true;
            case Key.Y: _vm.Redo(); return true;
            case Key.N: _vm.AddScreen(); return true;
            case Key.D: _vm.Duplicate(_vm.Active); return true;
            case Key.Delete: _vm.Delete(_vm.Active); return true;
            case Key.Up: _vm.Move(_vm.Active, -1); return true;
            case Key.Down: _vm.Move(_vm.Active, +1); return true;
            case Key.C: if (shift) CopyAll(); else CopyResult(_vm.Active); return true;
            case Key.V: Paste(); return true;
            case Key.S: if (shift) SaveAs(); else Save(); return true;
            case Key.O: ShowSessions(); return true;
            case Key.T: if (shift) ToggleTopmost(); else ToggleTape(); return true;
            case Key.H: ToggleTape(); return true;
            case Key.B: OpenColorPopup(_vm.Active, null); return true;
            case Key.M: PressFromKeyboard("MS"); return true;
            case Key.P: PressFromKeyboard("M+"); return true;
            case Key.Q: PressFromKeyboard("M−"); return true;
            case Key.R: PressFromKeyboard("MR"); return true;
            case Key.L: PressFromKeyboard("MC"); return true;
        }
        if (key >= Key.D1 && key <= Key.D9) { _vm.SelectIndex(key - Key.D1); return true; }
        if (key >= Key.NumPad1 && key <= Key.NumPad9) { _vm.SelectIndex(key - Key.NumPad1); return true; }
        return false;
    }

    private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox || _drag != null) return;
        ModifierKeys m = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt);
        if (m == ModifierKeys.Control || m == ModifierKeys.Alt) return; // AltGr (Ctrl+Alt) still types characters
        bool handled = false;
        foreach (char ch in e.Text)
        {
            if (MapChar(ch, _mode) is { } k)
            {
                PressFromKeyboard(k);
                handled = true;
            }
        }
        if (handled) e.Handled = true;
    }

    /// <summary>
    /// Maps a typed character to a key. Letters for scientific functions only apply on the scientific keypad;
    /// on the programmer keypad a–f are hex digits and &amp; | ^ ~ &lt; &gt; are bitwise operators.
    /// </summary>
    internal static string? MapChar(char ch, string? mode = null)
    {
        if (ch >= '0' && ch <= '9') return ch.ToString();
        if (mode == "Programmer")
        {
            string? prog = ch switch
            {
                >= 'a' and <= 'f' => "x" + char.ToUpperInvariant(ch),
                >= 'A' and <= 'F' => "x" + ch,
                '&' => "and",
                '|' => "or",
                '^' => "xor",
                '~' => "not",
                '<' => "lsh",
                '>' => "rsh",
                _ => null,
            };
            if (prog != null) return prog;
        }
        if (mode == "Time")
        {
            string? time = ch switch
            {
                ':' => ":",
                'h' or 'H' => "uh",
                'm' or 'M' => "umin",
                's' or 'S' => "us",
                'n' or 'N' => "now",
                _ => null,
            };
            if (time != null) return time;
        }
        if (mode == "Graphing" && ch is 'x' or 'X') return "varx";
        if (mode is "Scientific" or "Graphing")
        {
            string? sci = ch switch
            {
                'p' or 'P' or 'π' => "pi",
                's' or 'S' => "sin",
                'o' or 'O' => "cos",
                't' or 'T' => "tan",
                'l' or 'L' => "log",
                'n' or 'N' => "ln",
                '|' => "abs",
                _ => null,
            };
            if (sci != null) return sci;
        }
        return ch switch
        {
            '^' => "pow",
            '!' => "fact",
            '.' => ".",
            ',' => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," ? "." : null,
            '+' => "+",
            '-' or '−' => "−",
            '*' or 'x' or 'X' or '×' => "×",
            '/' or '÷' or ':' => "÷",
            '(' => "(",
            ')' => ")",
            '%' => "%",
            '=' => "=",
            '@' or '√' => "sqrt",
            'q' or 'Q' or '²' => "sqr",
            'r' or 'R' => "inv",
            _ => null,
        };
    }

    private void PressFromKeyboard(string key)
    {
        EndRenameIfAny();
        if (CurrentKeyButtons.TryGetValue(key, out var b))
        {
            Flash(b);
            GlowKey(b);
            GrowKey(b);
        }
        _vm.Press(key);
    }

    private void CollectKeyButtons(DependencyObject parent)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is Button b && b.Tag is string tag) _keyButtons[tag] = b;
            if (child is DependencyObject d) CollectKeyButtons(d);
        }
    }

    private static void Flash(Button b)
    {
        if (b.Template?.FindName("Overlay", b) is UIElement overlay)
        {
            var anim = new DoubleAnimation(0.14, 0, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop };
            overlay.BeginAnimation(OpacityProperty, anim);
        }
    }

    private void Key_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button b && b.Tag is string key)
        {
            EndRenameIfAny();
            if (_movingKey != null) CompleteKeyMove(key);
            else
            {
                GlowKey(b);
                GrowKey(b);
                _vm.Press(key);
            }
            FocusRoot();
        }
    }

    // ===================== Screen cards (mouse) =====================

    private static ScreenViewModel? ScreenOf(object sender) => (sender as FrameworkElement)?.DataContext as ScreenViewModel;

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ScreenOf(sender) is not { } s) return;
        EndRenameIfAny();

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && s != _vm.Active)
        {
            _vm.InsertFromScreen(s);
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2 && e.OriginalSource is TextBlock { Name: "NameText" })
        {
            StartRename(s);
            e.Handled = true;
            return;
        }
        _vm.Activate(s);
        _dragCandidate = s;
        _dragStart = e.GetPosition(ScreensList);
        FocusRoot();
    }

    private void Card_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ScreenOf(sender) is not { } s || _drag != null) return;
        EndRenameIfAny();
        ShowScreenMenu(s, (UIElement)sender, PlacementMode.MousePoint);
        e.Handled = true;
    }

    private void MiniUp_Click(object sender, RoutedEventArgs e) { if (ScreenOf(sender) is { } s) _vm.Move(s, -1); }
    private void MiniDown_Click(object sender, RoutedEventArgs e) { if (ScreenOf(sender) is { } s) _vm.Move(s, +1); }
    private void MiniColor_Click(object sender, RoutedEventArgs e) { if (ScreenOf(sender) is { } s) OpenColorPopup(s, (UIElement)sender); }
    private void MiniMore_Click(object sender, RoutedEventArgs e) { if (ScreenOf(sender) is { } s) ShowScreenMenu(s, (UIElement)sender, PlacementMode.Bottom); }
    private void MiniDelete_Click(object sender, RoutedEventArgs e) { if (ScreenOf(sender) is { } s) _vm.Delete(s); }

    // ===================== Drag to reorder (with "lift" animation) =====================

    private sealed class DragState
    {
        public required ScreenViewModel Screen { get; init; }
        public required List<FrameworkElement> Containers { get; init; }
        public required TranslateTransform Move { get; init; }
        public required ScaleTransform Scale { get; init; }
        public required DropShadowEffect Shadow { get; init; }
        public int From { get; init; }
        public int Target { get; set; }
        public double Slot { get; init; }
        public double StartY { get; init; }
    }

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    private static DoubleAnimation Anim(double to, int ms) => new(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease };

    private void ScreensList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag != null)
        {
            UpdateDrag(e.GetPosition(ScreensList).Y);
            e.Handled = true;
            return;
        }
        if (_dragCandidate == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { _dragCandidate = null; return; }
        Point p = e.GetPosition(ScreensList);
        if (Math.Abs(p.Y - _dragStart.Y) < 6 || _vm.Screens.Count < 2) return;
        var s = _dragCandidate;
        _dragCandidate = null;
        if (BeginDrag(s, _dragStart.Y)) UpdateDrag(p.Y);
    }

    private void ScreensList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = null;
        if (_drag == null) return;
        EndDrag(commit: true);
        e.Handled = true;
    }

    private void ScreensList_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_drag != null) EndDrag(commit: true);
    }

    private bool BeginDrag(ScreenViewModel s, double startY)
    {
        var containers = new List<FrameworkElement>();
        for (int i = 0; i < _vm.Screens.Count; i++)
        {
            if (ScreensList.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement fe) return false;
            containers.Add(fe);
        }
        int from = _vm.Screens.IndexOf(s);
        if (from < 0) return false;
        FrameworkElement card = containers[from];

        var scale = new ScaleTransform(1, 1);
        var move = new TranslateTransform();
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(move);
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        card.RenderTransform = group;
        var shadow = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0, Color = Colors.Black };
        card.Effect = shadow;
        Panel.SetZIndex(card, 100);
        foreach (var other in containers)
            if (other != card) other.RenderTransform = new TranslateTransform();

        // "Lift" the screen off the stack.
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1.04, 150));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1.04, 150));
        shadow.BeginAnimation(DropShadowEffect.OpacityProperty, Anim(0.65, 150));

        _drag = new DragState
        {
            Screen = s,
            Containers = containers,
            Move = move,
            Scale = scale,
            Shadow = shadow,
            From = from,
            Target = from,
            Slot = card.ActualHeight,
            StartY = startY,
        };
        _vm.IsDragging = true;
        Mouse.Capture(ScreensList, CaptureMode.SubTree);
        _autoScrollTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => AutoScrollDuringDrag(), Dispatcher);
        _autoScrollTimer.Start();
        return true;
    }

    private void UpdateDrag(double y)
    {
        var d = _drag;
        if (d == null || d.Slot <= 0) return;
        int n = d.Containers.Count;
        double dy = Math.Clamp(y - d.StartY, -d.From * d.Slot - d.Slot * 0.25, (n - 1 - d.From) * d.Slot + d.Slot * 0.25);
        d.Move.Y = dy;
        int target = Math.Clamp((int)Math.Floor((d.From * d.Slot + d.Slot / 2 + dy) / d.Slot), 0, n - 1);
        if (target == d.Target) return;
        d.Target = target;
        for (int i = 0; i < n; i++)
        {
            if (i == d.From) continue;
            double offset = 0;
            if (d.From < target && i > d.From && i <= target) offset = -d.Slot;
            else if (d.From > target && i >= target && i < d.From) offset = d.Slot;
            if (d.Containers[i].RenderTransform is TranslateTransform t) t.BeginAnimation(TranslateTransform.YProperty, Anim(offset, 170));
        }
    }

    private void AutoScrollDuringDrag()
    {
        if (_drag == null) { _autoScrollTimer?.Stop(); return; }
        double y = Mouse.GetPosition(ScreensScroll).Y, h = ScreensScroll.ActualHeight, edge = 30, v = 0;
        if (y < edge) v = -Math.Min(14, (edge - y) / 2 + 2);
        else if (y > h - edge) v = Math.Min(14, (y - (h - edge)) / 2 + 2);
        if (v == 0) return;
        ScreensScroll.ScrollToVerticalOffset(ScreensScroll.VerticalOffset + v);
        UpdateDrag(Mouse.GetPosition(ScreensList).Y);
    }

    private void EndDrag(bool commit)
    {
        var d = _drag;
        if (d == null) return;
        _drag = null;
        _autoScrollTimer?.Stop();
        if (Mouse.Captured == ScreensList) ScreensList.ReleaseMouseCapture();

        int target = commit ? d.Target : d.From;
        if (!commit)
        {
            foreach (var c in d.Containers)
                if (c.RenderTransform is TranslateTransform t) t.BeginAnimation(TranslateTransform.YProperty, Anim(0, 150));
        }
        // Settle the screen into its new slot, then commit the move.
        var settle = Anim((target - d.From) * d.Slot, 160);
        settle.Completed += (_, _) =>
        {
            foreach (var c in d.Containers)
            {
                c.RenderTransform = Transform.Identity;
                c.Effect = null;
                Panel.SetZIndex(c, 0);
            }
            _vm.IsDragging = false;
            if (target != d.From) _vm.MoveTo(d.Screen, target);
            UpdateScreenLayout();
        };
        d.Move.BeginAnimation(TranslateTransform.YProperty, settle);
        d.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1, 160));
        d.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 160));
        d.Shadow.BeginAnimation(DropShadowEffect.OpacityProperty, Anim(0, 160));
    }

    // ===================== Rename =====================

    private void StartRename(ScreenViewModel s)
    {
        EndRenameIfAny();
        _vm.Activate(s);
        s.IsEditingName = true;
    }

    private void NameEdit_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox tb || e.NewValue is not true || tb.DataContext is not ScreenViewModel s) return;
        tb.Text = s.Name;
        _renameBox = tb;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            tb.Focus();
            tb.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void NameEdit_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (e.Key == Key.Enter) { CommitRename(tb, cancel: false); e.Handled = true; }
        else if (e.Key == Key.Escape) { CommitRename(tb, cancel: true); e.Handled = true; }
    }

    private void NameEdit_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox tb) CommitRename(tb, cancel: false);
    }

    private void CommitRename(TextBox tb, bool cancel)
    {
        if (tb.DataContext is not ScreenViewModel s || !s.IsEditingName) return;
        if (!cancel) _vm.Rename(s, tb.Text);
        s.IsEditingName = false;
        _renameBox = null;
        FocusRoot();
    }

    private void EndRenameIfAny()
    {
        if (_renameBox != null) CommitRename(_renameBox, cancel: false);
    }

    // ===================== Color picker =====================

    /// <summary>
    /// Opens the shared color picker. <paramref name="apply"/> receives "#RRGGBB", or null for "Default".
    /// With no anchor the picker opens at the mouse.
    /// </summary>
    private void OpenColorPicker(string title, string? current, string[] palette, Action<string?> apply, UIElement? anchor = null)
    {
        EndRenameIfAny();
        _colorApply = apply;
        SwatchList.ItemsSource = palette;
        ColorPopup.PlacementTarget = anchor ?? this;
        ColorPopup.Placement = anchor == null ? PlacementMode.MousePoint : PlacementMode.Bottom;
        HexBox.Text = current ?? "";
        ColorPopupTitle.Text = title;
        ColorPopup.IsOpen = true;
    }

    private void OpenColorPopup(ScreenViewModel s, UIElement? anchor) =>
        OpenColorPicker($"Background of “{s.Name}”", s.ColorHex, FillSwatches, hex => _vm.SetColor(s, hex), anchor ?? GetCard(s));

    private void ApplyPickedColor(string? hex)
    {
        var apply = _colorApply;
        ColorPopup.IsOpen = false;
        apply?.Invoke(hex);
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex }) ApplyPickedColor(hex);
    }

    private void ColorDefault_Click(object sender, RoutedEventArgs e) => ApplyPickedColor(null);

    private void HexApply_Click(object sender, RoutedEventArgs e) => ApplyHex();

    private void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ApplyHex(); e.Handled = true; }
        else if (e.Key == Key.Escape) { ColorPopup.IsOpen = false; e.Handled = true; }
    }

    private void ApplyHex()
    {
        if (!ColorUtil.TryParse(HexBox.Text, out var c))
        {
            HexBox.Text = "#";
            HexBox.CaretIndex = 1;
            ShowToast("Enter a color like #3A7BD5");
            return;
        }
        ApplyPickedColor(ColorUtil.ToHex(c));
    }

    private void ColorMore_Click(object sender, RoutedEventArgs e)
    {
        var apply = _colorApply;
        string current = HexBox.Text;
        var palette = SwatchList.ItemsSource as string[] ?? FillSwatches;
        ColorPopup.IsOpen = false;
        if (apply == null) return;
        using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };
        if (ColorUtil.TryParse(current, out var c)) dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        dlg.CustomColors = palette.Take(16).Select(h =>
        {
            ColorUtil.TryParse(h, out var sc);
            return sc.R | (sc.G << 8) | (sc.B << 16); // COLORREF 0x00BBGGRR
        }).ToArray();
        if (dlg.ShowDialog(new Win32Owner(this)) == System.Windows.Forms.DialogResult.OK)
            apply(ColorUtil.ToHex(Color.FromRgb(dlg.Color.R, dlg.Color.G, dlg.Color.B)));
        FocusRoot();
    }

    private void ColorPopup_Closed(object? sender, EventArgs e) => FocusRoot();

    // ===================== Keypad customization =====================

    /// <summary>Places every key according to <see cref="_keyLayout"/>. A key's look follows where it sits:
    /// flat in the memory row, its own style (or a function-key style) on the keypad.</summary>
    private void ApplyKeyLayout()
    {
        var memStyle = (Style)FindResource("KeyMem");
        var funcStyle = (Style)FindResource("KeyFunc");
        foreach (var b in _keyButtons.Values) (b.Parent as Panel)?.Children.Remove(b);
        for (int i = 0; i < _keyLayout.Length; i++)
        {
            if (!_keyButtons.TryGetValue(_keyLayout[i], out var b)) continue;
            if (i < KeypadLayout.MemorySlots)
            {
                b.Style = memStyle;
                MemoryRow.Children.Add(b);
            }
            else
            {
                int slot = i - KeypadLayout.MemorySlots;
                Grid.SetRow(b, 1 + slot / KeypadLayout.Columns);
                Grid.SetColumn(b, slot % KeypadLayout.Columns);
                var home = _keyHomeStyle[_keyLayout[i]];
                b.Style = home == memStyle ? funcStyle : home;
                Keypad.Children.Add(b);
            }
        }
        ApplyKeyColors();
    }

    private void ApplyKeyColors()
    {
        var colors = _vm.Settings.KeyColors;
        // Colors are stored per key, so a digit colored on one keypad has the same color on the other.
        foreach (var b in _keyButtons.Values.Concat(_sciButtons.Values).Concat(_progButtons.Values)
                     .Concat(_timeButtons.Values).Concat(_graphButtons.Values))
        {
            if (b.Tag is not string tag) continue;
            KeyColorSetting? kc = null;
            colors?.TryGetValue(tag, out kc);
            if (ColorUtil.TryParse(kc?.Background, out var bg)) b.Background = ColorUtil.Brush(bg);
            else b.ClearValue(Control.BackgroundProperty);
            if (ColorUtil.TryParse(kc?.Foreground, out var fg)) b.Foreground = ColorUtil.Brush(fg);
            else b.ClearValue(Control.ForegroundProperty);
        }
        UpdateSciToggles();
    }

    // ----- Light-up effect when a key is pressed -----

    private static readonly (string Mode, string Label)[] GlowModes =
    {
        ("Off", "Off"), ("Flash", "Quick on, quick off"), ("QuickFade", "Quick on, fade off"), ("Fade", "Fade on, fade off"),
    };

    /// <summary>Brightness over time (0 = normal, 1 = full glow); Step = jump instead of fade.</summary>
    private static (double Ms, double Level, bool Step)[] GlowCurve(string mode) => mode switch
    {
        "Flash" => new[] { (0.0, 1.0, true), (170.0, 0.0, true) },
        "QuickFade" => new[] { (0.0, 1.0, true), (90.0, 1.0, false), (650.0, 0.0, false) },
        _ => new[] { (0.0, 0.0, true), (190.0, 1.0, false), (300.0, 1.0, false), (850.0, 0.0, false) },
    };

    private Color KeyBaseForeground(Button b, string tag)
    {
        KeyColorSetting? kc = null;
        _vm.Settings.KeyColors?.TryGetValue(tag, out kc);
        if (ColorUtil.TryParse(kc?.Foreground, out var custom)) return custom;
        b.ClearValue(Control.ForegroundProperty);
        return (b.Foreground as SolidColorBrush)?.Color ?? Colors.White;
    }

    private void RestoreKeyForeground(Button b, string tag)
    {
        KeyColorSetting? kc = null;
        _vm.Settings.KeyColors?.TryGetValue(tag, out kc);
        if (ColorUtil.TryParse(kc?.Foreground, out var custom)) b.Foreground = ColorUtil.Brush(custom);
        else b.ClearValue(Control.ForegroundProperty);
    }

    /// <summary>Makes the key's character light up in the chosen color, using the chosen timing.</summary>
    private void GlowKey(Button b)
    {
        string mode = _vm.Settings.KeyGlowMode;
        if (mode is not ("Flash" or "QuickFade" or "Fade") || b.Tag is not string tag) return;
        if (!ColorUtil.TryParse(_vm.Settings.KeyGlowColor, out var glow)) glow = Color.FromRgb(0x6F, 0xD3, 0xFF);
        Color baseColor = KeyBaseForeground(b, tag);
        var curve = GlowCurve(mode);

        // Character color
        var brush = new SolidColorBrush(baseColor);
        b.Foreground = brush;
        var colorAnim = new ColorAnimationUsingKeyFrames();
        // Soft halo around the character
        var halo = new DropShadowEffect { Color = glow, ShadowDepth = 0, BlurRadius = 14, Opacity = 0 };
        var haloAnim = new DoubleAnimationUsingKeyFrames();
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
        foreach (var (ms, level, step) in curve)
        {
            var t = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
            Color c = ColorUtil.Mix(baseColor, glow, level);
            c.A = (byte)Math.Round(baseColor.A + (255 - baseColor.A) * level);
            if (step)
            {
                colorAnim.KeyFrames.Add(new DiscreteColorKeyFrame(c, t));
                haloAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(level * 0.9, t));
            }
            else
            {
                colorAnim.KeyFrames.Add(new EasingColorKeyFrame(c, t, ease));
                haloAnim.KeyFrames.Add(new EasingDoubleKeyFrame(level * 0.9, t, ease));
            }
        }
        colorAnim.Completed += (_, _) => { if (b.Foreground == brush) RestoreKeyForeground(b, tag); };
        brush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnim);

        if (b.Template?.FindName("Cp", b) is UIElement cp)
        {
            cp.Effect = halo;
            haloAnim.Completed += (_, _) => { if (cp.Effect == halo) cp.Effect = null; };
            halo.BeginAnimation(DropShadowEffect.OpacityProperty, haloAnim);
        }
    }

    // ----- Grow effect when a key is pressed -----

    private readonly Dictionary<Button, object> _growTokens = new();

    /// <summary>
    /// Grows the key's character (1×–4×) and/or makes it bold, then returns it to normal.
    /// With "Animate" the size changes smoothly; otherwise it snaps. It draws above neighboring keys while large.
    /// </summary>
    private void GrowKey(Button b)
    {
        var s = _vm.Settings;
        if (!s.KeyGrowOnPress || b.Template?.FindName("Cp", b) is not FrameworkElement cp) return;
        double factor = Math.Clamp(Math.Round(s.KeyGrowFactor), 1, 4);
        bool bold = s.KeyGrowBold, animate = s.KeyGrowAnimate;
        if (factor <= 1 && !bold) return;

        var scale = new ScaleTransform(1, 1);
        cp.RenderTransformOrigin = new Point(0.5, 0.5);
        cp.RenderTransform = scale;
        if (bold) System.Windows.Documents.TextElement.SetFontWeight(cp, FontWeights.Bold);
        else cp.ClearValue(System.Windows.Documents.TextElement.FontWeightProperty);
        if (factor > 1)
        {
            TextOptions.SetTextFormattingMode(cp, TextFormattingMode.Ideal); // scales smoothly
            Panel.SetZIndex(b, 50);
            if (b.Parent == MemoryRow) Panel.SetZIndex(MemoryRow, 50);
        }

        var token = new object();
        _growTokens[b] = token;
        var anim = new DoubleAnimationUsingKeyFrames();
        if (animate)
        {
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(factor, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140)),
                new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)),
                new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        }
        else
        {
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(factor, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        }
        anim.Completed += (_, _) =>
        {
            if (!_growTokens.TryGetValue(b, out var current) || current != token) return; // a newer press took over
            _growTokens.Remove(b);
            cp.RenderTransform = Transform.Identity;
            cp.ClearValue(TextOptions.TextFormattingModeProperty);
            cp.ClearValue(System.Windows.Documents.TextElement.FontWeightProperty);
            Panel.SetZIndex(b, 0);
            if (!_growTokens.Keys.Any(k => k.Parent == MemoryRow)) Panel.SetZIndex(MemoryRow, 0);
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    private void UpdateGrow(Action<AppSettings> change, bool enable = true)
    {
        change(_vm.Settings);
        if (enable) _vm.Settings.KeyGrowOnPress = true; // choosing a size or Bold implies wanting the effect
        SaveSettings();
    }

    private MenuItem BuildGrowMenu()
    {
        var s = _vm.Settings;
        var menu = Submenu("Grow / bold when pressed", "");
        menu.Items.Add(Item("On", () => UpdateGrow(x => x.KeyGrowOnPress = !x.KeyGrowOnPress, enable: false), null, null, true, s.KeyGrowOnPress));
        menu.Items.Add(new Separator());
        foreach (var (factor, label) in new[] { (1.0, "1× (same size)"), (2.0, "2×"), (3.0, "3×"), (4.0, "4×") })
        {
            double f = factor;
            menu.Items.Add(Item(label, () => UpdateGrow(x => x.KeyGrowFactor = f), null, null, true, Math.Abs(s.KeyGrowFactor - f) < 0.01));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Bold", () => UpdateGrow(x => x.KeyGrowBold = !x.KeyGrowBold, enable: !s.KeyGrowBold), null, null, true, s.KeyGrowBold));
        menu.Items.Add(Item("Animate", () => UpdateGrow(x => x.KeyGrowAnimate = !x.KeyGrowAnimate, enable: false), null, null, true, s.KeyGrowAnimate));
        return menu;
    }

    private void SetGlowMode(string mode)
    {
        _vm.Settings.KeyGlowMode = mode;
        SaveSettings();
        if (mode != "Off") ShowToast("Keys will light up when pressed");
    }

    private void SetGlowColor(string? hex)
    {
        _vm.Settings.KeyGlowColor = ColorUtil.Normalize(hex) ?? "#6FD3FF";
        if (_vm.Settings.KeyGlowMode == "Off") _vm.Settings.KeyGlowMode = "QuickFade"; // picking a color implies wanting the effect
        SaveSettings();
    }

    private MenuItem BuildGlowMenu()
    {
        var glow = Submenu("Light up when pressed", "");
        foreach (var (mode, label) in GlowModes)
        {
            string m = mode;
            glow.Items.Add(Item(label, () => SetGlowMode(m), null, null, true, _vm.Settings.KeyGlowMode == m));
        }
        glow.Items.Add(new Separator());
        glow.Items.Add(Item("Light color…", () => OpenColorPicker("Key light-up color", _vm.Settings.KeyGlowColor, TextSwatches, SetGlowColor),
            null, ""));
        return glow;
    }

    // ----- Active screen highlight -----

    private MenuItem BuildHighlightMenu()
    {
        var s = _vm.Settings;
        var menu = Submenu("Screen highlight", "");
        menu.Items.Add(Item("Fill color…", () => OpenColorPicker("Active screen fill", s.HighlightFill == "None" ? null : s.HighlightFill,
            FillSwatches, hex => _vm.SetHighlightFill(hex)), null, ""));
        menu.Items.Add(Item("No fill color", () => _vm.SetHighlightFill(s.HighlightFill == "None" ? null : "None"), null, null, true, s.HighlightFill == "None"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Border color…", () => OpenColorPicker("Active screen border", s.HighlightBorder == "None" ? null : s.HighlightBorder,
            TextSwatches, hex => _vm.SetHighlightBorder(hex)), null, ""));
        menu.Items.Add(Item("No border", () => _vm.SetHighlightBorder(s.HighlightBorder == "None" ? null : "None"), null, null, true, s.HighlightBorder == "None"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Reset to default", () => { _vm.SetHighlightFill(null); _vm.SetHighlightBorder(null); }, null, "",
            s.HighlightFill != null || s.HighlightBorder != null));
        return menu;
    }

    private void SetKeyColor(string tag, bool background, string? hex)
    {
        var s = _vm.Settings;
        s.KeyColors ??= new Dictionary<string, KeyColorSetting>();
        if (!s.KeyColors.TryGetValue(tag, out var kc)) s.KeyColors[tag] = kc = new KeyColorSetting();
        if (background) kc.Background = ColorUtil.Normalize(hex);
        else kc.Foreground = ColorUtil.Normalize(hex);
        if (kc.Background == null && kc.Foreground == null) s.KeyColors.Remove(tag);
        if (s.KeyColors.Count == 0) s.KeyColors = null;
        ApplyKeyColors();
        SaveSettings();
    }

    private void ResetKeyColors(string? tag)
    {
        var s = _vm.Settings;
        if (s.KeyColors == null) return;
        if (tag == null) s.KeyColors = null;
        else
        {
            s.KeyColors.Remove(tag);
            if (s.KeyColors.Count == 0) s.KeyColors = null;
        }
        ApplyKeyColors();
        SaveSettings();
    }

    private void ResetKeyLayout()
    {
        CancelKeyMove();
        _keyLayout = KeypadLayout.Default.ToArray();
        _vm.Settings.KeyLayout = null;
        ApplyKeyLayout();
        SaveSettings();
        ShowToast("Keypad layout reset");
    }

    private void StartKeyMove(string tag)
    {
        CancelKeyMove();
        if (!_keyButtons.TryGetValue(tag, out var b)) return;
        _movingKey = tag;
        b.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(550))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        });
        ShowToast($"Click the key whose place “{KeypadLayout.DisplayName(tag)}” should take — they swap. Esc cancels.");
    }

    private void CancelKeyMove()
    {
        if (_movingKey != null && _keyButtons.TryGetValue(_movingKey, out var b)) b.BeginAnimation(OpacityProperty, null);
        _movingKey = null;
    }

    private void CompleteKeyMove(string target)
    {
        string? source = _movingKey;
        CancelKeyMove();
        if (source == null || source == target) return;
        if (!KeypadLayout.Swap(_keyLayout, source, target)) return;
        _vm.Settings.KeyLayout = KeypadLayout.IsDefault(_keyLayout) ? null : _keyLayout.ToList();
        ApplyKeyLayout();
        SaveSettings();
        ShowToast($"Moved “{KeypadLayout.DisplayName(source)}” — right-click any key to reset the layout");
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private void Keypad_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not { Tag: string tag } key) return;
        CancelKeyMove();
        EndRenameIfAny();
        string name = KeypadLayout.DisplayName(tag);
        KeyColorSetting? kc = null;
        _vm.Settings.KeyColors?.TryGetValue(tag, out kc);

        var cm = new ContextMenu { PlacementTarget = key, Placement = PlacementMode.MousePoint };
        cm.Items.Add(Item("Background color…", () => OpenColorPicker($"Background of the “{name}” key", kc?.Background, FillSwatches,
            hex => SetKeyColor(tag, true, hex), key), null, ""));
        cm.Items.Add(Item("Text color…", () => OpenColorPicker($"Text of the “{name}” key", kc?.Foreground, TextSwatches,
            hex => SetKeyColor(tag, false, hex), key), null, ""));
        cm.Items.Add(Item("Reset this key's colors", () => ResetKeyColors(tag), null, null, kc != null));
        cm.Items.Add(BuildGlowMenu());
        cm.Items.Add(BuildGrowMenu());
        cm.Items.Add(new Separator());
        cm.Items.Add(Item("Move this key…", () => StartKeyMove(tag), null, ""));
        cm.Items.Add(Item("Reset to default layout", ResetKeyLayout, null, "", !KeypadLayout.IsDefault(_keyLayout)));
        cm.Items.Add(Item("Reset all key colors", () => ResetKeyColors(null), null, null, _vm.Settings.KeyColors != null));
        if (!_keyButtons.ContainsValue(key))
        {
            // Rearranging keys is only available on the standard keypad.
            foreach (var mi in cm.Items.OfType<MenuItem>().Where(m => m.Header is "Move this key…" or "Reset to default layout").ToList())
                cm.Items.Remove(mi);
        }
        cm.Closed += (_, _) => FocusRootAfterMenu();
        cm.IsOpen = true;
        e.Handled = true;
    }

    // ===================== Menus =====================

    private static string EscapeAccess(string text) => text.Replace("_", "__");

    private MenuItem Item(string header, Action onClick, string? gesture = null, string? glyph = null, bool enabled = true, bool? check = null)
    {
        var mi = new MenuItem { Header = header, InputGestureText = gesture ?? "", IsEnabled = enabled };
        if (glyph != null) mi.Icon = new TextBlock { Text = glyph };
        if (check.HasValue)
        {
            mi.IsCheckable = true;
            mi.IsChecked = check.Value;
        }
        // Run after the menu has fully closed and handed focus back, so actions that open an
        // editor or popup (Rename, Color…) keep their focus.
        mi.Click += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, onClick);
        return mi;
    }

    private static MenuItem Submenu(string header, string? glyph = null)
    {
        var mi = new MenuItem { Header = header };
        if (glyph != null) mi.Icon = new TextBlock { Text = glyph };
        return mi;
    }

    private void ShowScreenMenu(ScreenViewModel s, UIElement target, PlacementMode placement)
    {
        int idx = _vm.Screens.IndexOf(s);
        int n = _vm.Screens.Count;
        bool isActive = s == _vm.Active;
        var cm = new ContextMenu { PlacementTarget = target, Placement = placement };

        cm.Items.Add(Item("Rename", () => StartRename(s), "F2", ""));
        var colors = Submenu("Colors", "");
        colors.Items.Add(Item("Background…", () => OpenColorPopup(s, GetCard(s)), isActive ? "Ctrl+B" : null, ""));
        colors.Items.Add(Item("Digits…", () => OpenColorPicker($"Digits of “{s.Name}”", s.DigitsColor, TextSwatches,
            hex => _vm.SetDigitsColor(s, hex), GetCard(s)), null, ""));
        colors.Items.Add(Item("Name…", () => OpenColorPicker($"Name of “{s.Name}”", s.NameColor, TextSwatches,
            hex => _vm.SetNameColor(s, hex), GetCard(s)), null, ""));
        colors.Items.Add(new Separator());
        colors.Items.Add(Item("Reset to default colors", () => _vm.ResetScreenColors(s), null, "", s.HasCustomColors));
        cm.Items.Add(colors);
        var move = Submenu("Move", "");
        move.Items.Add(Item("Up", () => _vm.Move(s, -1), isActive ? "Ctrl+↑" : null, "", idx > 0));
        move.Items.Add(Item("Down", () => _vm.Move(s, +1), isActive ? "Ctrl+↓" : null, "", idx < n - 1));
        move.Items.Add(Item("To the top", () => _vm.MoveTo(s, 0), null, null, idx > 0));
        move.Items.Add(Item("To the bottom", () => _vm.MoveTo(s, n - 1), null, null, idx < n - 1));
        move.IsEnabled = n > 1;
        cm.Items.Add(move);
        cm.Items.Add(new Separator());

        cm.Items.Add(Item("Copy result", () => CopyResult(s), isActive ? "Ctrl+C" : null, "", s.Value.HasValue));
        cm.Items.Add(Item("Copy calculation", () => CopyCalculation(s)));
        if (!isActive)
            cm.Items.Add(Item($"Use in “{EscapeAccess(_vm.Active.Name)}”", () => _vm.InsertFromScreen(s), "Ctrl+Click", "", s.Value.HasValue));
        cm.Items.Add(new Separator());

        bool showingThis = _shownTapeSide != "Off" && isActive;
        cm.Items.Add(Item(showingThis ? "Hide tape" : "Show tape", () =>
        {
            if (showingThis) { ApplyTapeSide("Off"); return; }
            _vm.Activate(s);
            if (_shownTapeSide == "Off") ApplyTapeSide(_vm.Settings.LastTapeSide);
        }, isActive ? "Ctrl+T" : null, ""));
        cm.Items.Add(Item("Include in total (Σ)", () => _vm.ToggleInclude(s), null, null, true, s.IncludeInTotal));
        cm.Items.Add(new Separator());

        cm.Items.Add(Item("Duplicate", () => _vm.Duplicate(s), isActive ? "Ctrl+D" : null));
        cm.Items.Add(Item("Clear", () => _vm.ClearScreen(s), isActive ? "Esc" : null, ""));
        cm.Items.Add(Item("Delete", () => _vm.Delete(s), isActive ? "Ctrl+Del" : null, ""));
        cm.Closed += (_, _) => FocusRootAfterMenu();
        cm.IsOpen = true;
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        EndRenameIfAny();
        var cm = new ContextMenu { PlacementTarget = MenuButton, Placement = PlacementMode.Bottom };
        cm.Items.Add(Item("Standard", () => ApplyMode("Standard", true), "Alt+1", null, true, _mode == "Standard"));
        cm.Items.Add(Item("Scientific", () => ApplyMode("Scientific", true), "Alt+2", null, true, _mode == "Scientific"));
        cm.Items.Add(Item("Programmer", () => ApplyMode("Programmer", true), "Alt+3", null, true, _mode == "Programmer"));
        cm.Items.Add(Item("Date calculation", () => ApplyMode("Date", true), "Alt+4", null, true, _mode == "Date"));
        cm.Items.Add(Item("Time calculation", () => ApplyMode("Time", true), "Alt+5", null, true, _mode == "Time"));
        cm.Items.Add(Item("Graphing", () => ApplyMode("Graphing", true), "Alt+6", null, true, _mode == "Graphing"));
        cm.Items.Add(new Separator());
        cm.Items.Add(Item("New screen", () => _vm.AddScreen(), "Ctrl+N", ""));
        cm.Items.Add(Item("Clear all screens", _vm.ClearAllScreens, null, ""));
        cm.Items.Add(new Separator());

        // Session
        var session = Submenu("Session", "");
        session.Items.Add(Item("Save", Save, "Ctrl+S", ""));
        session.Items.Add(Item("Save as…", SaveAs, "Ctrl+Shift+S", ""));
        var open = Submenu("Open", "");
        var sessions = Storage.ListSessions();
        if (sessions.Count == 0) open.Items.Add(new MenuItem { Header = "No saved sessions yet", IsEnabled = false });
        foreach (var si in sessions.Take(15))
        {
            string path = si.Path;
            open.Items.Add(Item(EscapeAccess(si.Name), () => LoadSessionFile(path), si.Modified.ToString("d", CultureInfo.CurrentCulture)));
        }
        session.Items.Add(open);
        session.Items.Add(Item("Manage sessions…", ShowSessions, "Ctrl+O"));
        session.Items.Add(Item("New session", _vm.NewSession, null, ""));
        session.Items.Add(new Separator());
        session.Items.Add(Item("Import from file…", ImportFile, null, ""));
        session.Items.Add(Item("Export to file…", ExportFile));
        cm.Items.Add(session);

        var export = Submenu("Copy & export", "");
        export.Items.Add(Item("Copy all screens as text", CopyAll, "Ctrl+Shift+C"));
        export.Items.Add(Item("Copy the tape", () => TapeCopy_Click(this, new RoutedEventArgs())));
        export.Items.Add(Item("Export screens to CSV…", ExportCsv));
        cm.Items.Add(export);
        cm.Items.Add(new Separator());

        // View
        var tape = Submenu("Tape", "");
        tape.Items.Add(Item("Hidden", () => ApplyTapeSide("Off"), null, null, true, _shownTapeSide == "Off"));
        tape.Items.Add(Item("On the left", () => ApplyTapeSide("Left"), null, null, true, _shownTapeSide == "Left"));
        tape.Items.Add(Item("On the right", () => ApplyTapeSide("Right"), null, null, true, _shownTapeSide == "Right"));
        cm.Items.Add(tape);
        var dec = Submenu("Decimal places", "");
        foreach (var opt in DecimalOptions)
        {
            int places = opt.Places;
            dec.Items.Add(Item(opt.Label, () => _vm.SetDecimalPlaces(places), null, null, true, _vm.Settings.DecimalPlaces == places));
        }
        cm.Items.Add(dec);
        cm.Items.Add(BuildHighlightMenu());
        var options = Submenu("Options", "");
        options.Items.Add(Item("Thousands separators", () => _vm.SetGrouping(!_vm.Settings.UseGrouping), null, null, true, _vm.Settings.UseGrouping));
        options.Items.Add(Item("New screen after “=”", () => _vm.SetNewScreenOnEquals(!_vm.Settings.NewScreenOnEquals), null, null, true, _vm.Settings.NewScreenOnEquals));
        options.Items.Add(Item("Always on top", ToggleTopmost, "Ctrl+Shift+T", null, true, Topmost));
        options.Items.Add(BuildGlowMenu());
        options.Items.Add(BuildGrowMenu());
        options.Items.Add(new Separator());
        options.Items.Add(Item("GitHub page", () => UpdateService.OpenInBrowser(AppInfo.RepoUrl), null, ""));
        options.Items.Add(Item("Check for updates…", () => _ = CheckForUpdatesNowAsync(), null, ""));
        options.Items.Add(Item("Check for updates automatically", ToggleAutoUpdateCheck, null, null, true, _vm.Settings.CheckForUpdates));
        cm.Items.Add(options);
        cm.Items.Add(new Separator());

        cm.Items.Add(Item("Keyboard shortcuts", ShowHelp, "F1", ""));
        cm.Items.Add(Item("About", ShowAbout, null, ""));
        cm.Closed += (_, _) => FocusRootAfterMenu();
        cm.IsOpen = true;
    }

    private void DecimalsChip_Click(object sender, RoutedEventArgs e)
    {
        var cm = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Top };
        foreach (var opt in DecimalOptions)
        {
            int places = opt.Places;
            cm.Items.Add(Item(opt.Label, () => _vm.SetDecimalPlaces(places), null, null, true, _vm.Settings.DecimalPlaces == places));
        }
        cm.Items.Add(new Separator());
        cm.Items.Add(Item("Thousands separators", () => _vm.SetGrouping(!_vm.Settings.UseGrouping), null, null, true, _vm.Settings.UseGrouping));
        cm.Closed += (_, _) => FocusRootAfterMenu();
        cm.IsOpen = true;
    }

    // ===================== Toolbar & status buttons =====================

    private void Undo_Click(object sender, RoutedEventArgs e) { EndRenameIfAny(); _vm.Undo(); }
    private void Redo_Click(object sender, RoutedEventArgs e) { EndRenameIfAny(); _vm.Redo(); }
    private void Save_Click(object sender, RoutedEventArgs e) => Save();
    private void Pin_Click(object sender, RoutedEventArgs e) => ToggleTopmost();
    private void AddScreen_Click(object sender, RoutedEventArgs e) { EndRenameIfAny(); _vm.AddScreen(); }
    private void MemoryChip_Click(object sender, RoutedEventArgs e) => _vm.MemoryRecall();

    private void TotalChip_Click(object sender, RoutedEventArgs e)
    {
        _vm.InsertTotal();
        ShowToast($"Inserted the total ({_vm.TotalText})");
    }

    private void ToggleTopmost()
    {
        _vm.Settings.AlwaysOnTop = !_vm.Settings.AlwaysOnTop;
        Topmost = _vm.Settings.AlwaysOnTop;
        UpdatePin();
        SaveSettings();
        ShowToast(Topmost ? "Keeping the calculator on top" : "No longer on top");
    }

    private void UpdatePin()
    {
        PinButton.Content = Topmost ? "" : "";
        PinButton.Background = Topmost ? new SolidColorBrush(Color.FromArgb(0x55, 0x2A, 0x4B, 0xA5)) : Brushes.Transparent;
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ===================== Clipboard =====================

    private void SetClipboard(string text, string toast)
    {
        try
        {
            Clipboard.SetText(text);
            ShowToast(toast);
        }
        catch
        {
            ShowToast("Couldn't access the clipboard — try again.");
        }
    }

    private void CopyResult(ScreenViewModel s)
    {
        if (s.Value is not decimal v)
        {
            ShowToast("Nothing to copy — this screen shows an error.");
            return;
        }
        string text = NumberFormatter.FormatResult(v, _vm.Settings.DecimalPlaces, false);
        SetClipboard(text, $"Copied {text}");
    }

    private void CopyCalculation(ScreenViewModel s) => SetClipboard(_vm.DescribeScreen(s), "Copied the calculation");

    private void CopyAll() => SetClipboard(_vm.ToPlainText(), "Copied all screens");

    private void Paste()
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                ShowToast("The clipboard has no text to paste.");
                return;
            }
            _vm.Paste(Clipboard.GetText());
        }
        catch
        {
            ShowToast("Couldn't access the clipboard — try again.");
        }
    }

    // ===================== Sessions & files =====================

    private void Save()
    {
        if (_vm.SessionName is { } name) SaveSessionAs(name);
        else SaveAs();
    }

    private void SaveAs()
    {
        EndRenameIfAny();
        string? name = InputDialog.Ask(this, "Save session", "Name this session so you can open it again later:",
            _vm.SessionName ?? $"Session {DateTime.Now:yyyy-MM-dd HH.mm}");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (!string.Equals(name, _vm.SessionName, StringComparison.OrdinalIgnoreCase) && Storage.SessionExists(name)
            && MessageBox.Show(this, $"A session named “{name}” already exists.\nDo you want to replace it?", "Save session",
                               MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        SaveSessionAs(name);
    }

    internal void SaveSessionAs(string name)
    {
        try
        {
            _vm.SessionName = name;
            _vm.MarkSaved();
            Storage.SaveSession(_vm.ToState());
            SaveAutosave();
            ShowToast($"Saved “{name}”");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "The session could not be saved.\n\n" + ex.Message, "Save session", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal bool LoadSessionFile(string path)
    {
        var st = Storage.ReadSessionFile(path);
        if (st == null)
        {
            MessageBox.Show(this, "That file couldn't be read as a calculator session.", "Open session", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (string.IsNullOrWhiteSpace(st.Name)) st.Name = Path.GetFileNameWithoutExtension(path);
        _vm.LoadSession(st, undoable: true);
        ShowToast($"Opened “{st.Name}” — Ctrl+Z to go back");
        return true;
    }

    internal string? CurrentSessionName => _vm.SessionName;

    internal void OnSessionRenamed(string oldName, string newName)
    {
        if (string.Equals(_vm.SessionName, oldName, StringComparison.OrdinalIgnoreCase)) _vm.SessionName = newName;
    }

    private void ImportFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import session",
            Filter = "Calculator sessions (*.mscalc)|*.mscalc|JSON files (*.json)|*.json|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) == true) LoadSessionFile(dlg.FileName);
        FocusRoot();
    }

    private void ExportFile()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export session",
            Filter = "Calculator sessions (*.mscalc)|*.mscalc",
            FileName = Storage.SafeFileName(_vm.SessionName ?? "Calculator session") + Storage.SessionExtension,
        };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                var st = _vm.ToState();
                st.SavedAt = DateTime.Now;
                st.Dirty = false;
                Storage.WriteSessionFile(dlg.FileName, st);
                ShowToast("Session exported");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The file could not be written.\n\n" + ex.Message, "Export session", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        FocusRoot();
    }

    private void ExportCsv()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export screens to CSV",
            Filter = "CSV files (*.csv)|*.csv",
            FileName = Storage.SafeFileName(_vm.SessionName ?? "Calculator screens") + ".csv",
        };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                File.WriteAllText(dlg.FileName, _vm.ToCsv(), new UTF8Encoding(true));
                ShowToast("Exported to CSV");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The file could not be written.\n\n" + ex.Message, "Export to CSV", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        FocusRoot();
    }

    // ===================== Updates =====================

    private readonly UpdateService _updates = new();

    /// <summary>Quietly checks GitHub a few seconds after start; shows the Update button if a newer release exists.</summary>
    private async System.Threading.Tasks.Task CheckForUpdatesInBackgroundAsync()
    {
        if (!_vm.Settings.CheckForUpdates || _opts.NoSave || _opts.ScreenshotPath != null) return;
        try
        {
            await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(3));
            var result = await _updates.CheckAsync();
            if (result.Outcome == UpdateCheckOutcome.UpdateAvailable && result.Release is { } release)
            {
                ShowUpdateButton(release);
                ShowToast($"Version {release.Version.ToString(3)} is available — click Update to install it");
            }
        }
        catch (Exception ex)
        {
            TryLog(ex);
        }
    }

    private void ShowUpdateButton(ReleaseInfo release)
    {
        UpdateButton.ToolTip = $"Version {release.Version.ToString(3)} is available (you have {AppInfo.VersionText}). Click to install.";
        UpdateButton.Visibility = Visibility.Visible;
    }

    private void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_updates.Available is { } release) ShowUpdateDialog(release);
        else _ = CheckForUpdatesNowAsync();
    }

    /// <summary>"Check for updates…": always asks GitHub and reports the result.</summary>
    private async System.Threading.Tasks.Task CheckForUpdatesNowAsync()
    {
        ShowToast("Checking for updates…");
        var result = await _updates.CheckAsync();
        switch (result.Outcome)
        {
            case UpdateCheckOutcome.UpdateAvailable when result.Release is { } release:
                ShowUpdateButton(release);
                ShowUpdateDialog(release);
                break;
            case UpdateCheckOutcome.UpToDate:
                ShowToast($"You're up to date (version {AppInfo.VersionText})");
                break;
            case UpdateCheckOutcome.NoReleases:
                ShowToast("No releases have been published yet");
                break;
            default:
                ShowToast(result.Error ?? "Couldn't check for updates");
                break;
        }
    }

    private void ShowUpdateDialog(ReleaseInfo release)
    {
        EndRenameIfAny();
        var dlg = new UpdateWindow(_updates, release) { Owner = this };
        dlg.ShowDialog();
        FocusRoot();
        if (dlg.InstallerStarted) Close(); // saves everything; the installer replaces the app and starts it again
    }

    private void ToggleAutoUpdateCheck()
    {
        _vm.Settings.CheckForUpdates = !_vm.Settings.CheckForUpdates;
        SaveSettings();
        ShowToast(_vm.Settings.CheckForUpdates ? "Will check for updates when the app starts" : "Automatic update checks turned off");
    }

    // ===================== Dialogs =====================

    private void ShowSessions()
    {
        EndRenameIfAny();
        new SessionsWindow(this) { Owner = this }.ShowDialog();
        FocusRoot();
    }

    private void ShowHelp()
    {
        HelpWindow.ShowFor(this);
        FocusRoot();
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            $"Multi-Screen Calculator {typeof(App).Assembly.GetName().Version?.ToString(3)}\n\n" +
            "A standard calculator whose display can be split into several independent screens. " +
            "Name them, color them, reorder them, keep a tape, and save the whole workspace as a session.\n\n" +
            "Your work is saved automatically. Saved sessions are kept in:\n" + Storage.SessionsDir + "\n\n" +
            "GitHub (source code, releases, updates):\n" + AppInfo.RepoUrl,
            "About", MessageBoxButton.OK, MessageBoxImage.Information);
        FocusRoot();
    }

    // ===================== Screenshot (used for automated checks) =====================

    private void SaveScreenshot(string path)
    {
        UpdateLayout();
        FrameworkElement content = Root;
        double w = content.ActualWidth, h = content.ActualHeight;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
                                         dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawRectangle((Brush)FindResource("WindowBg"), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
