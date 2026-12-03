using System;
using System.Globalization;
using System.Text;

namespace MultiScreenCalc.Core;

/// <summary>
/// Time calculations (Time mode). Durations are measured in seconds.
///
/// Times can be typed as clock notation, h:mm or h:mm:ss(.fff) — "1:30" is 1 hour 30 minutes — or as numbers with a
/// unit: 1ʰ (hours), 1ᵐ (minutes), 1ˢ (seconds), 1ₘ (milliseconds). After a unit, another number continues the time,
/// so "1ʰ30ᵐ" is 1:30:00, and "1ʰ30" (no unit) means 30 of the next smaller unit.
/// Plain numbers added to or subtracted from a time are in the chosen input unit; elsewhere they are plain factors
/// (1:30 × 2 = 3:00:00). A time divided by a time is a plain number (1:30 ÷ 0:15 = 6).
/// </summary>
public static class TimeEngine
{
    public const char Hours = 'ʰ';
    public const char Minutes = 'ᵐ';
    public const char Seconds = 'ˢ';
    public const char Millis = 'ₘ';
    public const char Colon = ':';
    public const string Units = "ʰᵐˢₘ";

    private const string Supported = "0123456789.:+−×÷⨸()%" + Units;

    public static bool IsUnit(char c) => Units.IndexOf(c) >= 0;

    public static decimal UnitSeconds(char unit) => unit switch
    {
        Hours => 3600m,
        Minutes => 60m,
        Seconds => 1m,
        _ => 0.001m,
    };

    /// <summary>Seconds per unit for the "Hours"/"Minutes"/"Seconds"/"Milliseconds" setting.</summary>
    public static decimal UnitSeconds(string? setting) => setting switch
    {
        "Hours" => 3600m,
        "Seconds" => 1m,
        "Milliseconds" => 0.001m,
        _ => 60m,
    };

    private static char? NextSmaller(char unit) => unit switch
    {
        Hours => Minutes,
        Minutes => Seconds,
        Seconds => Millis,
        _ => null,
    };

    /// <summary>True if the expression contains a clock-notation time or a unit.</summary>
    public static bool UsesTimeSyntax(string e) => e.IndexOf(Colon) >= 0 || e.IndexOfAny(Units.ToCharArray()) >= 0;

    /// <summary>
    /// Evaluates a time expression. Returns the value in seconds when <c>Duration</c> is true, otherwise a plain number
    /// (e.g. a time divided by a time). Plain numbers next to times in + and − are in <paramref name="unitSeconds"/>.
    /// </summary>
    public static (decimal Value, bool Duration) Evaluate(string expr, decimal unitSeconds)
    {
        foreach (char c in expr)
            if (Supported.IndexOf(c) < 0) throw new CalcException("Not available for times");
        var p = new Parser(expr, unitSeconds);
        var v = p.Run();
        return (v.Value, v.Dim == 1);
    }

