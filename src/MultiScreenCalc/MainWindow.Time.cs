using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using MultiScreenCalc.Controls;

namespace MultiScreenCalc;

/// <summary>
/// The Time keypad: add and subtract times in h:mm:ss, with the active screen's time shown in hours, minutes,
/// seconds and milliseconds.
/// </summary>
public partial class MainWindow
{
    private const double TimeKeypadHeight = 4 * 24 + 4 + 34 + 6 * 53;

    private static readonly string[,] TimeLayout =
    {
        { ":", "CE", "C", "back" },
        { "(", ")", "%", "÷" },
        { "7", "8", "9", "×" },
        { "4", "5", "6", "−" },
        { "1", "2", "3", "+" },
        { "neg", "0", ".", "=" },
    };

    private readonly Dictionary<string, Button> _timeButtons = new();
    private readonly Dictionary<string, (Border Bar, TextBlock Label)> _unitRows = new();

    private void BuildTimeKeypad()
    {
        var g = TimeKeypad;
        g.Children.Clear();
        g.RowDefinitions.Clear();
        g.ColumnDefinitions.Clear();
        _timeButtons.Clear();
        _unitRows.Clear();
        foreach (double h in new double[] { 24, 24, 24, 24, 4, 34, 53, 53, 53, 53, 53, 53 })
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
        for (int c = 0; c < 4; c++) g.ColumnDefinitions.Add(new ColumnDefinition());

        // HRS / MIN / SEC / MS: the active screen's time as a total in each unit; click one to type plain numbers in it.
        var rows = new[]
        {
            ("Hours", "HRS", nameof(_vm.HoursText), "hours"),
            ("Minutes", "MIN", nameof(_vm.MinutesText), "minutes"),
            ("Seconds", "SEC", nameof(_vm.SecondsText), "seconds"),
            ("Milliseconds", "MS", nameof(_vm.MillisecondsText), "milliseconds"),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (unit, name, property, words) = rows[i];
            var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 4, 8, 4), Background = Brushes.Transparent };
            var label = new TextBlock { Text = name, Width = 38, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var value = new FitText { Mode = FitMode.Shrink, FontSize = 14, MinFontSize = 7, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            value.SetBinding(FitText.TextProperty, new Binding(property));
            var content = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Left);
            DockPanel.SetDock(label, Dock.Left);
            content.Children.Add(bar);
            content.Children.Add(label);
            content.Children.Add(value);
            var row = new Button
            {
                Tag = "unit" + unit,
                Style = (Style)FindResource("KeyMem"),
                Content = content,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = $"The time in {words}. Click to type plain numbers in {words} (90 = 90 {words}).",
            };
            row.Loaded += (_, _) => { row.ApplyTemplate(); if (row.Template.FindName("Cp", row) is ContentPresenter cp) { cp.HorizontalAlignment = HorizontalAlignment.Stretch; cp.Margin = new Thickness(6, 0, 6, 0); } };
            _unitRows[unit] = (bar, label);
            _timeButtons[(string)row.Tag] = row;
            Place(g, row, i, 0, 4);
        }

        // Unit keys and "Now"
        var units = new UniformGrid { Rows = 1 };
        foreach (var (tag, text, tip) in new[]
                 {
                     ("uh", "h", "Hours: 2 h = 2:00:00 (H)"),
                     ("umin", "min", "Minutes: 1 h 30 min = 1:30:00 (M)"),
                     ("us", "s", "Seconds (S)"),
                     ("ums", "ms", "Milliseconds"),
                     ("now", "Now", "The time of day right now, e.g. now − 9:15 = time since 9:15 (N)"),
                 })
        {
            var b = new Button { Tag = tag, Style = (Style)FindResource("KeyMem"), Content = text, ToolTip = tip };
            _timeButtons[tag] = b;
            units.Children.Add(b);
        }
        Place(g, units, 5, 0, 4);

        for (int r = 0; r < TimeLayout.GetLength(0); r++)
            for (int c = 0; c < TimeLayout.GetLength(1); c++)
                Place(g, MakeTimeKey(TimeLayout[r, c]), 6 + r, c, 1);

        UpdateTimeUi();
    }

    private Button MakeTimeKey(string tag)
    {
        bool digitLike = (tag.Length == 1 && char.IsDigit(tag[0])) || tag is "." or "neg";
        string style = digitLike ? "KeyDigit" : tag == "=" ? "KeyEquals" : "KeyFunc";
        var (content, tip) = tag switch
        {
            ":" => ((object)Text(":", 22), "Separates hours, minutes and seconds: 1:30 = 1 h 30 min, 0:01:30 = 90 s (:)"),
            "CE" => (Text("CE"), "Clear entry (Delete)"),
            "%" => (Glyph(""), "Percent: 1:00 + 10% = 1:06:00"),
            _ => SciLabel(tag),
        };
        var b = new Button { Tag = tag, Style = (Style)FindResource(style), Content = content, ToolTip = tip };
        _timeButtons[tag] = b;
        return b;
    }

    /// <summary>Marks the unit plain numbers are typed in.</summary>
    private void UpdateTimeUi()
    {
        var accent = (Brush)FindResource("AccentLight");
        foreach (var (unit, (bar, label)) in _unitRows)
        {
            bool on = unit == _vm.TimeUnit;
            bar.Background = on ? accent : Brushes.Transparent;
            label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            label.Foreground = on ? accent : (Brush)FindResource("TextPrimary");
        }
    }

    private void TimeKey_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string tag } b) return;
        EndRenameIfAny();
        CancelKeyMove();
        if (tag.StartsWith("unit", System.StringComparison.Ordinal))
        {
            string unit = tag[4..];
            _vm.SetTimeUnit(unit);
            UpdateTimeUi();
            ShowToast($"Plain numbers are now in {unit.ToLowerInvariant()}");
        }
        else
        {
            GlowKey(b);
            GrowKey(b);
            _vm.Press(tag);
        }
        FocusRoot();
    }
}
