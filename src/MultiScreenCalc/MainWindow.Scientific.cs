using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;
using MultiScreenCalc.ViewModels;

namespace MultiScreenCalc;

/// <summary>The scientific keypad (modelled on the Windows 11 Calculator's Scientific mode) and mode switching.</summary>
public partial class MainWindow
{
    private const double StdKeypadHeight = 32 + 6 * 53;
    private const double SciKeypadHeight = 30 + 32 + 34 + 7 * 53;
    private const double BaseMinHeight = 520;

    private static readonly string[,] SciLayout =
    {
        { "2nd", "pi", "euler", "C", "back" },
        { "sqr", "inv", "abs", "exp", "mod" },
        { "sqrt", "(", ")", "fact", "÷" },
        { "pow", "7", "8", "9", "×" },
        { "pow10", "4", "5", "6", "−" },
        { "log", "1", "2", "3", "+" },
        { "ln", "neg", "0", ".", "=" },
    };

    /// <summary>Keys whose meaning changes while "2nd" is on.</summary>
    private static readonly Dictionary<string, string> SecondFunctions = new()
    {
        ["sqr"] = "cube", ["sqrt"] = "cbrt", ["pow"] = "yroot", ["pow10"] = "pow2", ["log"] = "logbase", ["ln"] = "powe",
    };

    private readonly Dictionary<string, Button> _sciButtons = new();
    private string _mode = "Standard";
    private bool _second, _trigInverse, _trigHyp;
    private Button? _angleButton, _feButton, _trigButton, _funcButton;
    private Popup? _trigPopup, _funcPopup;

    private bool IsScientific => _mode == "Scientific";

    /// <summary>The keys of the keypad currently shown (for keyboard flashes and effects).</summary>
    private Dictionary<string, Button> CurrentKeyButtons => _mode switch
    {
        "Scientific" => _sciButtons,
        "Programmer" => _progButtons,
        "Time" => _timeButtons,
        "Graphing" => _graphButtons,
        _ => _keyButtons,
    };

    private static double KeypadHeightFor(string mode) => mode switch
    {
        "Scientific" => SciKeypadHeight,
        "Programmer" => ProgKeypadHeight,
        "Time" => TimeKeypadHeight,
        "Graphing" => GraphKeypadHeight,
        _ => StdKeypadHeight, // Standard and Date calculation
    };

    // ===================== Mode =====================

