using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MultiScreenCalc.Views;

/// <summary>Keyboard shortcut reference.</summary>
public sealed class HelpWindow : Window
{
    private static readonly (string Section, (string Keys, string What)[] Rows)[] Sections =
    {
        ("Calculating", new[]
        {
            ("0–9   .", "Digits and decimal point"),
            ("+  −  *  /", "Add, subtract, multiply (also x), divide"),
            ("Enter  or  =", "Calculate. On the last screen this opens a new screen (can be turned off in the menu)"),
            ("Backspace", "Delete the last character"),
            ("Esc", "Clear the screen (C)"),
            ("Delete", "Clear the current entry (CE)"),
            ("(  )  %", "Parentheses and percent (50 + 10% = 55)"),
            ("@   Q   R   F9", "Square root, square, 1/x, change sign"),
        }),
        ("Screens", new[]
        {
            ("↑ / ↓   Tab", "Select the previous / next screen"),
            ("Ctrl+1 … 9", "Jump to screen 1–9"),
            ("Ctrl+N", "New screen"),
            ("Ctrl+D", "Duplicate screen"),
            ("Ctrl+Delete", "Delete screen (undo with Ctrl+Z)"),
            ("Ctrl+↑ / Ctrl+↓", "Move the screen up / down (or drag it)"),
            ("F2", "Rename (or double-click the name)"),
            ("Ctrl+B", "Background color"),
            ("Ctrl+T", "Show / hide the tape for the active screen (side: ☰ → Tape)"),
            ("Ctrl+Click", "Use that screen's result in the active screen"),
            ("Right-click", "All options for a screen, including background, digit and name colors"),
        }),
        ("Customizing", new[]
        {
            ("Right-click a key", "Change its background or text color, make keys light up or grow when pressed, move it (click the key to swap with), or reset the layout"),
            ("☰ → Screen highlight", "Change or turn off the active screen's fill color, and change or remove its border"),
            ("Right-click the tape", "Change the tape's text color and size, or move it to the other side"),
            ("Drag the tape's edge", "Drag the window edge on the tape's side to resize only the tape"),
        }),
        ("Modes", new[]
        {
            ("Alt+1 … Alt+6", "Standard, Scientific, Programmer, Date calculation, Time calculation, Graphing (also at the top of the ☰ menu)"),
        }),
        ("Scientific mode", new[]
        {
            ("^   !", "Power, factorial"),
            ("S  O  T", "sin, cos, tan (scientific keypad)"),
            ("L  N  P  |", "log, ln, π, absolute value (scientific keypad)"),
            ("2nd", "Switches keys to x³, ∛x, ʸ√x, 2ˣ, logᵧx, eˣ"),
            ("DEG / F-E", "Angle unit (degrees, radians, gradians) / results in e-notation"),
        }),
        ("Programmer mode", new[]
        {
            ("HEX DEC OCT BIN", "Shows the active screen in every base. Click one to type in that base"),
            ("A … F", "Hex digits (when HEX is selected)"),
            ("&   |   ^   ~", "AND, OR, XOR, NOT (NAND and NOR are in the Bitwise menu)"),
            ("<   >", "Shift left / right. Bit shift picks arithmetic, logical or rotating shifts"),
            ("%", "Modulo (remainder)"),
            ("QWORD", "Click to cycle the word size: 64, 32, 16 or 8 bits"),
        }),
        ("Date calculation", new[]
        {
            ("Date difference", "Years, months, weeks and days between two dates, plus the total number of days"),
            ("Use N days", "Puts the number of days into the active screen to keep calculating with it"),
            ("Add or subtract", "Adds years, months and days to a date, or subtracts them"),
        }),
        ("Time calculation", new[]
        {
            (":", "Clock notation: 1:30 is 1 hour 30 minutes, 1:30:15.5 adds seconds and milliseconds"),
            ("H   M   S", "Hours, minutes, seconds after a number (1 h 30 min). The ms key adds milliseconds"),
            ("N", "Now: inserts the current time of day"),
            ("HRS MIN SEC MS", "The active screen's time in each unit. Click one to make plain numbers count in that unit"),
            ("1:30 × 2   1:30 ÷ 0:15", "Times can be multiplied and divided; a time divided by a time is a plain number"),
        }),
        ("Graphing", new[]
        {
            ("X", "Types the variable x. A screen with x is a function, drawn in its stripe color"),
            ("=", "Finishes the function and opens the next screen for another one"),
            ("Drag   Wheel", "Move the graph / zoom in and out at the pointer"),
            ("Double-click", "Reset the graph view"),
            ("Hover", "Trace: shows the value of every function at that x"),
            ("RAD", "Click to cycle the angle unit used by the graph"),
        }),
        ("Memory", new[]
        {
            ("Ctrl+M   Ctrl+R", "Store (MS) / recall (MR)"),
            ("Ctrl+P   Ctrl+Q", "Add to (M+) / subtract from (M−) memory"),
            ("Ctrl+L", "Clear memory (MC)"),
        }),
        ("Edit and sessions", new[]
        {
            ("Ctrl+Z   Ctrl+Y", "Undo / redo"),
            ("Ctrl+C", "Copy the result"),
            ("Ctrl+Shift+C", "Copy all screens as text"),
            ("Ctrl+V", "Paste a number or calculation"),
            ("Ctrl+S", "Save session"),
            ("Ctrl+Shift+S", "Save session as…"),
            ("Ctrl+O", "Manage saved sessions"),
            ("Ctrl+Shift+T", "Always on top"),
            ("F1", "This help"),
        }),
    };

    private HelpWindow()
    {
        Title = "Keyboard shortcuts";
        Width = 520;
        Height = 640;
        MinWidth = 380;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("DialogBg");
        Foreground = (Brush)Application.Current.FindResource("TextPrimary");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        WindowTheming.UseDarkTitleBar(this);

        var accent = (Brush)Application.Current.FindResource("AccentLight");
        var secondary = (Brush)Application.Current.FindResource("TextSecondary");
        var grid = new Grid { Margin = new Thickness(20, 14, 20, 20) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int row = 0;
        foreach (var (section, rows) in Sections)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var header = new TextBlock { Text = section, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = accent, Margin = new Thickness(0, row == 0 ? 0 : 14, 0, 6) };
            Grid.SetRow(header, row);
            Grid.SetColumnSpan(header, 2);
            grid.Children.Add(header);
            row++;
            foreach (var (keys, what) in rows)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = new TextBlock { Text = keys, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 12, 3), TextWrapping = TextWrapping.Wrap };
                var w = new TextBlock { Text = what, Foreground = secondary, Margin = new Thickness(0, 3, 0, 3), TextWrapping = TextWrapping.Wrap };
                Grid.SetRow(k, row);
                Grid.SetRow(w, row);
                Grid.SetColumn(w, 1);
                grid.Children.Add(k);
                grid.Children.Add(w);
                row++;
            }
        }
        Content = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public static void ShowFor(Window owner) => new HelpWindow { Owner = owner }.ShowDialog();
}