    /// <summary>Parses "h:mm", "h:mm:ss" or "h:mm:ss.fff" into seconds. Empty parts count as 0.</summary>
    public static decimal ParseLiteral(string token)
    {
        string[] parts = token.Split(Colon);
        if (parts.Length > 3) throw new CalcException("Invalid time");
        decimal total = 0m;
        decimal[] scale = parts.Length == 2 ? new[] { 3600m, 60m } : new[] { 3600m, 60m, 1m };
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            bool last = i == parts.Length - 1;
            if (part.Length == 0 || part == ".") continue;
            if (!last && part.Contains('.')) throw new CalcException("Invalid time");
            if (part.IndexOf('.') != part.LastIndexOf('.')) throw new CalcException("Invalid time");
            if (!decimal.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal n))
                throw new CalcException("Invalid time");
            total += n * scale[i];
        }
        return total;
    }

    /// <summary>Formats seconds as h:mm:ss, adding .fff when there are milliseconds, e.g. "2:15:30.250".</summary>
    public static string FormatDuration(decimal seconds, bool grouping)
    {
        var nfi = CultureInfo.CurrentCulture.NumberFormat;
        decimal ms = Math.Round(seconds * 1000m, 0, MidpointRounding.AwayFromZero);
        bool negative = ms < 0;
        ms = Math.Abs(ms);
        decimal hours = Math.Floor(ms / 3_600_000m);
        ms -= hours * 3_600_000m;
        int minutes = (int)(ms / 60_000m);
        ms -= minutes * 60_000m;
        int secs = (int)(ms / 1000m);
        int millis = (int)(ms - secs * 1000m);
        var sb = new StringBuilder();
        if (negative && (hours > 0 || minutes > 0 || secs > 0 || millis > 0)) sb.Append(CalcEngine.Minus);
        sb.Append(hours.ToString(grouping ? "#,##0" : "0", nfi));
        sb.Append(':').Append(minutes.ToString("00", CultureInfo.InvariantCulture));
        sb.Append(':').Append(secs.ToString("00", CultureInfo.InvariantCulture));
        if (millis > 0) sb.Append(nfi.NumberDecimalSeparator).Append(millis.ToString("000", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>Seconds as expression characters in clock notation, e.g. "2:15:30.25" or "−0:05:00".</summary>
    public static string ToLiteral(decimal seconds)
    {
        decimal ms = Math.Round(seconds * 1000m, 0, MidpointRounding.AwayFromZero);
        bool negative = ms < 0;
        ms = Math.Abs(ms);
        decimal hours = Math.Floor(ms / 3_600_000m);
        decimal rest = ms - hours * 3_600_000m;
        int minutes = (int)(rest / 60_000m);
        decimal secs = (rest - minutes * 60_000m) / 1000m;
        string s = hours.ToString("0", CultureInfo.InvariantCulture) + ":" + minutes.ToString("00", CultureInfo.InvariantCulture) + ":"
                   + (secs < 10 ? "0" : "") + secs.ToString("0.###", CultureInfo.InvariantCulture);
        return negative ? CalcEngine.Minus + s : s;
    }

    /// <summary>The time of day as clock notation (for the "Now" key).</summary>
    public static string NowLiteral(DateTime now) =>
        ToLiteral((decimal)now.TimeOfDay.TotalMilliseconds / 1000m);

    private readonly record struct TimeValue(decimal Value, int Dim);

    private sealed class Parser
    {
        private readonly string _s;
        private readonly decimal _unit;
        private int _i;

        public Parser(string s, decimal unitSeconds)
        {
            _s = s;
            _unit = unitSeconds;
        }

        private char Peek => _i < _s.Length ? _s[_i] : '\0';

        public TimeValue Run()
        {
            var v = ParseExpression();
            if (_i < _s.Length) throw new CalcException("Invalid expression");
            return v;
        }

        /// <summary>A plain number next to a time in + or − is in the input unit.</summary>
        private TimeValue AsTime(TimeValue v) => v.Dim == 1 ? v : new TimeValue(v.Value * _unit, 1);

        private TimeValue ParseExpression()
        {
            var (acc, pct) = ParseTerm();
            if (pct) acc = acc with { Value = acc.Value / 100m };
            while (Peek == CalcEngine.Plus || Peek == CalcEngine.Minus)
            {
                char op = _s[_i++];
                var (rhs, rp) = ParseTerm();
                if (rp)
                {
                    if (rhs.Dim != 0) throw new CalcException("Invalid expression");
                    rhs = new TimeValue(acc.Value * rhs.Value / 100m, acc.Dim); // a + b% adds b percent of a
                }
                else if (acc.Dim != rhs.Dim)
                {
                    acc = AsTime(acc);
                    rhs = AsTime(rhs);
                }
                acc = new TimeValue(op == CalcEngine.Plus ? acc.Value + rhs.Value : acc.Value - rhs.Value, acc.Dim);
            }
            return acc;
        }

        private (TimeValue Value, bool Percent) ParseTerm()
        {
            var (f, pct) = ParseUnary();
            char c = Peek;
            if (c != CalcEngine.Times && c != CalcEngine.Divide && c != CalcEngine.Mod && c != '(') return (f, pct);
            TimeValue acc = pct ? f with { Value = f.Value / 100m } : f;
            while (Peek is CalcEngine.Times or CalcEngine.Divide or CalcEngine.Mod or '(')
            {
                char op = Peek;
                if (op == '(') op = CalcEngine.Times; // implicit multiplication, e.g. 2(1:30)
                else _i++;
                var (g, gp) = ParseUnary();
                if (gp) g = g with { Value = g.Value / 100m };
                switch (op)
                {
                    case CalcEngine.Times:
                        if (acc.Dim + g.Dim > 1) throw new CalcException("Can't multiply two times");
                        acc = new TimeValue(acc.Value * g.Value, acc.Dim + g.Dim);
                        break;
                    case CalcEngine.Divide:
                        if (g.Dim > acc.Dim) throw new CalcException("Can't divide by a time");
                        if (g.Value == 0m) throw new DivideByZeroException();
                        acc = new TimeValue(acc.Value / g.Value, acc.Dim - g.Dim);
                        break;
                    default: // mod
                        if (acc.Dim != g.Dim) { acc = AsTime(acc); g = AsTime(g); }
                        if (g.Value == 0m) throw new DivideByZeroException();
                        acc = new TimeValue(acc.Value % g.Value, acc.Dim);
                        break;
                }
            }
            return (acc, false);
        }

        private (TimeValue Value, bool Percent) ParseUnary()
        {
            if (Peek == CalcEngine.Minus)
            {
                _i++;
                var (v, p) = ParseUnary();
                return (v with { Value = -v.Value }, p);
            }
            if (Peek == CalcEngine.Plus)
            {
                _i++;
                return ParseUnary();
            }
            return ParsePostfix();
        }

        private (TimeValue Value, bool Percent) ParsePostfix()
        {
            TimeValue v = ParsePrimary();
            if (IsUnit(Peek))
            {
                // 1ʰ30ᵐ15ˢ: a unit, optionally followed by more numbers that continue the time.
                char unit = _s[_i++];
                if (v.Dim != 0) throw new CalcException("Invalid expression");
                decimal total = v.Value * UnitSeconds(unit);
                while (ExpressionEditor.IsDigit(Peek) || Peek == '.')
                {
                    decimal n = ParseNumber();
                    char? next = IsUnit(Peek) ? _s[_i++] : NextSmaller(unit);
                    if (next is not char u) throw new CalcException("Invalid expression");
                    total += n * UnitSeconds(u);
                    unit = u;
                }
                v = new TimeValue(total, 1);
            }
            bool pct = false;
            if (Peek == CalcEngine.Percent)
            {
                _i++;
                pct = true;
            }
            return (v, pct);
        }

        private decimal ParseNumber()
        {
            int start = _i;
            while (_i < _s.Length && (ExpressionEditor.IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
            string tok = _s[start.._i];
            if (tok == ".") return 0m;
            if (tok.IndexOf('.') != tok.LastIndexOf('.')) throw new CalcException("Invalid number");
            return decimal.Parse(tok, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }

        private TimeValue ParsePrimary()
        {
            char c = Peek;
            if (c == '(')
            {
                _i++;
                var v = ParseExpression();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return v;
            }
            if (ExpressionEditor.IsDigit(c) || c == '.' || c == Colon)
            {
                int start = _i;
                while (_i < _s.Length && (ExpressionEditor.IsDigit(_s[_i]) || _s[_i] == '.' || _s[_i] == Colon)) _i++;
                string tok = _s[start.._i];
                if (tok.IndexOf(Colon) >= 0) return new TimeValue(ParseLiteral(tok), 1);
                _i = start;
                return new TimeValue(ParseNumber(), 0);
            }
            if (c == '\0') throw new CalcException("Incomplete expression");
            throw new CalcException("Invalid expression");
        }
    }
}
