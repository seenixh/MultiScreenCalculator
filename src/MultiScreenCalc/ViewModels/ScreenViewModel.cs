using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;

namespace MultiScreenCalc.ViewModels;

/// <summary>One calculator screen: its own expression, result, name, color and history.</summary>
public sealed class ScreenViewModel : ObservableObject
{
    private static readonly Color DefaultActive = Color.FromRgb(0x2A, 0x4B, 0xA5);
    private static readonly Color DefaultInactive = Color.FromRgb(0x3E, 0x3E, 0x44);
    private static readonly Color WindowBg = Color.FromRgb(0x20, 0x20, 0x20);

    private readonly MainViewModel _owner;
    private string _name = "Screen";
    private string? _colorHex;
    private string? _digitsColor;
    private string? _nameColor;
    private bool _includeInTotal = true;
    private bool _isActive;
    private bool _isEditingName;

    public ScreenViewModel(MainViewModel owner)
    {
        _owner = owner;
        History.CollectionChanged += (_, _) => _owner.OnScreenChanged(this);
        UpdateBrushes();
        Recalc();
    }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    /// <summary>Custom background color (#RRGGBB) or null for the default blue/grey look.</summary>
    public string? ColorHex
    {
        get => _colorHex;
        set { if (Set(ref _colorHex, value)) UpdateBrushes(); }
    }

    /// <summary>Custom color for the result and calculation digits, or null for automatic.</summary>
    public string? DigitsColor
    {
        get => _digitsColor;
        set { if (Set(ref _digitsColor, value)) UpdateBrushes(); }
    }

    /// <summary>Custom color for the screen's name, or null for automatic.</summary>
    public string? NameColor
    {
        get => _nameColor;
        set { if (Set(ref _nameColor, value)) UpdateBrushes(); }
    }

    public bool HasCustomColors => _colorHex != null || _digitsColor != null || _nameColor != null;

    public bool IncludeInTotal
    {
        get => _includeInTotal;
        set { if (Set(ref _includeInTotal, value)) OnPropertyChanged(nameof(ExcludedFromTotal)); }
    }

    public bool ExcludedFromTotal => !_includeInTotal;

    public bool IsActive
    {
        get => _isActive;
        set { if (Set(ref _isActive, value)) UpdateBrushes(); }
    }

    public bool IsEditingName
    {
        get => _isEditingName;
        set => Set(ref _isEditingName, value);
    }

    public ObservableCollection<HistoryItem> History { get; } = new();

    public string Expression { get; private set; } = "";
    public bool JustEvaluated { get; private set; }

    public string ExpressionText { get; private set; } = "";
    public string ResultText { get; private set; } = "0";
    public bool HasError { get; private set; }
    /// <summary>The exact result, or null if there is an error or the result is too large (see <see cref="WideValue"/>).</summary>
    public decimal? Value { get; private set; } = 0m;
    /// <summary>Floating-point result for answers too large for exact decimal (e.g. 30!), otherwise null.</summary>
    public double? WideValue { get; private set; }
    /// <summary>The value is a time in seconds (time calculations).</summary>
    public bool IsDuration { get; private set; }
    /// <summary>The screen holds a function of x to graph rather than a calculation.</summary>
    public bool IsFunction { get; private set; }
    /// <summary>Line color on the graph (function screens only).</summary>
    public Color? GraphColor { get; private set; }
    public Brush? GraphBrush { get; private set; }
    /// <summary>Shows a stripe in the graph color (function screens in Graphing mode).</summary>
    public bool ShowGraphStripe { get; private set; }

    internal void SetGraphColor(Color? color, bool showStripe)
    {
        if (GraphColor == color && ShowGraphStripe == showStripe) return;
        GraphColor = color;
        GraphBrush = color is Color c ? ColorUtil.Brush(c) : null;
        ShowGraphStripe = showStripe && color != null;
        OnPropertyChanged(nameof(GraphColor));
        OnPropertyChanged(nameof(GraphBrush));
        OnPropertyChanged(nameof(ShowGraphStripe));
    }

    public Brush BackgroundBrush { get; private set; } = Brushes.Gray;
    public Brush BorderBrush { get; private set; } = Brushes.Transparent;
    public Brush ForegroundBrush { get; private set; } = Brushes.White;
    public Brush SecondaryBrush { get; private set; } = Brushes.LightGray;
    public Brush DigitsBrush { get; private set; } = Brushes.White;
    public Brush ExpressionBrush { get; private set; } = Brushes.LightGray;
    public Brush NameBrush { get; private set; } = Brushes.LightGray;

    public void SetExpression(string expression, bool justEvaluated)
    {
        Expression = expression;
        JustEvaluated = justEvaluated;
        OnPropertyChanged(nameof(Expression));
        OnPropertyChanged(nameof(JustEvaluated));
        Recalc();
    }

