using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using MultiScreenCalc.Controls;
using MultiScreenCalc.Core;

namespace MultiScreenCalc;

/// <summary>The Programmer keypad (modelled on the Windows 11 Calculator's Programmer mode).</summary>
public partial class MainWindow
{
    private const double ProgKeypadHeight = 4 * 24 + 4 + 34 + 6 * 53;

    private static readonly string[,] ProgLayout =
    {
        { "xA", "lsh", "rsh", "C", "back" },
        { "xB", "(", ")", "%", "÷" },
        { "xC", "7", "8", "9", "×" },
        { "xD", "4", "5", "6", "−" },
        { "xE", "1", "2", "3", "+" },
        { "xF", "neg", "0", ".", "=" },
    };

    private readonly Dictionary<string, Button> _progButtons = new();
    private readonly Dictionary<int, (Button Row, Border Bar, TextBlock Label)> _baseRows = new();
    private Button? _wordButton, _bitwiseButton, _shiftButton;
    private Popup? _bitwisePopup, _shiftPopup;

    private void BuildProgrammerKeypad()
    {
        var g = ProgKeypad;
        g.Children.Clear();
        g.RowDefinitions.Clear();
        g.ColumnDefinitions.Clear();
        _progButtons.Clear();
        _baseRows.Clear();
        foreach (double h in new double[] { 24, 24, 24, 24, 4, 34, 53, 53, 53, 53, 53, 53 })
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
        for (int c = 0; c < 5; c++) g.ColumnDefinitions.Add(new ColumnDefinition());

        // HEX / DEC / OCT / BIN: the active screen's value in every base; click one to type in that base.
        var rows = new[] { (16, "HEX", "HexText"), (10, "DEC", "DecText"), (8, "OCT", "OctText"), (2, "BIN", "BinText") };
        for (int i = 0; i < rows.Length; i++)
        {
            var (@base, name, property) = rows[i];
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
                Tag = "base" + @base,
                Style = (Style)FindResource("KeyMem"),
                Content = content,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = $"Show and type numbers in {(@base switch { 16 => "hexadecimal", 10 => "decimal", 8 => "octal", _ => "binary" })}",
            };
            content.Width = double.NaN;
            content.HorizontalAlignment = HorizontalAlignment.Stretch;
            // KeyMem centers its content; stretch it to the button's width instead.
            row.Loaded += (_, _) => { row.ApplyTemplate(); if (row.Template.FindName("Cp", row) is ContentPresenter cp) { cp.HorizontalAlignment = HorizontalAlignment.Stretch; cp.Margin = new Thickness(6, 0, 6, 0); } };
            _baseRows[@base] = (row, bar, label);
            _progButtons[(string)row.Tag] = row;
            Place(g, row, i, 0, 5);
        }

        // Word size, Bitwise, Bit shift
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        _wordButton = ProgFlat("word", _vm.WordSizeText, "Word size: QWORD (64-bit), DWORD (32), WORD (16), BYTE (8). Click to change.", 70);
        _bitwiseButton = ProgFlat("bitwise", DropLabel("&", "Bitwise"), "AND, OR, NOT, NAND, NOR, XOR", 104);
        _shiftButton = ProgFlat("shift", DropLabel("«", "Bit shift"), "Choose arithmetic, logical or rotating shifts for « and »", 110);
        controls.Children.Add(_wordButton);
        controls.Children.Add(_bitwiseButton);
        controls.Children.Add(_shiftButton);
        Place(g, controls, 5, 0, 5);

        for (int r = 0; r < ProgLayout.GetLength(0); r++)
            for (int c = 0; c < ProgLayout.GetLength(1); c++)
                Place(g, MakeProgKey(ProgLayout[r, c]), 6 + r, c, 1);

