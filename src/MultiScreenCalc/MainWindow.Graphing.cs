using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MultiScreenCalc.Controls;
using MultiScreenCalc.Core;
using MultiScreenCalc.Services;
using MultiScreenCalc.ViewModels;

namespace MultiScreenCalc;

/// <summary>
/// Graphing mode: every screen with a function of x (y = x² − 4, sin(x)…) is drawn on a graph beside the calculator,
/// in that screen's color. The keypad is the scientific one with an x key.
/// </summary>
public partial class MainWindow
{
    private const double GraphKeypadHeight = 34 + 7 * 53;
    private const double DefaultGraphWidth = 440;
    private const double GraphMinWidth = 240;

    private static readonly string[,] GraphLayout =
    {
        { "2nd", "pi", "euler", "C", "back" },
        { "sqr", "inv", "abs", "varx", "mod" },
        { "sqrt", "(", ")", "fact", "÷" },
        { "pow", "7", "8", "9", "×" },
        { "pow10", "4", "5", "6", "−" },
        { "log", "1", "2", "3", "+" },
        { "ln", "neg", "0", ".", "=" },
    };

    private readonly Dictionary<string, Button> _graphButtons = new();
    private Button? _graphAngleButton, _graphTrigButton, _graphFuncButton;
    private GraphView? _graph;
    private bool _graphShown, _graphTransition;

    // ===================== Keypad =====================

    private void BuildGraphingKeypad()
    {
        var g = GraphKeypad;
        g.Children.Clear();
        g.RowDefinitions.Clear();
        g.ColumnDefinitions.Clear();
        _graphButtons.Clear();
        foreach (double h in new double[] { 34, 53, 53, 53, 53, 53, 53, 53 })
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
        for (int c = 0; c < 5; c++) g.ColumnDefinitions.Add(new ColumnDefinition());

        var top = new StackPanel { Orientation = Orientation.Horizontal };
        _graphAngleButton = GraphFlat("angle", GraphAngleText(), "Angle unit for trigonometry on the graph: radians, degrees or gradians. Click to change.", 58);
        _graphTrigButton = GraphFlat("trig", DropLabel("θ", "Trigonometry"), "sin, cos, tan, sec, csc, cot — inverse and hyperbolic too", 128);
        _graphFuncButton = GraphFlat("func", DropLabel("ƒ", "Function"), "Absolute value, floor, ceiling and random number", 108);
        top.Children.Add(_graphAngleButton);
        top.Children.Add(_graphTrigButton);
        top.Children.Add(_graphFuncButton);
        Place(g, top, 0, 0, 5);

        for (int r = 0; r < GraphLayout.GetLength(0); r++)
            for (int c = 0; c < GraphLayout.GetLength(1); c++)
                Place(g, MakeGraphKey(GraphLayout[r, c]), 1 + r, c, 1);
    }