    public void Recalc()
    {
        string prepared = CalcEngine.PrepareForEval(Expression);
        WideValue = null;
        IsDuration = false;
        IsFunction = CalcEngine.IsFunction(Expression);
        if (IsFunction)
        {
            // y = f(x): shown as the function itself; it's drawn on the graph rather than calculated.
            Value = null;
            string? problem = CalcEngine.CheckFunction(prepared, _owner.GraphAngle);
            HasError = problem != null;
            ResultText = _owner.FormatExpr(Expression);
            ExpressionText = problem ?? "y =";
        }
        else
        {
            var r = CalcEngine.Evaluate(prepared);
            if (!r.Ok)
            {
                Value = null;
                HasError = true;
                ResultText = r.Error ?? "Error";
            }
            else if (r.Exact is decimal v)
            {
                Value = v;
                HasError = false;
                IsDuration = r.Duration;
                // In Time mode a time divided by a time is a plain number (1:30 ÷ 0:15 = 6).
                ResultText = _owner.IsTime && !r.Duration ? _owner.FormatNumber(v) : _owner.Format(v);
            }
            else
            {
                Value = null;
                WideValue = r.Approx;
                HasError = false;
                ResultText = _owner.FormatWide(r.Approx);
            }
            ExpressionText = Expression.Length == 0 ? "" : _owner.FormatExpr(Expression) + (JustEvaluated ? " =" : "");
        }
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(WideValue));
        OnPropertyChanged(nameof(IsDuration));
        OnPropertyChanged(nameof(IsFunction));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(ExpressionText));
        _owner.RecalcTotal();
        _owner.OnScreenChanged(this);
    }

    /// <summary>Re-applies colors after the highlight settings change.</summary>
    public void RefreshBrushes() => UpdateBrushes();

    private void UpdateBrushes()
    {
        // Highlight settings (shared by all screens): fill color or none, border color or none.
        string? fillSetting = _owner.Settings.HighlightFill;
        string? borderSetting = _owner.Settings.HighlightBorder;
        bool noFill = fillSetting == "None";
        Color activeFill = ColorUtil.TryParse(fillSetting, out Color f) ? f : DefaultActive;

        bool custom = ColorUtil.TryParse(_colorHex, out Color c);
        Color bg = custom
            ? (IsActive || noFill ? c : ColorUtil.Mix(c, WindowBg, 0.45))
            : (IsActive && !noFill ? activeFill : DefaultInactive);
        bool light = ColorUtil.IsLight(bg);
        Color fg = light ? Color.FromRgb(0x12, 0x12, 0x16) : Colors.White;
        Color fg2 = light ? Color.FromArgb(0xC8, 0x12, 0x12, 0x16) : Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF);
        Color border = !IsActive || borderSetting == "None"
            ? Colors.Transparent
            : ColorUtil.TryParse(borderSetting, out Color b)
                ? b
                : custom || noFill || fillSetting != null
                    ? (light ? Color.FromArgb(0xE0, 0x10, 0x10, 0x14) : Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF))
                    : Color.FromRgb(0x9C, 0xB8, 0xFF);

        BackgroundBrush = ColorUtil.Brush(bg);
        BorderBrush = ColorUtil.Brush(border);
        ForegroundBrush = ColorUtil.Brush(fg);
        SecondaryBrush = ColorUtil.Brush(fg2);

        // Optional custom text colors; inactive screens dim them a little, like the defaults.
        bool customDigits = ColorUtil.TryParse(_digitsColor, out Color digits);
        DigitsBrush = customDigits ? ColorUtil.Brush(digits) : ForegroundBrush;
        ExpressionBrush = customDigits ? ColorUtil.Brush(ColorUtil.WithAlpha(digits, 0xCC)) : SecondaryBrush;
        NameBrush = ColorUtil.TryParse(_nameColor, out Color name)
            ? ColorUtil.Brush(IsActive ? name : ColorUtil.WithAlpha(name, 0xD8))
            : (IsActive ? ForegroundBrush : SecondaryBrush);

        OnPropertyChanged(nameof(BackgroundBrush));
        OnPropertyChanged(nameof(BorderBrush));
        OnPropertyChanged(nameof(ForegroundBrush));
        OnPropertyChanged(nameof(SecondaryBrush));
        OnPropertyChanged(nameof(DigitsBrush));
        OnPropertyChanged(nameof(ExpressionBrush));
        OnPropertyChanged(nameof(NameBrush));
        OnPropertyChanged(nameof(HasCustomColors));
    }

    public ScreenState ToState() => new()
    {
        Id = Id,
        Name = Name,
        Color = ColorHex,
        DigitsColor = DigitsColor,
        NameColor = NameColor,
        Expression = Expression,
        JustEvaluated = JustEvaluated,
        IncludeInTotal = IncludeInTotal,
        History = History.ToList(),
    };

    /// <summary>Loads saved state without recalculating; the owner calls <see cref="Recalc"/> afterwards.</summary>
    public void Load(ScreenState st)
    {
        Id = string.IsNullOrWhiteSpace(st.Id) ? Guid.NewGuid().ToString("N") : st.Id!;
        Name = string.IsNullOrWhiteSpace(st.Name) ? "Screen" : st.Name!.Trim();
        ColorHex = ColorUtil.Normalize(st.Color);
        DigitsColor = ColorUtil.Normalize(st.DigitsColor);
        NameColor = ColorUtil.Normalize(st.NameColor);
        Expression = ExpressionEditor.Clean(st.Expression, MainViewModel.MaxExpressionLength);
        JustEvaluated = st.JustEvaluated && Expression.Length > 0;
        IncludeInTotal = st.IncludeInTotal;
        History.Clear();
        if (st.History != null)
        {
            foreach (var h in st.History.TakeLast(MainViewModel.MaxHistory))
            {
                if (h == null) continue;
                History.Add(new HistoryItem
                {
                    Expression = ExpressionEditor.Clean(h.Expression, MainViewModel.MaxExpressionLength),
                    Result = h.Result,
                    Approx = h.Approx,
                    Time = h.Time,
                });
            }
        }
    }
}