        UpdateProgrammerUi();
    }

    private Button ProgFlat(string tag, object content, string tip, double minWidth)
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
        _progButtons[tag] = b;
        return b;
    }

    private Button MakeProgKey(string tag)
    {
        bool digitLike = (tag.Length == 1 && char.IsDigit(tag[0])) || tag is "." or "neg";
        string style = digitLike ? "KeyDigit" : tag == "=" ? "KeyEquals" : "KeyFunc";
        var (content, tip) = tag switch
        {
            "xA" or "xB" or "xC" or "xD" or "xE" or "xF" => ((object)Text(tag[1].ToString(), 18), $"Hex digit {tag[1]}"),
            "lsh" => (Text("«", 20), "Shift left (<)"),
            "rsh" => (Text("»", 20), "Shift right (>)"),
            "%" => (Glyph(""), "Modulo: remainder after division (%)"),
            _ => SciLabel(tag),
        };
        var b = new Button { Tag = tag, Style = (Style)FindResource(style), Content = content, ToolTip = tip };
        _progButtons[tag] = b;
        return b;
    }

    /// <summary>Highlights the current base, greys out digits that don't exist in it, and shows the word size.</summary>
    private void UpdateProgrammerUi()
    {
        int @base = _vm.Settings.ProgrammerBase;
        var accent = (Brush)FindResource("AccentLight");
        foreach (var (b, (row, bar, label)) in _baseRows)
        {
            bool on = b == @base;
            bar.Background = on ? accent : Brushes.Transparent;
            label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            label.Foreground = on ? accent : (Brush)FindResource("TextPrimary");
        }
        foreach (var (tag, button) in _progButtons)
        {
            int digit = tag.Length == 1 && char.IsDigit(tag[0]) ? tag[0] - '0'
                      : tag.Length == 2 && tag[0] == 'x' ? tag[1] - 'A' + 10
                      : -1;
            if (digit >= 0) button.IsEnabled = digit < @base;
            if (tag == ".") button.IsEnabled = false;
        }
        if (_wordButton != null) _wordButton.Content = _vm.WordSizeText;
    }

    private void ProgKey_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string tag } b) return;
        EndRenameIfAny();
        CancelKeyMove();
        switch (tag)
        {
            case "base16": _vm.SetProgrammerBase(16); UpdateProgrammerUi(); break;
            case "base10": _vm.SetProgrammerBase(10); UpdateProgrammerUi(); break;
            case "base8": _vm.SetProgrammerBase(8); UpdateProgrammerUi(); break;
            case "base2": _vm.SetProgrammerBase(2); UpdateProgrammerUi(); break;
            case "word":
                _vm.CycleWordSize();
                UpdateProgrammerUi();
                ShowToast($"Word size: {_vm.WordSizeText} ({_vm.Settings.WordBits}-bit)");
                break;
            case "bitwise": OpenBitwisePopup(); break;
            case "shift": OpenShiftPopup(); break;
            default:
                GlowKey(b);
                GrowKey(b);
                _vm.Press(tag);
                break;
        }
        FocusRoot();
    }

    private void OpenBitwisePopup()
    {
        _bitwisePopup ??= MakePopup(_bitwiseButton!);
        var grid = new UniformGrid { Columns = 3 };
        foreach (var (label, key, tip) in new[]
                 {
                     ("AND", "and", "Bits set in both (&)"), ("OR", "or", "Bits set in either (|)"), ("NOT", "not", "Flip every bit (~)"),
                     ("NAND", "nand", "NOT of AND"), ("NOR", "nor", "NOT of OR"), ("XOR", "xor", "Bits set in exactly one (^)"),
                 })
        {
            string k = key;
            grid.Children.Add(PopupKey(Text(label, 14), tip, () => PressFromPopup(_bitwisePopup, k)));
        }
        _bitwisePopup.Child = PopupFrame(grid, 250);
        _bitwisePopup.IsOpen = true;
    }

    private void OpenShiftPopup()
    {
        _shiftPopup ??= MakePopup(_shiftButton!);
        var current = CalcEngine.Shift;
        var list = new StackPanel();
        foreach (var (kind, label, tip) in new[]
                 {
                     (ShiftKind.Arithmetic, "Arithmetic shift", "» keeps the sign"),
                     (ShiftKind.Logical, "Logical shift", "» fills with zeros"),
                     (ShiftKind.Rotate, "Rotate circular shift", "Bits shifted out come back in on the other side"),
                 })
        {
            var k = kind;
            var b = PopupKey(Text(label, 13.5), tip, () =>
            {
                _vm.SetShiftKind(k);
                _shiftPopup!.IsOpen = false;
                ShowToast(label);
                FocusRoot();
            }, k == current);
            b.Height = 36;
            list.Children.Add(b);
        }
        _shiftPopup.Child = PopupFrame(list, 210);
        _shiftPopup.IsOpen = true;
    }
}
