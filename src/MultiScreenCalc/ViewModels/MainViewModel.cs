using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;

namespace MultiScreenCalc.ViewModels;

/// <summary>How a key behaves right after "=" was pressed.</summary>
public enum EditMode
{
    /// <summary>Starts a new calculation (digits, decimal point, open parenthesis).</summary>
    New,
    /// <summary>Continues from the previous calculation as-is (+, −).</summary>
    Continue,
    /// <summary>Continues, treating the previous calculation as one operand (×, ÷, %, x², √, 1/x, ±).</summary>
    ContinueWrap,
}

public sealed class MainViewModel : ObservableObject
{
    public const int MaxScreens = 60;
    public const int MaxExpressionLength = 400;
    public const int MaxHistory = 200;
    private const int MaxUndo = 200;

    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private bool _loading;
    private ScreenViewModel? _active;
    private decimal _memory;
    private bool _hasMemory;
    private string? _sessionName;
    private bool _isDirty;
    private double _resultFontSize = 46;
    private double _expressionFontSize = 16;
    private bool _compactScreens;
    private bool _isDragging;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        CalcEngine.Angle = ParseAngle(settings.Mode == "Graphing" ? settings.GraphAngle : settings.AngleMode);
        CalcEngine.Programmer = settings.Mode == "Programmer";
        CalcEngine.Time = settings.Mode == "Time";
        if (settings.TimeUnit is not ("Hours" or "Minutes" or "Seconds" or "Milliseconds")) settings.TimeUnit = "Minutes";
        CalcEngine.TimeUnitSeconds = TimeEngine.UnitSeconds(settings.TimeUnit);
        CalcEngine.WordBits = settings.WordBits is 8 or 16 or 32 or 64 ? settings.WordBits : 64;
        CalcEngine.Shift = ParseShift(settings.ShiftKind);
        if (settings.ProgrammerBase is not (2 or 8 or 10 or 16)) settings.ProgrammerBase = 10;
        var first = CreateScreen(NextDefaultName());
        Screens.Add(first);
        SetActive(first);
        RecalcTotal();
    }

    /// <summary>Raised after any change that should be autosaved.</summary>
    public event Action? StateChanged;
    public event Action? SettingsChanged;
    public event Action? ActiveChanged;
    public event Action<string>? ToastRequested;
    /// <summary>Raised when the functions to graph (or their colors) may have changed.</summary>
    public event Action? GraphChanged;

    public ObservableCollection<ScreenViewModel> Screens { get; } = new();
    public AppSettings Settings { get; }
    public ScreenViewModel Active => _active!;

    // ---------- Display properties ----------

    public bool HasMemory
    {
        get => _hasMemory;
        private set => Set(ref _hasMemory, value);
    }

    public decimal Memory => _memory;
    public string MemoryText => Format(_memory);
    public decimal TotalValue { get; private set; }
    /// <summary>True when the total includes a result too large for exact decimal.</summary>
    public bool TotalIsWide { get; private set; }
    public string TotalText { get; private set; } = "0";
    public string TotalTooltip { get; private set; } = "";
    public string DecimalsText => Settings.DecimalPlaces < 0 ? "Auto" : Settings.DecimalPlaces == 0 ? "0" : "0." + new string('0', Settings.DecimalPlaces);

    public string? SessionName
    {
        get => _sessionName;
        set
        {
            string? v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (Set(ref _sessionName, v)) { OnPropertyChanged(nameof(SessionTitle)); OnPropertyChanged(nameof(SessionTooltip)); }
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set { if (Set(ref _isDirty, value)) { OnPropertyChanged(nameof(SessionTitle)); OnPropertyChanged(nameof(SessionTooltip)); } }
    }

    public string SessionTitle => SessionName == null ? "Untitled" : SessionName + (IsDirty ? "  •" : "");

    /// <summary>The full session name, shown when the title is cut off.</summary>
    public string SessionTooltip => SessionName == null
        ? "Untitled session — press Ctrl+S to name and save it"
        : SessionName + (IsDirty ? " (unsaved changes)" : "");

    public double ResultFontSize
    {
        get => _resultFontSize;
        private set => Set(ref _resultFontSize, value);
    }

    public double ExpressionFontSize
    {
        get => _expressionFontSize;
        private set => Set(ref _expressionFontSize, value);
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Small screens show the calculation on the name row to save height.</summary>
    public bool CompactScreens
    {
        get => _compactScreens;
        private set => Set(ref _compactScreens, value);
    }

    // ---------- Tape ----------

    public bool TapeVisible => Settings.TapeSide is "Left" or "Right";
    public IReadOnlyList<TapeLine> TapeLines { get; private set; } = Array.Empty<TapeLine>();
    public bool TapeIsEmpty => TapeLines.Count == 0;

    public void SetTapeSide(string side)
    {
        bool changed = Settings.TapeSide != side;
        Settings.TapeSide = side;
        if (side != "Off") Settings.LastTapeSide = side;
        OnPropertyChanged(nameof(TapeVisible));
        RefreshTape();
        if (changed) SettingsChanged?.Invoke();
    }

    /// <summary>True while a screen is being dragged (hides hover tools).</summary>
    public bool IsDragging
    {
        get => _isDragging;
        set => Set(ref _isDragging, value);
    }

    internal void OnScreenChanged(ScreenViewModel s)
    {
        if (_loading || s != _active) return;
        RefreshTape();
        RefreshProgrammerPanel();
        RefreshTimePanel();
    }

    /// <summary>The Dec chip: decimal places don't apply to Programmer mode or to times.</summary>
    public bool ShowDecimals => !IsProgrammer && !IsTime;

    // ---------- Time mode ----------

    public bool IsTime => Settings.Mode == "Time";
    /// <summary>"Hours", "Minutes", "Seconds" or "Milliseconds": the unit plain numbers are typed in.</summary>
    public string TimeUnit => Settings.TimeUnit;
    public string HoursText { get; private set; } = "0";
    public string MinutesText { get; private set; } = "0";
    public string SecondsText { get; private set; } = "0";
    public string MillisecondsText { get; private set; } = "0";

    /// <summary>Shows the active screen's time as a total number of hours, minutes, seconds and milliseconds.</summary>
    private void RefreshTimePanel()
    {
        if (_active == null || !IsTime) return;
        string F(decimal x) => NumberFormatter.FormatResult(Math.Round(x, 6, MidpointRounding.AwayFromZero), -1, Settings.UseGrouping);
        if (_active.Value is decimal v && _active.IsDuration)
        {
            try
            {
                HoursText = F(v / 3600m);
                MinutesText = F(v / 60m);
                SecondsText = F(v);
                MillisecondsText = F(v * 1000m);
            }
            catch (OverflowException) { HoursText = MinutesText = SecondsText = MillisecondsText = "—"; }
        }
        else HoursText = MinutesText = SecondsText = MillisecondsText = "—";
        OnPropertyChanged(nameof(HoursText));
        OnPropertyChanged(nameof(MinutesText));
        OnPropertyChanged(nameof(SecondsText));
        OnPropertyChanged(nameof(MillisecondsText));
    }

    /// <summary>Plain numbers in Time mode are in this unit; recalculates every screen.</summary>
    public void SetTimeUnit(string unit)
    {
        if (unit is not ("Hours" or "Minutes" or "Seconds" or "Milliseconds") || Settings.TimeUnit == unit) return;
        Settings.TimeUnit = unit;
        CalcEngine.TimeUnitSeconds = TimeEngine.UnitSeconds(unit);
        OnPropertyChanged(nameof(TimeUnit));
        RefreshAll();
    }

    // ---------- Graphing mode ----------

    public bool IsGraphing => Settings.Mode == "Graphing";
    public AngleMode GraphAngle => ParseAngle(Settings.GraphAngle);

    private static readonly Color[] GraphPalette =
    {
        Color.FromRgb(0x4C, 0xC2, 0xFF), Color.FromRgb(0xFF, 0x9F, 0x43), Color.FromRgb(0x6B, 0xD9, 0x68), Color.FromRgb(0xFF, 0x6F, 0xA8),
        Color.FromRgb(0xB7, 0x94, 0xFF), Color.FromRgb(0xFF, 0xD8, 0x4D), Color.FromRgb(0x4D, 0xE0, 0xC8), Color.FromRgb(0xFF, 0x6B, 0x6B),
    };

    /// <summary>
    /// Gives each function screen its graph color: the screen's own color if it has one (lightened if it's too dark to
    /// see on the graph), otherwise the next color from the palette.
    /// </summary>
    private void RefreshFunctionColors()
    {
        int i = 0;
        foreach (var s in Screens)
        {
            if (!s.IsFunction)
            {
                s.SetGraphColor(null, false);
                continue;
            }
            Color c = ColorUtil.TryParse(s.ColorHex, out var custom)
                ? (ColorUtil.IsLight(custom) ? custom : ColorUtil.Mix(custom, Colors.White, 0.35))
                : GraphPalette[i % GraphPalette.Length];
            i++;
            s.SetGraphColor(c, IsGraphing);
        }
        GraphChanged?.Invoke();
    }

    /// <summary>RAD → DEG → GRAD for graphing (separate from the scientific keypad's setting).</summary>
    public void SetGraphAngle(AngleMode mode)
    {
        Settings.GraphAngle = mode.ToString();
        if (IsGraphing) CalcEngine.Angle = mode;
        RefreshAll();
    }

    // ---------- Programmer mode ----------

    public bool IsProgrammer => Settings.Mode == "Programmer";
    public int ProgrammerBase => Settings.ProgrammerBase;
    public string HexText { get; private set; } = "0";
    public string DecText { get; private set; } = "0";
    public string OctText { get; private set; } = "0";
    public string BinText { get; private set; } = "0";

    public string WordSizeText => Settings.WordBits switch { 8 => "BYTE", 16 => "WORD", 32 => "DWORD", _ => "QWORD" };

    /// <summary>Shows the active screen's value in all four bases (Programmer mode).</summary>
    private void RefreshProgrammerPanel()
    {
        if (_active == null) return;
        if (_active.Value is decimal v)
        {
            var bi = new System.Numerics.BigInteger(Math.Truncate(v));
            int bits = CalcEngine.WordBits;
            HexText = ProgrammerEngine.Format(bi, 16, bits, true);
            DecText = ProgrammerEngine.Format(bi, 10, bits, Settings.UseGrouping);
            OctText = ProgrammerEngine.Format(bi, 8, bits, true);
            BinText = ProgrammerEngine.Format(bi, 2, bits, true);
        }
        else HexText = DecText = OctText = BinText = "—";
        OnPropertyChanged(nameof(HexText));
        OnPropertyChanged(nameof(DecText));
        OnPropertyChanged(nameof(OctText));
        OnPropertyChanged(nameof(BinText));
    }

    public static ShiftKind ParseShift(string? value) => value switch
    {
        "Logical" => ShiftKind.Logical,
        "Rotate" => ShiftKind.Rotate,
        _ => ShiftKind.Arithmetic,
    };

    /// <summary>HEX/DEC/OCT/BIN: numbers are stored in decimal, so this only changes how they're shown and typed.</summary>
    public void SetProgrammerBase(int @base)
    {
        if (@base is not (2 or 8 or 10 or 16) || Settings.ProgrammerBase == @base) return;
        Settings.ProgrammerBase = @base;
        OnPropertyChanged(nameof(ProgrammerBase));
        RefreshAll();
    }

    /// <summary>QWORD → DWORD → WORD → BYTE → QWORD.</summary>
    public void CycleWordSize()
    {
        int next = Settings.WordBits switch { 64 => 32, 32 => 16, 16 => 8, _ => 64 };
        Settings.WordBits = next;
        CalcEngine.WordBits = next;
        OnPropertyChanged(nameof(WordSizeText));
        RefreshAll();
    }

    public void SetShiftKind(ShiftKind kind)
    {
        Settings.ShiftKind = kind.ToString();
        CalcEngine.Shift = kind;
        RefreshAll();
    }

    private void RefreshTape()
    {
        TapeLines = TapeVisible && _active != null ? TapeBuilder.Build(this, _active) : Array.Empty<TapeLine>();
        OnPropertyChanged(nameof(TapeLines));
        OnPropertyChanged(nameof(TapeIsEmpty));
    }

    public string TapeText() => _active == null ? "" : TapeBuilder.ToText(TapeBuilder.Build(this, _active));

    public double TapeFontSize => Settings.TapeFontSize is >= 9 and <= 40 ? Settings.TapeFontSize : 13.5;

    public Brush TapeTextBrush => ColorUtil.TryParse(Settings.TapeTextColor, out var c) ? ColorUtil.Brush(c) : Brushes.White;

    /// <summary>Operators and rules: the text color, dimmed.</summary>
    public Brush TapeMutedBrush => ColorUtil.TryParse(Settings.TapeTextColor, out var c)
        ? ColorUtil.Brush(ColorUtil.WithAlpha(c, 0x99))
        : ColorUtil.Brush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    // ---------- Active screen highlight ----------

    /// <summary>hex = custom color, "None" = no fill highlight, null = default.</summary>
    public void SetHighlightFill(string? value)
    {
        Settings.HighlightFill = value == "None" ? "None" : ColorUtil.Normalize(value);
        RefreshScreenBrushes();
    }

    /// <summary>hex = custom color, "None" = no border, null = default.</summary>
    public void SetHighlightBorder(string? value)
    {
        Settings.HighlightBorder = value == "None" ? "None" : ColorUtil.Normalize(value);
        RefreshScreenBrushes();
    }

    private void RefreshScreenBrushes()
    {
        foreach (var s in Screens) s.RefreshBrushes();
        SettingsChanged?.Invoke();
    }

    public void SetTapeFontSize(double size)
    {
        Settings.TapeFontSize = Math.Clamp(size, 9, 40);
        OnPropertyChanged(nameof(TapeFontSize));
        SettingsChanged?.Invoke();
    }

    public void SetTapeTextColor(string? hex)
    {
        Settings.TapeTextColor = ColorUtil.Normalize(hex);
        OnPropertyChanged(nameof(TapeTextBrush));
        OnPropertyChanged(nameof(TapeMutedBrush));
        SettingsChanged?.Invoke();
    }

    /// <summary>F-E (e-notation) only applies on the scientific keypad, like the Windows Calculator.</summary>
    private bool UseENotation => Settings.ScientificNotation && Settings.Mode == "Scientific";

    /// <summary>Formats a value for the current mode: a base in Programmer mode, h:mm:ss in Time mode.</summary>
    public string Format(decimal v) => IsProgrammer
        ? ProgrammerEngine.Format(new System.Numerics.BigInteger(Math.Truncate(v)), Settings.ProgrammerBase, CalcEngine.WordBits, Settings.UseGrouping)
        : IsTime ? TimeEngine.FormatDuration(v, Settings.UseGrouping) : FormatNumber(v);

    /// <summary>
    /// Formats a plain number (e.g. a time divided by a time in Time mode, where the decimals chip is hidden and
    /// plain numbers show as many decimals as they need).
    /// </summary>
    public string FormatNumber(decimal v) =>
        NumberFormatter.FormatResult(v, IsTime ? -1 : Settings.DecimalPlaces, Settings.UseGrouping, UseENotation);

    /// <summary>Formats a past result; in Time mode results that aren't times stay plain numbers.</summary>
    public string FormatStored(string expression, decimal v) =>
        IsTime && !CalcEngine.Evaluate(expression).Duration ? FormatNumber(v) : Format(v);

    /// <summary>Formats a result too large for exact decimal (always e-notation).</summary>
    public string FormatWide(double v) => NumberFormatter.FormatScientific(v, Settings.DecimalPlaces);
    public string FormatExpr(string e) =>
        NumberFormatter.FormatExpression(e, Settings.UseGrouping, IsProgrammer ? Settings.ProgrammerBase : 10);

    /// <summary>Sizes the screen text to the height each screen gets (screens shrink as more are added).</summary>
    public void SetCardHeight(double h)
    {
        const double lineSpacing = 1.33; // Segoe UI
        double avail = h - 2 - 6 - 15;   // gap, padding, name row
        bool compact = h < 88;
        double expr, result;
        if (compact)
        {
            expr = 12.5;
            result = Math.Clamp(avail / lineSpacing, 14, 48);
        }
        else
        {
            expr = Math.Clamp(avail * 0.2, 12.5, 16);
            result = Math.Clamp((avail - Math.Ceiling(expr * lineSpacing)) / lineSpacing - 0.5, 16, 48);
        }
        CompactScreens = compact;
        ExpressionFontSize = Math.Round(expr, 1);
        ResultFontSize = Math.Floor(result * 2) / 2;
    }

    // ---------- Keys ----------

    public void Press(string key)
    {
        var s = Active;
        if (IsProgrammer && PressProgrammer(s, key)) return;
        switch (key)
        {
            case "0": case "1": case "2": case "3": case "4":
            case "5": case "6": case "7": case "8": case "9":
                Apply(s, e => ExpressionEditor.AppendDigit(e, key[0]), EditMode.New);
                break;
            case ".": Apply(s, ExpressionEditor.AppendDecimal, EditMode.New); break;
            case "+": case "−": Apply(s, e => ExpressionEditor.AppendOperator(e, key[0]), EditMode.Continue); break;
            case "×": case "÷": Apply(s, e => ExpressionEditor.AppendOperator(e, key[0]), EditMode.ContinueWrap); break;
            case "(": Apply(s, ExpressionEditor.OpenParen, EditMode.New); break;
            case ")": Apply(s, ExpressionEditor.CloseParen, EditMode.Continue); break;
            case "%": Apply(s, ExpressionEditor.Percent, EditMode.ContinueWrap); break;
            case "sqr": Apply(s, ExpressionEditor.Square, EditMode.ContinueWrap); break;
            case "sqrt": Apply(s, ExpressionEditor.SquareRoot, EditMode.ContinueWrap); break;
            case "inv": Apply(s, ExpressionEditor.Reciprocal, EditMode.ContinueWrap); break;
            case "neg": Apply(s, ExpressionEditor.Negate, EditMode.ContinueWrap); break;
            case "back": Backspace(s); break;
            case "CE": ClearEntry(s); break;
            case "C": ClearScreen(s); break;
            case "=": Calculate(); break;
            case "MC": MemoryClear(); break;
            case "MR": MemoryRecall(); break;
            case "MS": MemoryStore(); break;
            case "M+": MemoryAdd(1); break;
            case "M−": MemoryAdd(-1); break;

            // ----- scientific keys -----
            case "pi": Apply(s, e => ExpressionEditor.AppendConstant(e, CalcEngine.Pi), EditMode.New); break;
            case "euler": Apply(s, e => ExpressionEditor.AppendConstant(e, CalcEngine.Euler), EditMode.New); break;
            case "cube": Apply(s, ExpressionEditor.Cube, EditMode.ContinueWrap); break;
            case "fact": Apply(s, ExpressionEditor.Factorial, EditMode.ContinueWrap); break;
            case "cbrt": Apply(s, ExpressionEditor.CubeRoot, EditMode.ContinueWrap); break;
            case "pow": Apply(s, e => ExpressionEditor.AppendOperator(e, CalcEngine.Power), EditMode.ContinueWrap); break;
            case "yroot": Apply(s, e => ExpressionEditor.AppendOperator(e, CalcEngine.YRoot), EditMode.ContinueWrap); break;
            case "mod": Apply(s, e => ExpressionEditor.AppendOperator(e, CalcEngine.Mod), EditMode.ContinueWrap); break;
            case "logbase": Apply(s, e => ExpressionEditor.AppendOperator(e, CalcEngine.LogBase), EditMode.ContinueWrap); break;
            case "exp": Apply(s, ExpressionEditor.AppendExp, EditMode.ContinueWrap); break;
            case "pow10": Apply(s, e => ExpressionEditor.PowerOf(e, "10"), EditMode.ContinueWrap); break;
            case "pow2": Apply(s, e => ExpressionEditor.PowerOf(e, "2"), EditMode.ContinueWrap); break;
            case "powe": Apply(s, e => ExpressionEditor.PowerOf(e, CalcEngine.Euler.ToString()), EditMode.ContinueWrap); break;
            case "rand": InsertValue(s, Math.Round((decimal)Random.Shared.NextDouble(), 12)); break;

            // ----- time keys -----
            case ":": Apply(s, ExpressionEditor.AppendColon, EditMode.New); break;
            case "uh": Apply(s, e => ExpressionEditor.AppendUnit(e, TimeEngine.Hours), EditMode.New); break;
            case "umin": Apply(s, e => ExpressionEditor.AppendUnit(e, TimeEngine.Minutes), EditMode.New); break;
            case "us": Apply(s, e => ExpressionEditor.AppendUnit(e, TimeEngine.Seconds), EditMode.New); break;
            case "ums": Apply(s, e => ExpressionEditor.AppendUnit(e, TimeEngine.Millis), EditMode.New); break;
            case "now": Apply(s, e => ExpressionEditor.InsertToken(e, TimeEngine.NowLiteral(DateTime.Now)), EditMode.New); break;

            // ----- graphing -----
            case "varx": Apply(s, ExpressionEditor.AppendVariable, EditMode.New); break;
            default:
                if (CalcEngine.Functions.Contains(key))
                    Apply(s, e => ExpressionEditor.InsertFunction(e, key), EditMode.ContinueWrap);
                break;
        }
    }

    /// <summary>Programmer-mode keys (digits in the current base, A–F, bitwise operators). Returns false for keys handled as usual.</summary>
    private bool PressProgrammer(ScreenViewModel s, string key)
    {
        int @base = Settings.ProgrammerBase, bits = CalcEngine.WordBits;
        // Digits "0"–"9", and hex digits as "xA"–"xF" (so they can't be confused with the C = clear key).
        int digit = key.Length == 1 && key[0] is >= '0' and <= '9' ? key[0] - '0'
                  : key.Length == 2 && key[0] == 'x' && key[1] is >= 'A' and <= 'F' ? key[1] - 'A' + 10
                  : -1;
        if (digit >= 0)
        {
            if (digit < @base) Apply(s, e => ExpressionEditor.AppendDigitInBase(e, digit, @base, bits), EditMode.New);
            return true;
        }
        switch (key)
        {
            case ".": return true; // whole numbers only
            case "back":
                if (s.Expression.Length == 0) return true;
                PushUndo();
                s.SetExpression(s.JustEvaluated ? s.Expression : ExpressionEditor.BackspaceInBase(s.Expression, @base), false);
                NotifyChanged();
                return true;
            case "%":
            case "mod": Apply(s, e => ExpressionEditor.AppendOperator(e, CalcEngine.Mod), EditMode.ContinueWrap); return true;
            case "and": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.And), EditMode.ContinueWrap); return true;
            case "or": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.Or), EditMode.ContinueWrap); return true;
            case "xor": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.Xor), EditMode.ContinueWrap); return true;
            case "nand": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.Nand), EditMode.ContinueWrap); return true;
            case "nor": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.Nor), EditMode.ContinueWrap); return true;
            case "lsh": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.ShiftLeft), EditMode.ContinueWrap); return true;
            case "rsh": Apply(s, e => ExpressionEditor.AppendOperator(e, ProgrammerEngine.ShiftRight), EditMode.ContinueWrap); return true;
            case "not": Apply(s, e => ExpressionEditor.InsertFunction(e, "not"), EditMode.ContinueWrap); return true;
        }
        return false;
    }

    private void Apply(ScreenViewModel s, Func<string, string> edit, EditMode mode)
    {
        string current = s.Expression;
        string basis = current;
        if (s.JustEvaluated)
        {
            if (mode == EditMode.New || s.HasError) basis = "";
            else if (mode == EditMode.ContinueWrap) basis = ExpressionEditor.AsOperand(current);
        }
        string next = edit(basis);
        if (s.JustEvaluated ? next == basis : next == current) return;
        if (next.Length > MaxExpressionLength)
        {
            Toast("That calculation is getting too long for one screen.");
            return;
        }
        PushUndo();
        s.SetExpression(next, false);
        NotifyChanged();
    }

    private void Backspace(ScreenViewModel s)
    {
        if (s.Expression.Length == 0) return;
        PushUndo();
        // After "=", the first backspace re-opens the calculation for editing.
        s.SetExpression(s.JustEvaluated ? s.Expression : ExpressionEditor.Backspace(s.Expression), false);
        NotifyChanged();
    }

    private void ClearEntry(ScreenViewModel s)
    {
        if (s.JustEvaluated) { ClearScreen(s); return; }
        string next = ExpressionEditor.ClearEntry(s.Expression);
        if (next == s.Expression) return;
        PushUndo();
        s.SetExpression(next, false);
        NotifyChanged();
    }

    public void ClearScreen(ScreenViewModel s)
    {
        if (s.Expression.Length == 0 && !s.JustEvaluated) return;
        PushUndo();
        s.SetExpression("", false);
        NotifyChanged();
    }

    /// <summary>"=": finishes the calculation, records it in the screen's history and (optionally) opens a new screen.</summary>
    public void Calculate()
    {
        var s = Active;
        if (s.JustEvaluated) return;
        string prepared = CalcEngine.PrepareForEval(s.Expression);
        if (prepared.Length == 0) return;
        if (CalcEngine.IsFunction(prepared))
        {
            // A function of x: "=" finishes it (it stays on the graph) and moves on, like a calculation.
            if (CalcEngine.CheckFunction(prepared, GraphAngle) is { } problem)
            {
                Toast($"Can't graph this yet: {problem}");
                return;
            }
            PushUndo();
            s.SetExpression(prepared, true);
            OpenNextScreenAfter(s);
            if (!IsGraphing) Toast("Switch to Graphing mode (Alt+6) to see this function");
            NotifyChanged();
            return;
        }
        PushUndo();
        var result = CalcEngine.Evaluate(prepared);
        s.SetExpression(prepared, true);
        if (result.Ok)
        {
            s.History.Add(new HistoryItem
            {
                Expression = prepared,
                Result = result.Exact ?? 0m,
                Approx = result.Exact.HasValue ? null : result.Approx,
                Time = DateTime.Now,
            });
            while (s.History.Count > MaxHistory) s.History.RemoveAt(0);
            OpenNextScreenAfter(s);
        }
        NotifyChanged();
    }

    /// <summary>"=" on the last screen opens a fresh one (unless turned off).</summary>
    private void OpenNextScreenAfter(ScreenViewModel s)
    {
        if (!Settings.NewScreenOnEquals || s != Screens[^1] || Screens.Count >= MaxScreens) return;
        var n = CreateScreen(NextDefaultName());
        Screens.Add(n);
        SetActive(n);
        RecalcTotal();
    }

    // ---------- Memory ----------

    private void MemoryStore()
    {
        if (Active.Value is not decimal v) return;
        PushUndo();
        _memory = v;
        HasMemory = true;
        OnPropertyChanged(nameof(MemoryText));
        NotifyChanged();
    }

    private void MemoryAdd(int sign)
    {
        if (Active.Value is not decimal v) return;
        decimal next;
        try { next = _memory + sign * v; }
        catch (OverflowException) { Toast("Memory overflow"); return; }
        PushUndo();
        _memory = next;
        HasMemory = true;
        OnPropertyChanged(nameof(MemoryText));
        NotifyChanged();
    }

    private void MemoryClear()
    {
        if (!HasMemory) return;
        PushUndo();
        _memory = 0m;
        HasMemory = false;
        OnPropertyChanged(nameof(MemoryText));
        NotifyChanged();
    }

    public void MemoryRecall()
    {
        if (HasMemory) InsertValue(Active, _memory);
    }

    // ---------- Values between screens ----------

    /// <summary>
    /// Inserts a value as an operand. In Time mode values are times in seconds and go in as clock notation
    /// (1:30:00) unless <paramref name="asTime"/> says otherwise.
    /// </summary>
    public void InsertValue(ScreenViewModel target, decimal value, bool? asTime = null)
    {
        if (IsProgrammer) value = Math.Truncate(value); // whole numbers only
        string basis = target.JustEvaluated ? "" : target.Expression;
        string next = ExpressionEditor.InsertToken(basis, asTime ?? IsTime ? TimeEngine.ToLiteral(value) : NumberFormatter.ToPlain(value));
        if (next.Length > MaxExpressionLength)
        {
            Toast("That calculation is getting too long for one screen.");
            return;
        }
        PushUndo();
        target.SetExpression(next, false);
        NotifyChanged();
    }

    public void InsertFromScreen(ScreenViewModel source)
    {
        if (source == Active) return;
        if (source.Value is not decimal v)
        {
            Toast($"“{source.Name}” doesn't have a valid result.");
            return;
        }
        InsertValue(Active, v, IsTime && source.IsDuration);
        Toast($"Inserted {source.ResultText} from “{source.Name}”");
    }

    public void InsertTotal()
    {
        if (TotalIsWide) { Toast("The total is too large to insert."); return; }
        InsertValue(Active, TotalValue);
    }

    public void Paste(string text)
    {
        string frag = ExpressionEditor.SanitizePaste(text, CultureInfo.CurrentCulture);
        if (frag.Length == 0)
        {
            Toast("The clipboard doesn't contain a number or calculation.");
            return;
        }
        var s = Active;
        string basis = s.JustEvaluated ? "" : s.Expression;
        string next;
        string asNumber = frag.Replace('−', '-');
        if (decimal.TryParse(asNumber, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal num))
            next = ExpressionEditor.InsertValue(basis, num);
        else if (ExpressionEditor.EndsWithOperand(basis) && (ExpressionEditor.IsDigitOrDot(frag[0]) || frag[0] == '(' || frag[0] == '√'))
            next = basis + "×" + frag;
        else
            next = basis + frag;
        if (next.Length > MaxExpressionLength)
        {
            Toast("That calculation is too long to paste.");
            return;
        }
        PushUndo();
        s.SetExpression(next, false);
        NotifyChanged();
    }

    // ---------- Screens ----------

    public void SetActive(ScreenViewModel s)
    {
        if (_active == s) return;
        if (_active != null) _active.IsActive = false;
        _active = s;
        s.IsActive = true;
        OnPropertyChanged(nameof(Active));
        RefreshTape();
        RefreshProgrammerPanel();
        RefreshTimePanel();
        ActiveChanged?.Invoke();
    }

    public void Activate(ScreenViewModel s)
    {
        if (_active == s) return;
        SetActive(s);
        StateChanged?.Invoke();
    }

    public void SelectRelative(int delta)
    {
        int i = Math.Clamp(Screens.IndexOf(Active) + delta, 0, Screens.Count - 1);
        Activate(Screens[i]);
    }

    public void SelectIndex(int index)
    {
        if (index >= 0 && index < Screens.Count) Activate(Screens[index]);
    }

    private ScreenViewModel CreateScreen(string name) => new(this) { Name = name };

    private string NextDefaultName() => UniqueName("Screen", true);

    private string UniqueName(string baseName, bool numbered)
    {
        var used = new HashSet<string>(Screens.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
        if (!numbered && !used.Contains(baseName)) return baseName;
        for (int n = numbered ? 1 : 2; ; n++)
        {
            string candidate = $"{baseName} {n}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    public void AddScreen()
    {
        if (Screens.Count >= MaxScreens)
        {
            Toast($"You can have up to {MaxScreens} screens.");
            return;
        }
        PushUndo();
        var s = CreateScreen(NextDefaultName());
        Screens.Add(s);
        SetActive(s);
        RecalcTotal();
        NotifyChanged();
    }

    public void Duplicate(ScreenViewModel src)
    {
        if (Screens.Count >= MaxScreens)
        {
            Toast($"You can have up to {MaxScreens} screens.");
            return;
        }
        PushUndo();
        var copy = CreateScreen(UniqueName(src.Name + " copy", false));
        copy.ColorHex = src.ColorHex;
        copy.DigitsColor = src.DigitsColor;
        copy.NameColor = src.NameColor;
        copy.IncludeInTotal = src.IncludeInTotal;
        foreach (var h in src.History) copy.History.Add(h);
        copy.SetExpression(src.Expression, src.JustEvaluated);
        Screens.Insert(Screens.IndexOf(src) + 1, copy);
        SetActive(copy);
        RecalcTotal();
        NotifyChanged();
    }

    public void Delete(ScreenViewModel s)
    {
        int idx = Screens.IndexOf(s);
        if (idx < 0) return;
        PushUndo();
        if (Screens.Count == 1)
        {
            s.SetExpression("", false);
            s.History.Clear();
            Toast("Screen cleared (the last screen can't be deleted)");
            NotifyChanged();
            return;
        }
        bool wasActive = s == Active;
        Screens.RemoveAt(idx);
        if (wasActive)
        {
            _active = null;
            SetActive(Screens[Math.Min(idx, Screens.Count - 1)]);
        }
        RecalcTotal();
        NotifyChanged();
        Toast($"Deleted “{s.Name}” — Ctrl+Z to undo");
    }

    public void Move(ScreenViewModel s, int delta) => MoveTo(s, Screens.IndexOf(s) + delta);

    public void MoveTo(ScreenViewModel s, int newIndex)
    {
        int idx = Screens.IndexOf(s);
        if (idx < 0) return;
        newIndex = Math.Clamp(newIndex, 0, Screens.Count - 1);
        if (newIndex == idx) return;
        PushUndo();
        Screens.Move(idx, newIndex);
        RefreshFunctionColors();
        NotifyChanged();
        ActiveChanged?.Invoke();
    }

    public void Rename(ScreenViewModel s, string name)
    {
        name = (name ?? "").Trim();
        if (name.Length > 48) name = name[..48];
        if (name.Length == 0 || name == s.Name) return;
        PushUndo();
        s.Name = name;
        NotifyChanged();
    }

    public void SetColor(ScreenViewModel s, string? hex)
    {
        string? normalized = ColorUtil.Normalize(hex);
        if (normalized == s.ColorHex) return;
        PushUndo();
        s.ColorHex = normalized;
        RefreshFunctionColors();
        NotifyChanged();
    }

    public void SetDigitsColor(ScreenViewModel s, string? hex)
    {
        string? normalized = ColorUtil.Normalize(hex);
        if (normalized == s.DigitsColor) return;
        PushUndo();
        s.DigitsColor = normalized;
        NotifyChanged();
    }

    public void SetNameColor(ScreenViewModel s, string? hex)
    {
        string? normalized = ColorUtil.Normalize(hex);
        if (normalized == s.NameColor) return;
        PushUndo();
        s.NameColor = normalized;
        NotifyChanged();
    }

    public void ResetScreenColors(ScreenViewModel s)
    {
        if (!s.HasCustomColors) return;
        PushUndo();
        s.ColorHex = null;
        s.DigitsColor = null;
        s.NameColor = null;
        RefreshFunctionColors();
        NotifyChanged();
    }

    public void ToggleInclude(ScreenViewModel s)
    {
        PushUndo();
        s.IncludeInTotal = !s.IncludeInTotal;
        RecalcTotal();
        NotifyChanged();
    }

    public void ClearHistory(ScreenViewModel s)
    {
        if (s.History.Count == 0) return;
        PushUndo();
        s.History.Clear();
        NotifyChanged();
    }

    public void RestoreFromHistory(ScreenViewModel s, HistoryItem item)
    {
        PushUndo();
        s.SetExpression(item.Expression, true);
        SetActive(s);
        NotifyChanged();
    }

    public void ClearAllScreens()
    {
        if (Screens.All(s => s.Expression.Length == 0)) return;
        PushUndo();
        foreach (var s in Screens) s.SetExpression("", false);
        NotifyChanged();
        Toast("All screens cleared — Ctrl+Z to undo");
    }

    public void NewSession()
    {
        PushUndo();
        LoadStateInternal(new SessionState { Screens = new List<ScreenState> { new() { Name = "Screen 1" } } });
        IsDirty = false;
        NotifyChanged(false);
        Toast("Started a new session — Ctrl+Z to undo");
    }

    // ---------- Totals ----------

    internal void RecalcTotal()
    {
        if (_loading) return;
        decimal sum = 0m;
        double wideSum = 0;
        int count = 0;
        bool overflow = false;
        foreach (var s in Screens)
        {
            if (!s.IncludeInTotal) continue;
            if (IsTime && !s.IsDuration) continue; // Σ adds up times; a plain number (1:30 ÷ 0:15 = 6) isn't one
            if (s.Value is decimal v)
            {
                wideSum += (double)v;
                if (!overflow)
                {
                    try { sum += v; }
                    catch (OverflowException) { overflow = true; }
                }
                count++;
            }
            else if (s.WideValue is double w)
            {
                wideSum += w;
                overflow = true; // too large for an exact total
                count++;
            }
        }
        TotalIsWide = overflow;
        TotalValue = overflow ? 0m : sum;
        TotalText = !overflow ? Format(sum) : double.IsFinite(wideSum) ? FormatWide(wideSum) : "Overflow";
        TotalTooltip = $"Total of {count} screen{(count == 1 ? "" : "s")} (Σ). Click to insert it into the active screen.";
        OnPropertyChanged(nameof(TotalValue));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(TotalTooltip));
        RefreshFunctionColors();
    }

    // ---------- Settings ----------

    public void SetDecimalPlaces(int places)
    {
        Settings.DecimalPlaces = places;
        RefreshAll();
    }

    public void SetGrouping(bool on)
    {
        Settings.UseGrouping = on;
        RefreshAll();
    }

    public void SetNewScreenOnEquals(bool on)
    {
        Settings.NewScreenOnEquals = on;
        SettingsChanged?.Invoke();
    }

    public static AngleMode ParseAngle(string? value) => value switch
    {
        "Rad" => AngleMode.Rad,
        "Grad" => AngleMode.Grad,
        _ => AngleMode.Deg,
    };

    /// <summary>DEG → RAD → GRAD; recalculates every screen.</summary>
    public void SetAngleMode(AngleMode mode)
    {
        Settings.AngleMode = mode.ToString();
        CalcEngine.Angle = mode;
        RefreshAll();
    }

    /// <summary>F-E: show results in e-notation.</summary>
    public void SetScientificNotation(bool on)
    {
        Settings.ScientificNotation = on;
        RefreshAll();
    }

    /// <summary>Standard, Scientific, Programmer, Date, Time or Graphing: changes how screens are calculated and shown.</summary>
    public void SetMode(string mode)
    {
        if (Settings.Mode == mode) return;
        Settings.Mode = mode;
        CalcEngine.Programmer = mode == "Programmer";
        CalcEngine.Time = mode == "Time";
        CalcEngine.Angle = ParseAngle(mode == "Graphing" ? Settings.GraphAngle : Settings.AngleMode);
        OnPropertyChanged(nameof(IsProgrammer));
        OnPropertyChanged(nameof(IsTime));
        OnPropertyChanged(nameof(IsGraphing));
        OnPropertyChanged(nameof(ShowDecimals));
        RefreshAll();
    }

    private void RefreshAll()
    {
        foreach (var s in Screens) s.Recalc();
        RecalcTotal();
        OnPropertyChanged(nameof(MemoryText));
        OnPropertyChanged(nameof(DecimalsText));
        RefreshTape();
        RefreshProgrammerPanel();
        RefreshTimePanel();
        SettingsChanged?.Invoke();
    }

    // ---------- State, undo & sessions ----------

    public SessionState ToState() => new()
    {
        Name = SessionName,
        Dirty = IsDirty,
        ActiveIndex = Math.Max(0, Screens.IndexOf(Active)),
        Memory = _memory,
        HasMemory = HasMemory,
        Screens = Screens.Select(s => s.ToState()).ToList(),
    };

    public void LoadSession(SessionState st, bool undoable, bool keepDirty = false)
    {
        if (undoable) PushUndo();
        LoadStateInternal(st);
        IsDirty = keepDirty && st.Dirty && SessionName != null;
        NotifyChanged(false);
    }

    public void MarkSaved() => IsDirty = false;

    private void LoadStateInternal(SessionState st)
    {
        _loading = true;
        try
        {
            if (_active != null) _active.IsActive = false;
            _active = null;
            Screens.Clear();
            foreach (var ss in (st.Screens ?? new List<ScreenState>()).Take(MaxScreens))
            {
                if (ss == null) continue;
                var s = new ScreenViewModel(this);
                s.Load(ss);
                Screens.Add(s);
            }
            if (Screens.Count == 0) Screens.Add(CreateScreen("Screen 1"));
            _memory = st.Memory;
            HasMemory = st.HasMemory;
            SessionName = st.Name;
        }
        finally
        {
            _loading = false;
        }
        foreach (var s in Screens) s.Recalc();
        SetActive(Screens[Math.Clamp(st.ActiveIndex, 0, Screens.Count - 1)]);
        RecalcTotal();
        RefreshTape();
        OnPropertyChanged(nameof(MemoryText));
    }

    private string Snapshot() => JsonSerializer.Serialize(ToState());

    private void PushUndo()
    {
        if (_loading) return;
        _undo.Add(Snapshot());
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
        NotifyUndoState();
    }

    public void Undo()
    {
        if (_undo.Count == 0) { Toast("Nothing to undo"); return; }
        _redo.Add(Snapshot());
        RestoreSnapshot(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        NotifyUndoState();
    }

    public void Redo()
    {
        if (_redo.Count == 0) { Toast("Nothing to redo"); return; }
        _undo.Add(Snapshot());
        RestoreSnapshot(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
        NotifyUndoState();
    }

    /// <summary>Keeps the undo/redo buttons enabled or dimmed.</summary>
    private void NotifyUndoState()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    private void RestoreSnapshot(string json)
    {
        var st = JsonSerializer.Deserialize<SessionState>(json);
        if (st == null) return;
        bool dirty = st.Dirty;
        LoadStateInternal(st);
        IsDirty = dirty;
        NotifyChanged(false);
    }

    private void NotifyChanged(bool dirty = true)
    {
        if (dirty && SessionName != null) IsDirty = true;
        StateChanged?.Invoke();
    }

    private void Toast(string message) => ToastRequested?.Invoke(message);

    // ---------- Export ----------

    public string DescribeScreen(ScreenViewModel s)
    {
        string prepared = CalcEngine.PrepareForEval(s.Expression);
        return prepared.Length == 0 ? $"{s.Name}: {s.ResultText}" : $"{s.Name}: {FormatExpr(prepared)} = {s.ResultText}";
    }

    public string ToPlainText()
    {
        var sb = new StringBuilder();
        foreach (var s in Screens) sb.AppendLine(DescribeScreen(s));
        sb.Append("Total (Σ): ").Append(TotalText);
        return sb.ToString();
    }

    public string ToCsv()
    {
        static string Q(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder();
        sb.AppendLine("Screen,Calculation,Result,In total");
        foreach (var s in Screens)
        {
            string calc = NumberFormatter.FormatExpression(CalcEngine.PrepareForEval(s.Expression), false);
            string result = s.Value is decimal v ? NumberFormatter.ToPlain(v).Replace('−', '-') : Q(s.ResultText);
            sb.Append(Q(s.Name)).Append(',').Append(Q(calc)).Append(',').Append(result).Append(',').AppendLine(s.IncludeInTotal ? "yes" : "no");
        }
        sb.Append("Total,,").Append(NumberFormatter.ToPlain(TotalValue).Replace('−', '-')).AppendLine(",");
        return sb.ToString();
    }
}