    /// <summary>
    /// Shows the Standard, Scientific or Programmer keypad, or the Date calculation panel. The window grows or
    /// shrinks by the difference in height, so the screens keep their space.
    /// </summary>
    private void ApplyMode(string mode, bool adjustWindow)
    {
        if (mode is not ("Scientific" or "Programmer" or "Date" or "Time" or "Graphing")) mode = "Standard";
        bool changed = mode != _mode;
        // Without a saved window size the window grows for the graph; a saved size already includes it.
        bool adjustWidth = IsLoaded || (_opts.Width == null && _vm.Settings.WindowWidth == null);
        if (changed && _mode == "Graphing") LeaveGraphing(adjustWidth);
        if (changed && mode == "Graphing") EnterGraphing(adjustWidth);
        double delta = KeypadHeightFor(mode) - KeypadHeightFor(_mode);
        double minHeight = BaseMinHeight + (KeypadHeightFor(mode) - StdKeypadHeight);

        if (changed && adjustWindow && WindowState == WindowState.Normal && delta != 0)
        {
            double current = double.IsNaN(Height) ? ActualHeight : Height;
            if (delta > 0)
            {
                Height = current + delta;
                MinHeight = minHeight;
                var work = SystemParameters.WorkArea;
                if (!double.IsNaN(Top) && Top + Height > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
            }
            else
            {
                MinHeight = minHeight;
                Height = Math.Max(minHeight, current + delta);
            }
        }
        else MinHeight = minHeight;

        Keypad.Visibility = mode == "Standard" ? Visibility.Visible : Visibility.Collapsed;
        SciKeypad.Visibility = mode == "Scientific" ? Visibility.Visible : Visibility.Collapsed;
        ProgKeypad.Visibility = mode == "Programmer" ? Visibility.Visible : Visibility.Collapsed;
        DatePanel.Visibility = mode == "Date" ? Visibility.Visible : Visibility.Collapsed;
        TimeKeypad.Visibility = mode == "Time" ? Visibility.Visible : Visibility.Collapsed;
        GraphKeypad.Visibility = mode == "Graphing" ? Visibility.Visible : Visibility.Collapsed;
        _mode = mode;
        if (mode == "Programmer") UpdateProgrammerUi();
        if (mode == "Time") UpdateTimeUi();
        if (_second) ToggleSecond();
        CancelKeyMove();
        if (_vm.Settings.Mode != mode)
        {
            _vm.SetMode(mode); // re-formats results (F-E only applies in scientific mode)
            if (IsLoaded) SaveSettings();
        }
        if (mode == "Graphing")
        {
            if (_graphAngleButton != null) _graphAngleButton.Content = GraphAngleText();
            RefreshGraph();
        }
    }

    // ===================== Building the keypad =====================

    private void BuildScientificKeypad()
    {
        var g = SciKeypad;
        g.Children.Clear();
        g.RowDefinitions.Clear();
        g.ColumnDefinitions.Clear();
        _sciButtons.Clear();
        foreach (double h in new double[] { 30, 32, 34, 53, 53, 53, 53, 53, 53, 53 })
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
        for (int c = 0; c < 5; c++) g.ColumnDefinitions.Add(new ColumnDefinition());

        // Row 0: angle unit and F-E
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        _angleButton = Flat("angle", AngleText(), "Angle unit for trigonometry: degrees, radians or gradians. Click to change.", 62);
        _feButton = Flat("fe", "F-E", "Show results in scientific notation, e.g. 1.25e+3", 56);
        top.Children.Add(_angleButton);
        top.Children.Add(_feButton);
        Place(g, top, 0, 0, 5);

        // Row 1: memory
        var mem = new UniformGrid { Rows = 1 };
        foreach (var (tag, tip) in new[] { ("MC", "Memory clear (Ctrl+L)"), ("MR", "Memory recall (Ctrl+R)"), ("M+", "Add result to memory (Ctrl+P)"),
                                           ("M−", "Subtract result from memory (Ctrl+Q)"), ("MS", "Store result in memory (Ctrl+M)") })
        {
            var b = new Button { Tag = tag, Style = (Style)FindResource("KeyMem"), ToolTip = tip };
            var label = new TextBlock { Text = tag };
            if (tag is "MC" or "MR")
                label.SetBinding(OpacityProperty, new Binding(nameof(_vm.HasMemory)) { Converter = (IValueConverter)FindResource("BoolToOpacity") });
            b.Content = label;
            _sciButtons[tag] = b;
            mem.Children.Add(b);
        }
        Place(g, mem, 1, 0, 5);

        // Row 2: Trigonometry and Function drop-downs
        var fn = new StackPanel { Orientation = Orientation.Horizontal };
        _trigButton = Flat("trig", DropLabel("θ", "Trigonometry"), "sin, cos, tan, sec, csc, cot — inverse and hyperbolic too", 132);
        _funcButton = Flat("func", DropLabel("ƒ", "Function"), "Absolute value, floor, ceiling and random number", 112);
        fn.Children.Add(_trigButton);
        fn.Children.Add(_funcButton);
        Place(g, fn, 2, 0, 5);

        // Rows 3–9: the keys
        for (int r = 0; r < SciLayout.GetLength(0); r++)
            for (int c = 0; c < SciLayout.GetLength(1); c++)
                Place(g, MakeSciKey(SciLayout[r, c]), 3 + r, c, 1);

        UpdateSciToggles();
    }

    private static void Place(Grid g, UIElement e, int row, int col, int span)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, col);
        Grid.SetColumnSpan(e, span);
        g.Children.Add(e);
    }

    private Button Flat(string tag, object content, string tip, double minWidth)
    {
        var b = new Button
        {
            Tag = tag,
            Style = (Style)FindResource("KeyMem"),
            Content = content,
            ToolTip = tip,
            MinWidth = minWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _sciButtons[tag] = b;
        return b;
    }

    private Button MakeSciKey(string tag)
    {
        bool digitLike = (tag.Length == 1 && char.IsDigit(tag[0])) || tag is "." or "neg";
        string style = digitLike ? "KeyDigit" : tag == "=" ? "KeyEquals" : "KeyFunc";
        var (content, tip) = SciLabel(tag);
        var b = new Button { Tag = tag, Style = (Style)FindResource(style), Content = content, ToolTip = tip };
        _sciButtons[tag] = b;
        return b;
    }

    // ===================== Labels =====================

    private static TextBlock Text(string s, double size = 16) => new() { Text = s, FontSize = size };

    private TextBlock Glyph(string g) => new() { Text = g, Style = (Style)FindResource("KeyGlyph") };

    private Run Italic(string s, double size = 17) =>
        new(s) { FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = size };

    private static Run Sup(string s, double size = 11) => new(s) { FontSize = size, BaselineAlignment = BaselineAlignment.Superscript };

    private static TextBlock Rich(params Inline[] parts)
    {
        var tb = new TextBlock { FontSize = 16 };
        tb.Inlines.AddRange(parts);
        return tb;
    }

    private object XPower(string p) => p == "y"
        ? Rich(Italic("x"), new Run("y") { FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = 12, BaselineAlignment = BaselineAlignment.Superscript })
        : Rich(Italic("x"), Sup(p));

    private object RootOf(string index) => Rich(
        index == "y" ? new Run("y") { FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = 11, BaselineAlignment = BaselineAlignment.Superscript }
                     : Sup(index, 10),
        new Run("√"), Italic("x"));

    private object PowerOf(string @base) => Rich(new Run(@base),
        new Run("x") { FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = 12, BaselineAlignment = BaselineAlignment.Superscript });

    private object DropLabel(string icon, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = 15, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 9, Margin = new Thickness(7, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    private string AngleText() => _vm.Settings.AngleMode switch { "Rad" => "RAD", "Grad" => "GRAD", _ => "DEG" };

    private (object Content, string? Tip) SciLabel(string tag) => tag switch
    {
        "2nd" => (Rich(new Run("2"), Sup("nd")), "2nd functions: x³, ∛x, ʸ√x, 2ˣ, logᵧx, eˣ"),
        "pi" => (Text("π", 18), "Pi (P)"),
        "euler" => (Text("e", 17), "Euler's number e"),
        "C" => (Text("C"), "Clear the screen (Esc)"),
        "back" => (Glyph(""), "Backspace"),
        "sqr" => (XPower("2"), "Square (Q)"),
        "cube" => (XPower("3"), "Cube"),
        "inv" => (Rich(Sup("1"), new Run("/"), Italic("x")), "Reciprocal (R)"),
        "abs" => (Rich(new Run("|"), Italic("x"), new Run("|")), "Absolute value (|)"),
        "exp" => (Text("exp", 15), "Scientific-notation entry: 2 exp 3 = 2×10³"),
        "mod" => (Text("mod", 15), "Remainder after division"),
        "sqrt" => (RootOf("2"), "Square root (@)"),
        "cbrt" => (RootOf("3"), "Cube root"),
        "(" or ")" => (Text(tag), tag == "(" ? "Open parenthesis" : "Close parenthesis"),
        "fact" => (Rich(Italic("n"), new Run("!")), "Factorial (!)"),
        "pow" => (XPower("y"), "Power (^)"),
        "yroot" => (RootOf("y"), "y-th root: x yroot y"),
        "pow10" => (PowerOf("10"), "10 to the power of x"),
        "pow2" => (PowerOf("2"), "2 to the power of x"),
        "log" => (Text("log", 15), "Common logarithm (L)"),
        "logbase" => (Rich(new Run("log"), new Run("y") { FontFamily = (FontFamily)FindResource("MathFont"), FontStyle = FontStyles.Italic, FontSize = 12, BaselineAlignment = BaselineAlignment.Subscript }, Italic("x")),
                      "Logarithm of x to base y"),
        "ln" => (Text("ln", 15), "Natural logarithm (N)"),
        "powe" => (PowerOf("e"), "e to the power of x"),
        "neg" => (Rich(Sup("+", 12), new Run("/"), new Run("−") { FontSize = 12, BaselineAlignment = BaselineAlignment.Subscript }), "Change sign (F9)"),
        "÷" => (Glyph(""), "Divide (/)"),
        "×" => (Glyph(""), "Multiply (*)"),
        "−" => (Glyph(""), "Subtract (-)"),
        "+" => (Glyph(""), "Add (+)"),
        "=" => (Glyph(""), "Calculate (Enter)"),
        "." => (Text(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, 20), null),
        _ => (Text(tag, 20), null),
    };

    // ===================== Toggles =====================

    private void ToggleSecond()
    {
        _second = !_second;
        foreach (var keys in new[] { _sciButtons, _graphButtons })
        {
            foreach (var (primary, secondary) in SecondFunctions)
            {
                if (!keys.TryGetValue(primary, out var b)) continue;
                var (content, tip) = SciLabel(_second ? secondary : primary);
                b.Content = content;
                b.ToolTip = tip;
            }
        }
        UpdateSciToggles();
    }

    private void CycleAngle()
    {
        var next = MainViewModel.ParseAngle(_vm.Settings.AngleMode) switch
        {
            AngleMode.Deg => AngleMode.Rad,
            AngleMode.Rad => AngleMode.Grad,
            _ => AngleMode.Deg,
        };
        _vm.SetAngleMode(next);
        UpdateSciToggles();
        ShowToast(next switch { AngleMode.Rad => "Angles in radians", AngleMode.Grad => "Angles in gradians", _ => "Angles in degrees" });
    }

    /// <summary>Shows which toggles (2nd, F-E) are on, and the current angle unit.</summary>
    private void UpdateSciToggles()
    {
        if (_angleButton != null) _angleButton.Content = AngleText();
        Highlight(_sciButtons.GetValueOrDefault("2nd"), _second);
        Highlight(_graphButtons.GetValueOrDefault("2nd"), _second);
        Highlight(_feButton, _vm.Settings.ScientificNotation);
    }

    private void Highlight(Button? b, bool on)
    {
        if (b?.Tag is not string tag) return;
        if (on)
        {
            b.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x4B, 0xA5));
            return;
        }
        KeyColorSetting? kc = null;
        _vm.Settings.KeyColors?.TryGetValue(tag, out kc);
        if (ColorUtil.TryParse(kc?.Background, out var bg)) b.Background = ColorUtil.Brush(bg);
        else b.ClearValue(Control.BackgroundProperty);
    }

    // ===================== Clicks =====================

    private void SciKey_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string tag } b) return;
        EndRenameIfAny();
        CancelKeyMove();
        switch (tag)
        {
            case "2nd": ToggleSecond(); break;
            case "angle": CycleAngle(); break;
            case "fe":
                _vm.SetScientificNotation(!_vm.Settings.ScientificNotation);
                UpdateSciToggles();
                break;
            case "trig": OpenTrigPopup(); break;
            case "func": OpenFuncPopup(); break;
            default:
                string key = _second && SecondFunctions.TryGetValue(tag, out var alt) ? alt : tag;
                GlowKey(b);
                GrowKey(b);
                _vm.Press(key);
                break;
        }
        FocusRoot();
    }

    // ===================== Trigonometry & Function pop-ups =====================

    private Popup MakePopup(UIElement target) => new()
    {
        StaysOpen = false,
        AllowsTransparency = true,
        PopupAnimation = PopupAnimation.Fade,
        Placement = PlacementMode.Bottom,
        PlacementTarget = target,
    };

    /// <summary>Menu-style frame with a drop shadow, matching the app's context menus.</summary>
    private UIElement PopupFrame(UIElement content, double width)
    {
        var grid = new Grid { Width = width, Margin = new Thickness(0, 4, 10, 10) };
        grid.Children.Add(new Border
        {
            Background = (Brush)FindResource("MenuBg"),
            CornerRadius = new CornerRadius(6),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.5 },
        });
        grid.Children.Add(new Border
        {
            Background = (Brush)FindResource("MenuBg"),
            BorderBrush = (Brush)FindResource("MenuBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4),
            Child = content,
        });
        return grid;
    }

    private Button PopupKey(object content, string? tip, Action onClick, bool highlighted = false)
    {
        var b = new Button { Style = (Style)FindResource("KeyFunc"), Content = content, ToolTip = tip, Height = 42 };
        if (highlighted) b.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x4B, 0xA5));
        b.Click += (_, _) => onClick();
        return b;
    }

    private void OpenTrigPopup()
    {
        _trigPopup ??= MakePopup(_trigButton!);
        _trigPopup.PlacementTarget = _mode == "Graphing" ? _graphTrigButton : _trigButton;
        _trigPopup.Child = BuildTrigPanel();
        _trigPopup.IsOpen = true;
    }

    private UIElement BuildTrigPanel()
    {
        var grid = new UniformGrid { Columns = 3 };
        grid.Children.Add(PopupKey(Rich(new Run("2"), Sup("nd")), "Inverse functions (sin⁻¹, cos⁻¹ …)",
            () => { _trigInverse = !_trigInverse; _trigPopup!.Child = BuildTrigPanel(); }, _trigInverse));
        grid.Children.Add(PopupKey(Text("hyp", 15), "Hyperbolic functions (sinh, cosh …)",
            () => { _trigHyp = !_trigHyp; _trigPopup!.Child = BuildTrigPanel(); }, _trigHyp));
        grid.Children.Add(new Border());
        foreach (string name in new[] { "sin", "cos", "tan", "sec", "csc", "cot" })
        {
            string tag = (_trigInverse ? "a" : "") + name + (_trigHyp ? "h" : "");
            string label = name + (_trigHyp ? "h" : "") + (_trigInverse ? "⁻¹" : "");
            grid.Children.Add(PopupKey(Text(label, 15), null, () => PressFromPopup(_trigPopup, tag)));
        }
        return PopupFrame(grid, 270);
    }

    private void OpenFuncPopup()
    {
        _funcPopup ??= MakePopup(_funcButton!);
        _funcPopup.PlacementTarget = _mode == "Graphing" ? _graphFuncButton : _funcButton;
        var grid = new UniformGrid { Columns = 2 };
        grid.Children.Add(PopupKey(Rich(new Run("|"), Italic("x"), new Run("|")), "Absolute value", () => PressFromPopup(_funcPopup, "abs")));
        grid.Children.Add(PopupKey(Rich(new Run("⌊"), Italic("x"), new Run("⌋")), "Floor: round down", () => PressFromPopup(_funcPopup, "floor")));
        grid.Children.Add(PopupKey(Rich(new Run("⌈"), Italic("x"), new Run("⌉")), "Ceiling: round up", () => PressFromPopup(_funcPopup, "ceil")));
        grid.Children.Add(PopupKey(Text("rand", 15), "Random number between 0 and 1", () => PressFromPopup(_funcPopup, "rand")));
        _funcPopup.Child = PopupFrame(grid, 190);
        _funcPopup.IsOpen = true;
    }

    private void PressFromPopup(Popup? popup, string key)
    {
        if (popup != null) popup.IsOpen = false;
        _vm.Press(key);
        FocusRoot();
    }
}
