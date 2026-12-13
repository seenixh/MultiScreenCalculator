using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using MultiScreenCalc.Models;

namespace MultiScreenCalc;

public sealed class InverseBoolToVisConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → fully opaque, false → dimmed (used for MC/MR when memory is empty).</summary>
public sealed class BoolToOpacityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? 1.0 : 0.35;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal static class WindowTheming
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmCaptionColor = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>Dark title bar that blends into the window background (Windows 10 2004+ / Windows 11).</summary>
    public static void UseDarkTitleBar(Window w, uint captionRgb = 0x202020)
    {
        w.SourceInitialized += (_, _) =>
        {
            try
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                int on = 1;
                DwmSetWindowAttribute(h, DwmUseImmersiveDarkMode, ref on, sizeof(int));
                // COLORREF is 0x00BBGGRR
                int colorRef = (int)(((captionRgb & 0xFF) << 16) | (captionRgb & 0xFF00) | ((captionRgb >> 16) & 0xFF));
                DwmSetWindowAttribute(h, DwmCaptionColor, ref colorRef, sizeof(int));
            }
            catch
            {
                // Older Windows: keep the default title bar.
            }
        };
    }
}

/// <summary>Lets a WPF window own a Windows Forms dialog.</summary>
internal sealed class Win32Owner : System.Windows.Forms.IWin32Window
{
    public Win32Owner(Window w) { Handle = new WindowInteropHelper(w).Handle; }
    public IntPtr Handle { get; }
}

public sealed class StartupOptions
{
    public string? OpenFile { get; private set; }
    public bool Demo { get; private set; }
    public bool NoSave { get; private set; }
    public string? ScreenshotPath { get; private set; }
    public string? Keys { get; private set; }
    public string? Tape { get; private set; }
    public string? Mode { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    /// <summary>Started again by an update (--updated); --silent: after one that went in by itself, so it doesn't take the focus.</summary>
    public bool Updated { get; private set; }
    public bool Silent { get; private set; }
    /// <summary>Start minimized (an automatic update keeps a minimized window minimized).</summary>
    public bool Minimized { get; private set; }

    /// <summary>A normal start (not a demo, a screenshot or a copy that doesn't save): one that checks for updates.</summary>
    public bool Regular => !NoSave && ScreenshotPath == null;

    public static StartupOptions Parse(string[] args)
    {
        var o = new StartupOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a.ToLowerInvariant())
            {
                case "--demo": o.Demo = true; o.NoSave = true; break;
                case "--no-save": o.NoSave = true; break;
                case "--screenshot": o.ScreenshotPath = Next(); o.NoSave = true; break;
                case "--keys": o.Keys = Next(); break;
                case "--tape": o.Tape = Next(); break;
                case "--mode": o.Mode = Next(); break;
                case "--updated": o.Updated = true; break;
                case "--silent": o.Silent = true; break;
                case "--minimized": o.Minimized = true; break;
                case "--size":
                    string[] parts = (Next() ?? "").Split('x', 'X');
                    if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h))
                    {
                        o.Width = w;
                        o.Height = h;
                    }
                    break;
                default:
                    if (!a.StartsWith("--", StringComparison.Ordinal) && File.Exists(a)) o.OpenFile = a;
                    break;
            }
        }
        return o;
    }
}

internal static class DemoData
{
    public static SessionState Create() => new()
    {
        Name = "Weekend trip",
        ActiveIndex = 3,
        Screens = new List<ScreenState>
        {
            new()
            {
                Name = "Fuel", Color = "#1F8A4C", Expression = "48.2+52.75+39.9", JustEvaluated = true,
                History = { new HistoryItem { Expression = "48.2+52.75+39.9", Result = 140.85m, Time = DateTime.Now } },
            },
            new() { Name = "Hotel (split 3 ways)", Expression = "389×2÷3", JustEvaluated = true },
            new() { Name = "Groceries", Color = "#B7791F", Expression = "12.49+8.75+23.1+4.99" },
            new() { Name = "Dinner + tip", Color = "#7B3FB5", Expression = "86.4+18%" },
        },
    };
}
