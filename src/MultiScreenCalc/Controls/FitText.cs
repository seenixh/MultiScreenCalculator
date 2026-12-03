using System;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace MultiScreenCalc.Controls;

public enum FitMode
{
    /// <summary>Lower the font size until the text fits the width.</summary>
    Shrink,
    /// <summary>Keep the font size and replace the start of the text with "…".</summary>
    TrimStart,
}

/// <summary>
/// A single right-aligned line of text drawn at a real font size (never bitmap-scaled), so it stays sharp.
/// </summary>
public sealed class FitText : FrameworkElement
{
    private const FrameworkPropertyMetadataOptions Layout =
        FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(FitText), new FrameworkPropertyMetadata("", Layout));

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(FitMode), typeof(FitText), new FrameworkPropertyMetadata(FitMode.Shrink, Layout));

    public static readonly DependencyProperty MinFontSizeProperty = DependencyProperty.Register(
        nameof(MinFontSize), typeof(double), typeof(FitText), new FrameworkPropertyMetadata(9.0, Layout));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
        typeof(FitText), new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.Inherits | Layout));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
        typeof(FitText), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.Inherits | Layout));

    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(
        typeof(FitText), new FrameworkPropertyMetadata(FontWeights.Normal, FrameworkPropertyMetadataOptions.Inherits | Layout));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(FitText), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | Layout));

    private FormattedText? _text;
    private double _lineHeight;

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public FitMode Mode { get => (FitMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public double MinFontSize { get => (double)GetValue(MinFontSizeProperty); set => SetValue(MinFontSizeProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    private FormattedText Make(string text, double size)
    {
        var typeface = new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // Display mode is crisper for small text; Ideal looks better for large numbers.
        var mode = size >= 20 ? TextFormattingMode.Ideal : TextFormattingMode.Display;
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size,
                                 Foreground, null, mode, pixelsPerDip);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        string text = Text ?? "";
        double max = availableSize.Width;
        double size = Math.Max(1, FontSize);
        FormattedText ft = Make(text, size);
        _lineHeight = Math.Ceiling(size * FontFamily.LineSpacing);

        if (!double.IsInfinity(max) && text.Length > 0 && ft.WidthIncludingTrailingWhitespace > max)
        {
            if (Mode == FitMode.Shrink)
            {
                double s = Math.Max(MinFontSize, size * max / ft.WidthIncludingTrailingWhitespace);
                ft = Make(text, s);
                for (int i = 0; i < 12 && ft.WidthIncludingTrailingWhitespace > max && s > MinFontSize; i++)
                {
                    s = Math.Max(MinFontSize, s - 0.5);
                    ft = Make(text, s);
                }
            }
            else
            {
                // Binary search for the fewest leading characters to drop.
                int lo = 1, hi = text.Length;
                FormattedText? best = null;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    var candidate = Make("…" + text[mid..], size);
                    if (candidate.WidthIncludingTrailingWhitespace <= max)
                    {
                        best = candidate;
                        hi = mid - 1;
                    }
                    else lo = mid + 1;
                }
                ft = best ?? Make("…", size);
            }
        }

        _text = ft;
        double width = ft.WidthIncludingTrailingWhitespace;
        if (!double.IsInfinity(max)) width = Math.Min(width, max);
        return new Size(Math.Ceiling(width), Math.Max(_lineHeight, Math.Ceiling(ft.Height)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_text == null) return;
        double x = RenderSize.Width - _text.WidthIncludingTrailingWhitespace;
        double y = RenderSize.Height - _text.Height;
        dc.DrawText(_text, new Point(Math.Max(0, x), Math.Max(0, y)));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
    }
}