    private Button GraphFlat(string tag, object content, string tip, double minWidth)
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
        _graphButtons[tag] = b;
        return b;
    }

    private Button MakeGraphKey(string tag)
    {
        bool digitLike = (tag.Length == 1 && char.IsDigit(tag[0])) || tag is "." or "neg" or "varx";
        string style = digitLike ? "KeyDigit" : tag == "=" ? "KeyEquals" : "KeyFunc";
        var (content, tip) = tag switch
        {
            "varx" => ((object)Rich(Italic("x", 22)), "The variable x: type a function such as 2x + 1 or sin(x) to graph it (X)"),
            "=" => (Glyph(""), "Finish this function and start the next one (Enter)"),
            _ => SciLabel(tag),
        };
        var b = new Button { Tag = tag, Style = (Style)FindResource(style), Content = content, ToolTip = tip };
        _graphButtons[tag] = b;
        return b;
    }

    private string GraphAngleText() => _vm.Settings.GraphAngle switch { "Deg" => "DEG", "Grad" => "GRAD", _ => "RAD" };

    private void CycleGraphAngle()
    {
        var next = _vm.GraphAngle switch
        {
            AngleMode.Rad => AngleMode.Deg,
            AngleMode.Deg => AngleMode.Grad,
            _ => AngleMode.Rad,
        };
        _vm.SetGraphAngle(next);
        if (_graphAngleButton != null) _graphAngleButton.Content = GraphAngleText();
        RefreshGraph();
        ShowToast(next switch { AngleMode.Deg => "Graphing in degrees", AngleMode.Grad => "Graphing in gradians", _ => "Graphing in radians" });
    }

    private void GraphKey_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string tag } b) return;
        EndRenameIfAny();
        CancelKeyMove();
        switch (tag)
        {
            case "2nd": ToggleSecond(); break;
            case "angle": CycleGraphAngle(); break;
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

    // ===================== Graph panel =====================

    private void BuildGraphPanel()
    {
        _graph = new GraphView
        {
            EmptyText = "Type a function of x on a screen — for example 2x + 1, x² − 4 or sin(x) — and it's drawn here in the screen's color.",
        };

        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = "GRAPH", FontSize = 10.5, Foreground = (Brush)FindResource("TextSecondary") });
        title.Children.Add(new TextBlock
        {
            Text = "Drag to move · scroll to zoom",
            FontSize = 12,
            Foreground = (Brush)FindResource("TextSecondary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        buttons.Children.Add(GraphIcon("", "Zoom in", () => _graph.Zoom(1.5)));
        buttons.Children.Add(GraphIcon("", "Zoom out", () => _graph.Zoom(1 / 1.5)));
        buttons.Children.Add(GraphIcon("", "Reset the view (or double-click the graph)", () => _graph.ResetView()));
        buttons.Children.Add(GraphIcon("", "Copy the graph as a picture", CopyGraphImage));

        var header = new Grid { Margin = new Thickness(12, 8, 6, 8) };
        title.Margin = new Thickness(0, 0, 130, 0);
        header.Children.Add(title);
        header.Children.Add(buttons);
        DockPanel.SetDock(header, Dock.Top);

        var dock = new DockPanel { LastChildFill = true };
        dock.Children.Add(header);
        dock.Children.Add(new Border { Margin = new Thickness(8, 0, 8, 8), Child = _graph, ClipToBounds = true });
        GraphPanel.Child = dock;
    }

    private Button GraphIcon(string glyph, string tip, Action onClick)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Width = 30, FontSize = 13, Content = glyph, ToolTip = tip };
        b.Click += (_, _) => { onClick(); FocusRoot(); };
        return b;
    }

    /// <summary>Rebuilds the list of functions to draw from the screens (Graphing mode only).</summary>
    private void RefreshGraph()
    {
        if (_graph == null || _mode != "Graphing") return;
        var angle = _vm.GraphAngle;
        _graph.Series = _vm.Screens
            .Where(s => s.IsFunction && !s.HasError && s.GraphColor != null)
            .Select(s =>
            {
                string expr = CalcEngine.PrepareForEval(s.Expression);
                return new GraphSeries(x => CalcEngine.EvaluateAt(expr, x, angle), s.GraphColor!.Value,
                                       "y = " + s.ResultText, s == _vm.Active);
            })
            .ToList();
    }

    private void CopyGraphImage()
    {
        if (_graph == null || _graph.ActualWidth < 1) return;
        double scale = VisualTreeHelper.GetDpi(_graph).DpiScaleX;
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(_graph.ActualWidth * scale), (int)Math.Ceiling(_graph.ActualHeight * scale),
                                         96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(_graph);
        try
        {
            Clipboard.SetImage(rtb);
            ShowToast("Copied the graph");
        }
        catch (Exception ex)
        {
            Log.Warn("The graph couldn't be copied to the clipboard", ex);
            ShowToast("Couldn't copy to the clipboard — try again");
        }
    }

    /// <summary>
    /// Shows or hides the graph beside the calculator. Like the tape, the window grows by the graph's width so the
    /// calculator stays put, and dragging the window's right edge resizes only the graph.
    /// </summary>
    private void ApplyGraphPanel(bool show, bool adjustWindow)
    {
        if (show == _graphShown) return;
        var s = _vm.Settings;
        bool measured = IsLoaded && Root.ActualWidth > 0;
        double chrome = measured ? Math.Max(0, ActualWidth - Root.ActualWidth) : 16;
        double graphWidth = s.GraphWidth >= GraphMinWidth ? s.GraphWidth : DefaultGraphWidth;

        _graphTransition = true;
        Dispatcher.BeginInvoke(new Action(() => _graphTransition = false), DispatcherPriority.ContextIdle);
        // Width (not ActualWidth): the tape may have just been closed, and the layout hasn't caught up yet.
        double windowWidth = double.IsNaN(Width) ? ActualWidth : Width;

        if (show)
        {
            double calcWidth = measured ? MainCol.ActualWidth : (s.CalcWidth >= BaseMinWidth - chrome ? s.CalcWidth : 320);
            if (measured && WindowState != WindowState.Normal)
                calcWidth = Math.Max(BaseMinWidth - chrome, Root.ActualWidth - graphWidth); // maximized: share the space
            if (adjustWindow && WindowState == WindowState.Normal)
            {
                Width = windowWidth + graphWidth;
                var work = SystemParameters.WorkArea;
                if (measured && Left + Width > work.Right) Left = Math.Max(work.Left, work.Right - Width);
            }
            MainCol.Width = new GridLength(calcWidth);
            GraphCol.Width = new GridLength(1, GridUnitType.Star);
            s.CalcWidth = calcWidth;
            MinWidth = calcWidth + GraphMinWidth + chrome;
            GraphPanel.Visibility = Visibility.Visible;
        }
        else
        {
            double current = GraphPanel.ActualWidth;
            if (current >= GraphMinWidth) s.GraphWidth = current;
            MainCol.Width = new GridLength(1, GridUnitType.Star);
            GraphCol.Width = GridLength.Auto;
            GraphPanel.Visibility = Visibility.Collapsed;
            MinWidth = BaseMinWidth;
            if (adjustWindow && measured && WindowState == WindowState.Normal) Width = Math.Max(BaseMinWidth, windowWidth - current);
        }
        _graphShown = show;
        TapeButton.IsEnabled = !show;
    }

    private void GraphPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_graphTransition && _graphShown && GraphPanel.ActualWidth >= GraphMinWidth) _vm.Settings.GraphWidth = GraphPanel.ActualWidth;
    }

    /// <summary>Entering Graphing mode: the tape makes way for the graph (and comes back afterwards).</summary>
    private void EnterGraphing(bool adjustWindow)
    {
        if (_shownTapeSide != "Off")
        {
            _vm.Settings.TapeHiddenByGraph = true;
            ApplyTapeSide("Off", adjustWindow);
        }
        ApplyGraphPanel(true, adjustWindow);
    }

    private void LeaveGraphing(bool adjustWindow)
    {
        ApplyGraphPanel(false, adjustWindow);
        if (_vm.Settings.TapeHiddenByGraph)
        {
            _vm.Settings.TapeHiddenByGraph = false;
            // After the window has shrunk back, so the tape's own resizing starts from the right width.
            if (IsLoaded)
                Dispatcher.BeginInvoke(new Action(() => { if (_mode != "Graphing") ApplyTapeSide(_vm.Settings.LastTapeSide, adjustWindow); }), DispatcherPriority.Loaded);
            else ApplyTapeSide(_vm.Settings.LastTapeSide, adjustWindow);
        }
    }
}
