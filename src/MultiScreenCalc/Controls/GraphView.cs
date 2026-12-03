using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MultiScreenCalc.Controls;

/// <summary>One function to draw: y = f(x).</summary>
public sealed record GraphSeries(Func<double, double> F, Color Color, string Label, bool Highlight);

/// <summary>
/// Draws functions on a grid with labelled axes. Drag to move around, use the mouse wheel to zoom (around the
/// pointer), double-click to reset. Hovering traces every function at the pointer's x.
/// </summary>
public sealed class GraphView : FrameworkElement
{
    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)));
    private static readonly Pen MinorPen = FrozenPen(Color.FromRgb(0x24, 0x24, 0x24), 1);
    private static readonly Pen MajorPen = FrozenPen(Color.FromRgb(0x33, 0x33, 0x33), 1);
    private static readonly Pen AxisPen = FrozenPen(Color.FromRgb(0x8C, 0x8C, 0x8C), 1);
    private static readonly Pen TracePen = FrozenPen(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF), 1, dashed: true);
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)));
    private static readonly Brush LegendBg = Frozen(new SolidColorBrush(Color.FromArgb(0xD8, 0x22, 0x22, 0x22)));
    private static readonly Typeface Face = new("Segoe UI");

    private const double DefaultScale = 22; // pixels per unit: about −10…10 across the default panel

    private IReadOnlyList<GraphSeries> _series = Array.Empty<GraphSeries>();
    private double _cx, _cy, _scale = DefaultScale;
    private Point? _hover;
    private Point _dragStart;
    private (double X, double Y) _dragOrigin;
    private bool _dragging;

    public GraphView()
    {
        ClipToBounds = true;
        Focusable = false;
        Cursor = Cursors.Cross;
    }

    /// <summary>Text shown when there is nothing to draw.</summary>
    public string EmptyText { get; set; } = "";

    public IReadOnlyList<GraphSeries> Series
    {
        get => _series;
        set
        {
            _series = value ?? Array.Empty<GraphSeries>();
            InvalidateVisual();
        }
    }

    /// <summary>The visible range (for tests and the screenshot tool).</summary>
    public (double XMin, double XMax, double YMin, double YMax) Range
    {
        get
        {
            double w = Math.Max(1, ActualWidth), h = Math.Max(1, ActualHeight);
            return (ToX(0, w), ToX(w, w), ToY(h, h), ToY(0, h));
        }
    }

    public void ResetView()
    {
        _cx = _cy = 0;
        _scale = DefaultScale;
        InvalidateVisual();
    }

    /// <summary>Zooms in (factor &gt; 1) or out around the middle of the graph.</summary>
    public void Zoom(double factor) => ZoomAt(new Point(ActualWidth / 2, ActualHeight / 2), factor);

    private void ZoomAt(Point p, double factor)
    {
        double w = ActualWidth, h = ActualHeight;
        double wx = ToX(p.X, w), wy = ToY(p.Y, h);
        _scale = Math.Clamp(_scale * factor, 1e-6, 1e9);
        _cx = wx - (p.X - w / 2) / _scale;
        _cy = wy + (p.Y - h / 2) / _scale;
        InvalidateVisual();
    }

    // ----- coordinates -----

    private double ToX(double sx, double w) => _cx + (sx - w / 2) / _scale;
    private double ToY(double sy, double h) => _cy - (sy - h / 2) / _scale;
    private double ScreenX(double x, double w) => w / 2 + (x - _cx) * _scale;
    private double ScreenY(double y, double h) => h / 2 - (y - _cy) * _scale;

    // ----- mouse -----

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            ResetView();
            e.Handled = true;
            return;
        }
        _dragging = true;
        _dragStart = e.GetPosition(this);
        _dragOrigin = (_cx, _cy);
        CaptureMouse();
        Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (_dragging)
        {
            _cx = _dragOrigin.X - (p.X - _dragStart.X) / _scale;
            _cy = _dragOrigin.Y + (p.Y - _dragStart.Y) / _scale;
            _hover = null;
        }
        else _hover = p;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        EndDrag();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        Cursor = Cursors.Cross;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.GetPosition(this), Math.Pow(1.2, e.Delta / 120.0));
        e.Handled = true;
    }

    // ----- drawing -----

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));

        double xMin = ToX(0, w), xMax = ToX(w, w), yMin = ToY(h, h), yMax = ToY(0, h);
        double step = NiceStep(80 / _scale);
        double minor = step / 5;

        // Grid
        if (minor * _scale >= 7)
        {
            DrawVerticals(dc, minor, xMin, xMax, w, h, MinorPen, step);
            DrawHorizontals(dc, minor, yMin, yMax, w, h, MinorPen, step);
        }
        DrawVerticals(dc, step, xMin, xMax, w, h, MajorPen, 0);
        DrawHorizontals(dc, step, yMin, yMax, w, h, MajorPen, 0);

        // Axes (or the nearest edge when the axis is off screen, for the labels)
        double ax = Snap(ScreenX(0, w)), ay = Snap(ScreenY(0, h));
        if (ax >= 0 && ax <= w) dc.DrawLine(AxisPen, new Point(ax, 0), new Point(ax, h));
        if (ay >= 0 && ay <= h) dc.DrawLine(AxisPen, new Point(0, ay), new Point(w, ay));
        DrawLabels(dc, step, xMin, xMax, yMin, yMax, w, h, ax, ay, dpi);

        // Functions
        foreach (var s in _series) DrawFunction(dc, s, w, h, xMin);

        if (_series.Count == 0 && EmptyText.Length > 0)
        {
            var ft = Text(EmptyText, 13, LabelBrush, dpi);
            ft.MaxTextWidth = Math.Max(40, w - 60);
            ft.TextAlignment = TextAlignment.Center;
            dc.DrawRectangle(LegendBg, null, new Rect(20, h / 2 - ft.Height / 2 - 12, w - 40, ft.Height + 24));
            dc.DrawText(ft, new Point(30, h / 2 - ft.Height / 2));
        }

        DrawTraceAndLegend(dc, w, h, dpi);
    }

    private static double Snap(double v) => Math.Round(v) + 0.5;

    private void DrawVerticals(DrawingContext dc, double step, double min, double max, double w, double h, Pen pen, double skipMultiple)
    {
        for (double k = Math.Ceiling(min / step); k * step <= max; k++)
        {
            double x = k * step;
            if (skipMultiple > 0 && Math.Abs(x / skipMultiple - Math.Round(x / skipMultiple)) < 1e-9) continue;
            double sx = Snap(ScreenX(x, w));
            dc.DrawLine(pen, new Point(sx, 0), new Point(sx, h));
        }
    }

    private void DrawHorizontals(DrawingContext dc, double step, double min, double max, double w, double h, Pen pen, double skipMultiple)
    {
        for (double k = Math.Ceiling(min / step); k * step <= max; k++)
        {
            double y = k * step;
            if (skipMultiple > 0 && Math.Abs(y / skipMultiple - Math.Round(y / skipMultiple)) < 1e-9) continue;
            double sy = Snap(ScreenY(y, h));
            dc.DrawLine(pen, new Point(0, sy), new Point(w, sy));
        }
    }

    private void DrawLabels(DrawingContext dc, double step, double xMin, double xMax, double yMin, double yMax,
                            double w, double h, double ax, double ay, double dpi)
    {
        // Along the x-axis (kept inside the graph when the axis is off screen)
        double labelY = Math.Clamp(ay + 3, 2, h - 17);
        for (double k = Math.Ceiling(xMin / step); k * step <= xMax; k++)
        {
            if (k == 0) continue;
            var ft = Text(Tick(k * step, step), 11, LabelBrush, dpi);
            double sx = ScreenX(k * step, w) - ft.Width / 2;
            if (sx < 2 || sx + ft.Width > w - 2) continue;
            dc.DrawText(ft, new Point(sx, labelY));
        }
        // Along the y-axis
        for (double k = Math.Ceiling(yMin / step); k * step <= yMax; k++)
        {
            if (k == 0) continue;
            var ft = Text(Tick(k * step, step), 11, LabelBrush, dpi);
            double sy = ScreenY(k * step, h) - ft.Height / 2;
            if (sy < 2 || sy + ft.Height > h - 2) continue;
            double sx = Math.Clamp(ax - ft.Width - 4, 2, w - ft.Width - 2);
            dc.DrawText(ft, new Point(sx, sy));
        }
        if (ax >= 0 && ax <= w && ay >= 0 && ay <= h)
            dc.DrawText(Text("0", 11, LabelBrush, dpi), new Point(ax - 10, ay + 3));
    }

    private void DrawFunction(DrawingContext dc, GraphSeries s, double w, double h, double xMin)
    {
        var geo = new StreamGeometry();
        double limit = h * 10;
        using (var ctx = geo.Open())
        {
            bool open = false;
            double prevX = 0, prevY = double.NaN, prevSy = 0;
            int samples = (int)Math.Ceiling(w) + 1;
            for (int i = 0; i <= samples; i++)
            {
                double x = xMin + i / _scale;
                double y = s.F(x);
                if (!double.IsFinite(y))
                {
                    open = false;
                    prevY = double.NaN;
                    continue;
                }
                double sy = Math.Clamp(ScreenY(y, h), -limit, limit);
                if (open && Math.Abs(sy - prevSy) > h)
                {
                    // A big jump: a vertical asymptote (tan x at 90°) breaks the line; a steep curve doesn't.
                    double mid = s.F((x + prevX) / 2);
                    if (!double.IsFinite(mid) || mid < Math.Min(y, prevY) || mid > Math.Max(y, prevY)) open = false;
                }
                var pt = new Point(i, sy);
                if (!open)
                {
                    ctx.BeginFigure(pt, false, false);
                    open = true;
                }
                else ctx.LineTo(pt, true, true);
                prevX = x;
                prevY = y;
                prevSy = sy;
            }
        }
        geo.Freeze();
        var pen = new Pen(new SolidColorBrush(s.Color), s.Highlight ? 3 : 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    /// <summary>Top-left box: each function in its color; while hovering, x and each function's value there.</summary>
    private void DrawTraceAndLegend(DrawingContext dc, double w, double h, double dpi)
    {
        if (_series.Count == 0) return;
        double hx = 0;
        bool tracing = _hover.HasValue && !_dragging;
        if (tracing)
        {
            double sx = Snap(_hover!.Value.X);
            hx = ToX(_hover.Value.X, w);
            dc.DrawLine(TracePen, new Point(sx, 0), new Point(sx, h));
        }

        var lines = new List<(FormattedText Text, Color? Swatch)>();
        if (tracing) lines.Add((Text("x = " + Value(hx), 12.5, TextBrush, dpi), null));
        foreach (var s in _series)
        {
            string label = s.Label;
            if (tracing)
            {
                double y = s.F(hx);
                label += "  =  " + (double.IsFinite(y) ? Value(y) : "undefined");
                if (double.IsFinite(y))
                {
                    var c = new Point(Snap(_hover!.Value.X) - 0.5, ScreenY(y, h));
                    if (c.Y >= -6 && c.Y <= h + 6)
                    {
                        dc.DrawEllipse(new SolidColorBrush(s.Color), new Pen(Background, 2), c, 4.5, 4.5);
                    }
                }
            }
            var ft = Text(label, 12.5, TextBrush, dpi);
            ft.MaxTextWidth = Math.Max(40, w - 52);
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
            lines.Add((ft, s.Color));
        }

        double boxW = 0, boxH = 8;
        foreach (var (t, sw) in lines)
        {
            boxW = Math.Max(boxW, t.Width + (sw != null ? 22 : 0));
            boxH += t.Height + 2;
        }
        var box = new Rect(8, 8, Math.Min(boxW + 16, w - 16), boxH);
        dc.DrawRoundedRectangle(LegendBg, null, box, 4, 4);
        double y0 = box.Top + 4;
        foreach (var (t, sw) in lines)
        {
            double x0 = box.Left + 8;
            if (sw is Color c)
            {
                var pen = new Pen(new SolidColorBrush(c), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, new Point(x0, y0 + t.Height / 2), new Point(x0 + 13, y0 + t.Height / 2));
                x0 += 22;
            }
            dc.DrawText(t, new Point(x0, y0));
            y0 += t.Height + 2;
        }
    }

    // ----- helpers -----

    /// <summary>A round grid step (1, 2 or 5 × 10ⁿ) at least <paramref name="raw"/>.</summary>
    internal static double NiceStep(double raw)
    {
        if (!(raw > 0) || !double.IsFinite(raw)) return 1;
        double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double m = raw / p;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p;
    }

    /// <summary>Axis label: as many decimals as the grid step needs.</summary>
    internal static string Tick(double v, double step)
    {
        if (Math.Abs(v) >= 1e6 || (Math.Abs(v) < 1e-4 && v != 0)) return v.ToString("0.##E+0", CultureInfo.CurrentCulture);
        int decimals = Math.Max(0, (int)-Math.Floor(Math.Log10(step) + 1e-9));
        return Math.Round(v, Math.Min(decimals, 10)).ToString("N" + decimals, CultureInfo.CurrentCulture);
    }

    /// <summary>Trace value: up to 6 significant digits.</summary>
    internal static string Value(double v)
    {
        if (v == 0) return "0";
        if (Math.Abs(v) >= 1e7 || Math.Abs(v) < 1e-4) return v.ToString("0.#####E+0", CultureInfo.CurrentCulture).Replace("-", "−");
        return v.ToString("G6", CultureInfo.CurrentCulture).Replace("-", "−");
    }

    private static FormattedText Text(string s, double size, Brush brush, double dpi) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush, dpi);

    private static Brush Frozen(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Color c, double thickness, bool dashed = false)
    {
        var p = new Pen(new SolidColorBrush(c), thickness);
        if (dashed) p.DashStyle = new DashStyle(new double[] { 3, 3 }, 0);
        p.Freeze();
        return p;
    }
}
