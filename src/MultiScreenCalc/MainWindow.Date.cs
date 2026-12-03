using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiScreenCalc.Core;

namespace MultiScreenCalc;

/// <summary>Date calculation (modelled on the Windows 11 Calculator): difference between dates, or add/subtract.</summary>
public partial class MainWindow
{
    private bool _dateAddMode;
    private Button? _dateDiffTab, _dateAddTab, _useDaysButton;
    private StackPanel? _diffPanel, _addPanel;
    private DatePicker? _diffFrom, _diffTo, _addFrom;
    private TextBlock? _diffText, _diffDays, _addResult;
    private RadioButton? _addRadio;
    private TextBox? _addYears, _addMonths, _addDays;
    private int _diffTotalDays;

    private void BuildDatePanel()
    {
        var root = new DockPanel { Margin = new Thickness(4, 6, 4, 4), LastChildFill = true };

        // Mode tabs
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        _dateDiffTab = DateTab("Date difference", () => SetDateMode(false));
        _dateAddTab = DateTab("Add or subtract", () => SetDateMode(true));
        _dateDiffTab.ToolTip = "Difference between two dates";
        _dateAddTab.ToolTip = "Add or subtract years, months and days";
        _dateAddTab.Margin = new Thickness(6, 0, 0, 0);
        tabs.Children.Add(_dateDiffTab);
        tabs.Children.Add(_dateAddTab);
        DockPanel.SetDock(tabs, Dock.Top);
        root.Children.Add(tabs);

        var body = new Grid();
        root.Children.Add(body);

        // --- Difference between dates ---
        _diffPanel = new StackPanel();
        _diffPanel.Children.Add(Caption("From"));
        _diffFrom = MakeDatePicker(DateTime.Today);
        _diffPanel.Children.Add(_diffFrom);
        _diffPanel.Children.Add(Caption("To", 10));
        _diffTo = MakeDatePicker(DateTime.Today);
        _diffPanel.Children.Add(_diffTo);
        _diffPanel.Children.Add(Caption("Difference", 14));
        _diffText = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        _diffPanel.Children.Add(_diffText);
        _diffDays = new TextBlock { Foreground = (Brush)FindResource("TextSecondary"), Margin = new Thickness(0, 2, 0, 0) };
        _diffPanel.Children.Add(_diffDays);
        _useDaysButton = new Button
        {
            Style = (Style)FindResource("ChipButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0),
            ToolTip = "Insert the number of days into the active screen",
        };
        _useDaysButton.Click += (_, _) =>
        {
            _vm.InsertValue(_vm.Active, _diffTotalDays);
            ShowToast($"Inserted {_diffTotalDays:N0} days into “{_vm.Active.Name}”");
            FocusRoot();
        };
        _diffPanel.Children.Add(_useDaysButton);
        body.Children.Add(_diffPanel);

        // --- Add or subtract ---
        _addPanel = new StackPanel { Visibility = Visibility.Collapsed };
        _addPanel.Children.Add(Caption("From"));
        _addFrom = MakeDatePicker(DateTime.Today);
        _addPanel.Children.Add(_addFrom);
        var radios = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        _addRadio = new RadioButton { Content = "Add", IsChecked = true, GroupName = "dateOp", Margin = new Thickness(0, 0, 18, 0), Foreground = (Brush)FindResource("TextPrimary") };
        var subtract = new RadioButton { Content = "Subtract", GroupName = "dateOp", Foreground = (Brush)FindResource("TextPrimary") };
        _addRadio.Checked += (_, _) => UpdateDateResults();
        subtract.Checked += (_, _) => UpdateDateResults();
        radios.Children.Add(_addRadio);
        radios.Children.Add(subtract);
        _addPanel.Children.Add(radios);
        var amounts = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        for (int i = 0; i < 3; i++) amounts.ColumnDefinitions.Add(new ColumnDefinition());
        _addYears = AmountBox(amounts, 0, "Years");
        _addMonths = AmountBox(amounts, 1, "Months");
        _addDays = AmountBox(amounts, 2, "Days");
        _addPanel.Children.Add(amounts);
        _addPanel.Children.Add(Caption("Date", 14));
        _addResult = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        _addPanel.Children.Add(_addResult);
        body.Children.Add(_addPanel);

        DatePanel.Children.Clear();
        DatePanel.Children.Add(root);
        SetDateMode(false);
    }

    private Button DateTab(string text, Action onClick)
    {
        var b = new Button { Style = (Style)FindResource("ChipButton"), Content = text, Padding = new Thickness(10, 5, 10, 5) };
        b.Click += (_, _) => onClick();
        return b;
    }

    private TextBlock Caption(string text, double top = 0) => new()
    {
        Text = text,
        Foreground = (Brush)FindResource("TextSecondary"),
        FontSize = 12.5,
        Margin = new Thickness(0, top, 0, 4),
    };

    private DatePicker MakeDatePicker(DateTime date)
    {
        var dp = new DatePicker { SelectedDate = date, SelectedDateFormat = DatePickerFormat.Long, HorizontalAlignment = HorizontalAlignment.Stretch };
        dp.SelectedDateChanged += (_, _) => UpdateDateResults();
        return dp;
    }

    private TextBox AmountBox(Grid grid, int column, string label)
    {
        var panel = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 4, 0, column == 2 ? 0 : 4, 0) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("TextSecondary"), FontSize = 12.5, Margin = new Thickness(0, 0, 0, 4) });
        var box = new TextBox { Text = "0", MaxLength = 5, HorizontalContentAlignment = HorizontalAlignment.Right };
        box.TextChanged += (_, _) => UpdateDateResults();
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        // A click would otherwise drop the caret where the mouse is and undo the select-all above.
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (box.IsKeyboardFocusWithin) return;
            box.Focus();
            e.Handled = true;
        };
        panel.Children.Add(box);
        Grid.SetColumn(panel, column);
        grid.Children.Add(panel);
        return box;
    }

    private void SetDateMode(bool add)
    {
        _dateAddMode = add;
        if (_diffPanel != null) _diffPanel.Visibility = add ? Visibility.Collapsed : Visibility.Visible;
        if (_addPanel != null) _addPanel.Visibility = add ? Visibility.Visible : Visibility.Collapsed;
        var accent = new SolidColorBrush(Color.FromRgb(0x2A, 0x4B, 0xA5));
        if (_dateDiffTab != null)
        {
            if (add) _dateDiffTab.ClearValue(BackgroundProperty); else _dateDiffTab.Background = accent;
        }
        if (_dateAddTab != null)
        {
            if (add) _dateAddTab.Background = accent; else _dateAddTab.ClearValue(BackgroundProperty);
        }
        UpdateDateResults();
    }

    private static int ReadAmount(TextBox? box) =>
        int.TryParse(box?.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int n) ? Math.Clamp(n, 0, 99999) : 0;

    private void UpdateDateResults()
    {
        if (_diffText == null || _diffDays == null || _addResult == null || _useDaysButton == null) return;

        if (_diffFrom?.SelectedDate is DateTime from && _diffTo?.SelectedDate is DateTime to)
        {
            var d = DateCalc.Between(from, to);
            _diffTotalDays = d.TotalDays;
            _diffText.Text = DateCalc.Describe(d);
            _diffDays.Text = d.TotalDays == 0 ? "" : $"{d.TotalDays:N0} day{(d.TotalDays == 1 ? "" : "s")}";
            _useDaysButton.Content = $"Use {d.TotalDays:N0} day{(d.TotalDays == 1 ? "" : "s")} in the active screen";
            _useDaysButton.Visibility = d.TotalDays == 0 ? Visibility.Collapsed : Visibility.Visible;
            _useDaysButton.IsEnabled = true;
        }
        else
        {
            _diffText.Text = "Pick two dates";
            _diffDays.Text = "";
            _useDaysButton.IsEnabled = false;
        }

        if (_addFrom?.SelectedDate is DateTime start)
        {
            var result = DateCalc.Add(start, ReadAmount(_addYears), ReadAmount(_addMonths), ReadAmount(_addDays), _addRadio?.IsChecked != true);
            _addResult.Text = result is DateTime r ? r.ToString("D", CultureInfo.CurrentCulture) : "Date out of range";
        }
        else _addResult.Text = "Pick a date";
    }
}
