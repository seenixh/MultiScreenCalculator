using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace MultiScreenCalc.Core;

public sealed class CalcException : Exception
{
    public CalcException(string message) : base(message) { }
}

public enum AngleMode
{
    Deg,
    Rad,
    Grad,
}

/// <summary>
/// The result of evaluating an expression. <see cref="Exact"/> is set for normal (decimal) results; results too
/// large or small for decimal fall back to floating point and only have <see cref="Approx"/>.
/// </summary>
/// <para><see cref="Duration"/>: the value is a time in seconds (time calculations).</para>
public readonly record struct CalcResult(decimal? Exact, double Approx, string? Error, bool Duration = false)
{
    public bool Ok => Error == null;
    public bool IsWide => Error == null && Exact == null;
}

/// <summary>
/// Parses and evaluates calculator expressions.
/// Everyday arithmetic uses decimal (so 0.1 + 0.2 is exactly 0.3); if a result doesn't fit in decimal the whole
/// expression is re-evaluated in floating point. Scientific functions are computed in floating point and rounded
/// to 15 significant digits, so sin(30°) is exactly 0.5.
///
/// Internal symbols: + − × ÷ ( ) % ² ³ ! √ ∛ ^ (power) ʸ (y-th root) ⨸ (mod) ℓ (log base) π ℯ, and lowercase
/// function names followed by "(", e.g. sin( asin( sinh( log( ln( abs( floor( ceil(.
/// Percent follows the usual calculator rule: "a + b%" adds b percent of a; elsewhere b% means b/100.
/// </summary>
public static class CalcEngine
{
    public const char Plus = '+';
    public const char Minus = '−';
    public const char Times = '×';
    public const char Divide = '÷';
    public const char Root = '√';
    public const char CubeRoot = '∛';
    public const char Squared = '²';
    public const char Cubed = '³';
    public const char Factorial = '!';
    public const char Percent = '%';
    public const char Power = '^';
    public const char YRoot = 'ʸ';
    public const char Mod = '⨸';
    public const char LogBase = 'ℓ';
    public const char Pi = 'π';
    public const char Euler = 'ℯ';
    /// <summary>The variable x in a function to graph (shown as "x").</summary>
    public const char VarX = 'ｘ';

    /// <summary>Angle unit for trigonometry (set from the app's settings).</summary>
    public static AngleMode Angle { get; set; } = AngleMode.Deg;

    /// <summary>Programmer mode: integer results wrapped to <see cref="WordBits"/>.</summary>
    public static bool Programmer { get; set; }
    public static int WordBits { get; set; } = 64;
    public static ShiftKind Shift { get; set; } = ShiftKind.Arithmetic;

    /// <summary>Time mode: plain numbers are times in this many seconds per unit, and results are durations.</summary>
    public static bool Time { get; set; }
    public static decimal TimeUnitSeconds { get; set; } = 60m;

    public static readonly HashSet<string> Functions = new(StringComparer.Ordinal)
    {
        "sin", "cos", "tan", "sec", "csc", "cot",
        "asin", "acos", "atan", "asec", "acsc", "acot",
        "sinh", "cosh", "tanh", "sech", "csch", "coth",
        "asinh", "acosh", "atanh", "asech", "acsch", "acoth",
        "log", "ln", "abs", "floor", "ceil",
    };

    private const string TrailingIncomplete = "+−×÷√∛(^ʸ⨸ℓ" + ProgrammerEngine.Operators;

    private static bool IsDigit(char c) => c >= '0' && c <= '9';
    private static bool IsLetter(char c) => c >= 'a' && c <= 'z';

    /// <summary>Removes dangling operators and closes open parentheses so a half-typed expression can be previewed.</summary>
    public static string PrepareForEval(string expr)
    {
        if (string.IsNullOrEmpty(expr)) return "";
        string s = expr;
        while (s.Length > 0 && (TrailingIncomplete.IndexOf(s[^1]) >= 0 || IsLetter(s[^1]))) s = s[..^1];
        if (s.EndsWith(TimeEngine.Colon)) s += "00"; // "1:" reads as 1:00 while typing
        int depth = 0;
        foreach (char c in s)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
        }
        if (depth > 0) s += new string(')', depth);
        return s;
    }

    public static CalcResult Evaluate(string expr, AngleMode? angle = null)
    {
        if (string.IsNullOrEmpty(expr)) return new(0m, 0, null, Time);
        if (Programmer || ProgrammerEngine.UsesProgrammerSyntax(expr)) return EvaluateProgrammer(expr, angle);
        if (Time || TimeEngine.UsesTimeSyntax(expr)) return EvaluateTime(expr, angle);
        return EvaluateNormal(expr, angle);
    }

    /// <summary>
    /// Time calculations: clock-notation times and units go through <see cref="TimeEngine"/>. In Time mode a
    /// calculation with only plain numbers is a time in the input unit (90 with minutes selected is 1:30:00).
    /// </summary>
    private static CalcResult EvaluateTime(string expr, AngleMode? angle)
    {
        if (!TimeEngine.UsesTimeSyntax(expr))
        {
            var r = EvaluateNormal(expr, angle);
            if (!r.Ok) return r;
            try
            {
                return r.Exact is decimal d
                    ? new(d * TimeUnitSeconds, (double)(d * TimeUnitSeconds), null, true)
                    : new(null, r.Approx * (double)TimeUnitSeconds, null, true);
            }
            catch (OverflowException) { return new(null, 0, "Overflow"); }
        }
        try
        {
            var (value, duration) = TimeEngine.Evaluate(expr, TimeUnitSeconds);
            return new(value, (double)value, null, duration);
        }
        catch (DivideByZeroException) { return new(null, 0, "Cannot divide by zero"); }
        catch (CalcException ex) { return new(null, 0, ex.Message); }
        catch (OverflowException) { return new(null, 0, "Overflow"); }
    }

    /// <summary>True if the expression is a function of x to graph.</summary>
    public static bool IsFunction(string expr) => expr.IndexOf(VarX) >= 0;

    /// <summary>
    /// Checks that a function of x can be graphed; returns null if it can, or the reason it can't.
    /// Values outside the function's domain (√x for x &lt; 0) are fine; they just aren't drawn.
    /// </summary>
    public static string? CheckFunction(string expr, AngleMode angle)
    {
        if (expr.Length == 0) return "Incomplete expression";
        if (ProgrammerEngine.UsesProgrammerSyntax(expr) || TimeEngine.UsesTimeSyntax(expr)) return "Can't graph this";
        try
        {
            new Parser<double>(expr, angle, 0.5, lenient: true).Run();
            return null;
        }
        catch (CalcException ex) { return ex.Message; }
        catch (Exception) { return "Can't graph this"; }
    }

    /// <summary>
    /// Evaluates a function of x for graphing. Never throws: points where the function isn't defined (or the
    /// expression is invalid) give NaN, so they are simply left out of the graph.
    /// </summary>
    public static double EvaluateAt(string expr, double x, AngleMode angle)
    {
        try { return new Parser<double>(expr, angle, x, lenient: true).Run(); }
        catch (Exception) { return double.NaN; }
    }

    /// <summary>
    /// Integer evaluation for Programmer mode. Expressions with decimals or scientific functions (e.g. typed in
    /// another mode) are evaluated normally first, then truncated and wrapped to the word size.
    /// </summary>
    private static CalcResult EvaluateProgrammer(string expr, AngleMode? angle)
    {
        try
        {
            System.Numerics.BigInteger value;
            if (ProgrammerEngine.IsIntegerExpression(expr))
            {
                value = ProgrammerEngine.Evaluate(expr, WordBits, Shift);
            }
            else
            {
                var r = TimeEngine.UsesTimeSyntax(expr) ? EvaluateTime(expr, angle) : EvaluateNormal(expr, angle);
                if (!r.Ok) return r;
                value = r.Exact is decimal d
                    ? new System.Numerics.BigInteger(Math.Truncate(d))
                    : new System.Numerics.BigInteger(Math.Truncate(r.Approx));
                value = ProgrammerEngine.Wrap(value, WordBits);
            }
            return new((decimal)value, (double)value, null);
        }
        catch (DivideByZeroException) { return new(null, 0, "Cannot divide by zero"); }
        catch (CalcException ex) { return new(null, 0, ex.Message); }
        catch (OverflowException) { return new(null, 0, "Overflow"); }
    }

    private static CalcResult EvaluateNormal(string expr, AngleMode? angle)
    {
        var mode = angle ?? Angle;
        try
        {
            decimal v = new Parser<decimal>(expr, mode).Run();
            return new(v, (double)v, null);
        }
        catch (OverflowException) { /* too big for decimal: try floating point below */ }
        catch (DivideByZeroException) { return new(null, 0, "Cannot divide by zero"); }
        catch (CalcException ex) { return new(null, 0, ex.Message); }

        try
        {
            double d = new Parser<double>(expr, mode).Run();
            return double.IsFinite(d) ? new(null, d, null) : new(null, 0, "Overflow");
        }
        catch (OverflowException) { return new(null, 0, "Overflow"); }
        catch (DivideByZeroException) { return new(null, 0, "Cannot divide by zero"); }
        catch (CalcException ex) { return new(null, 0, ex.Message); }
    }

    /// <summary>Decimal-only evaluation (results that only fit in floating point count as "Overflow").</summary>
    public static bool TryEvaluate(string expr, out decimal value, out string? error)
    {
        var r = Evaluate(expr);
        value = r.Exact ?? 0m;
        error = r.Error ?? (r.Exact == null ? "Overflow" : null);
        return r.Exact.HasValue && r.Error == null;
    }

    /// <summary>Square root of a decimal, refined with Newton's method to full decimal precision.</summary>
    public static decimal Sqrt(decimal n)
    {
        if (n < 0) throw new CalcException("Invalid input");
        if (n == 0) return 0m;
        decimal x = (decimal)Math.Sqrt((double)n);
        if (x == 0) x = n;
        for (int k = 0; k < 8; k++)
        {
            decimal next = (x + n / x) / 2m;
            if (next == x) break;
            x = next;
        }
        return x;
    }

    /// <summary>Rounds a floating-point result to 15 significant digits and snaps tiny values to 0.</summary>
    private static double Clean(double r)
    {
        if (double.IsNaN(r) || double.IsInfinity(r)) return r;
        if (Math.Abs(r) < 1e-15) return 0;
        return double.Parse(r.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private sealed class Parser<T> where T : IFloatingPoint<T>
    {
        private static readonly T Hundred = T.CreateChecked(100);
        private static readonly T PiValue = typeof(T) == typeof(decimal) ? (T)(object)3.1415926535897932384626433833m : T.CreateChecked(Math.PI);
        private static readonly T EValue = typeof(T) == typeof(decimal) ? (T)(object)2.7182818284590452353602874714m : T.CreateChecked(Math.E);

        private readonly string _s;
        private readonly AngleMode _angle;
        private readonly T _x;
        private readonly bool _hasX;
        /// <summary>Graphing: values outside a function's domain become NaN instead of errors (only used with double).</summary>
        private readonly bool _lenient;
        private int _i;

        public Parser(string s, AngleMode angle, double? x = null, bool lenient = false)
        {
            _s = s;
            _angle = angle;
            _hasX = x.HasValue;
            _x = x is double xv ? T.CreateChecked(xv) : T.Zero;
            _lenient = lenient;
        }

        private char Peek => _i < _s.Length ? _s[_i] : '\0';

        public T Run()
        {
            T v = ParseExpression();
            if (_i < _s.Length) throw new CalcException("Invalid expression");
            return v;
        }

        private T Check(T v)
        {
            if (!T.IsFinite(v) && !_lenient) throw new OverflowException();
            return v;
        }

        /// <summary>A value outside the domain (√−1, log 0…): an error, or NaN while graphing.</summary>
        private T Invalid() => _lenient ? T.CreateChecked(double.NaN) : throw new CalcException("Invalid input");

        private T ParseExpression()
        {
            var (first, firstPct) = ParseTerm();
            T acc = firstPct ? first / Hundred : first;
            while (Peek == Plus || Peek == Minus)
            {
                char op = _s[_i++];
                var (rhs, pct) = ParseTerm();
                T r = pct ? acc * rhs / Hundred : rhs;
                acc = Check(op == Plus ? acc + r : acc - r);
            }
            return acc;
        }

        private bool AtTermContinuation()
        {
            char c = Peek;
            return c == Times || c == Divide || c == Mod || c == '(' || c == Root || c == CubeRoot
                   || c == Pi || c == Euler || c == VarX || IsDigit(c) || c == '.' || IsLetter(c);
        }

        private (T Value, bool Percent) ParseTerm()
        {
            var (f, pct) = ParseUnary();
            if (!AtTermContinuation()) return (f, pct);
            T acc = pct ? f / Hundred : f;
            while (AtTermContinuation())
            {
                char op = Peek;
                if (op == Times || op == Divide || op == Mod) _i++;
                else op = Times; // implicit multiplication, e.g. 2(3), 2π, 2√9
                var (g, gp) = ParseUnary();
                if (gp) g /= Hundred;
                if (op == Times) acc = Check(acc * g);
                else
                {
                    if (T.IsZero(g) && !_lenient) throw new DivideByZeroException();
                    acc = Check(op == Divide ? acc / g : acc % g);
                }
            }
            return (acc, false);
        }

        private (T Value, bool Percent) ParseUnary()
        {
            if (Peek == Minus)
            {
                _i++;
                var (v, p) = ParseUnary();
                return (-v, p);
            }
            if (Peek == Plus)
            {
                _i++;
                return ParseUnary();
            }
            return ParsePower();
        }

        /// <summary>x^y, x yroot y, x log-base y. Right-associative and tighter than unary minus (−2^2 = −4).</summary>
        private (T Value, bool Percent) ParsePower()
        {
            var (v, pct) = ParsePostfix();
            if (Peek != Power && Peek != YRoot && Peek != LogBase) return (v, pct);
            if (pct) v /= Hundred;
            char op = _s[_i++];
            var (rhs, rp) = ParseUnary();
            if (rp) rhs /= Hundred;
            T result = op == Power ? Pow(v, rhs) : op == YRoot ? NthRoot(v, rhs) : Log(v, rhs);
            return (result, false);
        }

        private (T Value, bool Percent) ParsePostfix()
        {
            T v = ParsePrimary();
            bool pct = false;
            while (Peek == Squared || Peek == Cubed || Peek == Factorial || Peek == Percent)
            {
                if (pct) { v /= Hundred; pct = false; }
                char c = _s[_i++];
                if (c == Squared) v = Check(v * v);
                else if (c == Cubed) v = Check(v * v * v);
                else if (c == Factorial) v = Fact(v);
                else pct = true;
            }
            return (v, pct);
        }

        private T ParsePrimary()
        {
            char c = Peek;
            if (c == '(')
            {
                _i++;
                T v = ParseExpression();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return v;
            }
            if (c == Root || c == CubeRoot)
            {
                _i++;
                var (v, p) = ParsePostfix();
                if (p) v /= Hundred;
                return c == Root ? SquareRoot(v) : FromDouble(Math.Cbrt(D(v)));
            }
            if (c == Pi) { _i++; return PiValue; }
            if (c == Euler) { _i++; return EValue; }
            if (c == VarX)
            {
                _i++;
                if (!_hasX) throw new CalcException("Graph it in Graphing mode");
                return _x;
            }
            if (IsLetter(c))
            {
                int start = _i;
                while (_i < _s.Length && IsLetter(_s[_i])) _i++;
                string name = _s[start.._i];
                if (!Functions.Contains(name) || Peek != '(') throw new CalcException("Invalid expression");
                _i++;
                T arg = ParseExpression();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return Apply(name, arg);
            }
            if (IsDigit(c) || c == '.')
            {
                int start = _i;
                while (_i < _s.Length && (IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
                string tok = _s[start.._i];
                if (tok == ".") return T.Zero;
                if (tok.IndexOf('.') != tok.LastIndexOf('.')) throw new CalcException("Invalid number");
                return T.Parse(tok, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture); // decimal overflow → float retry
            }
            if (c == '\0') throw new CalcException("Incomplete expression");
            throw new CalcException("Invalid expression");
        }

        // ----- math helpers -----

        private static double D(T v) => double.CreateChecked(v);

        private T FromDouble(double d)
        {
            if (_lenient) return T.CreateChecked(d); // graphing: NaN and ±∞ are simply not drawn
            if (double.IsNaN(d)) throw new CalcException("Invalid input");
            if (double.IsInfinity(d)) throw new OverflowException();
            return T.CreateChecked(Clean(d));
        }

        private T SquareRoot(T v)
        {
            if (T.IsNegative(v)) return Invalid();
            if (typeof(T) == typeof(decimal)) return (T)(object)CalcEngine.Sqrt((decimal)(object)v);
            return FromDouble(Math.Sqrt(D(v)));
        }

        private T Pow(T x, T y)
        {
            // Whole-number exponents are computed exactly by repeated squaring.
            if (T.IsInteger(y) && T.Abs(y) <= T.CreateChecked(4096))
            {
                int n = int.CreateChecked(y);
                if (n == 0) return T.One;
                if (T.IsZero(x) && n < 0) return _lenient ? Invalid() : throw new DivideByZeroException();
                T result = T.One, b = x;
                int k = Math.Abs(n);
                while (k > 0)
                {
                    if ((k & 1) == 1) result = Check(result * b);
                    k >>= 1;
                    if (k > 0) b = Check(b * b);
                }
                return n < 0 ? Check(T.One / result) : result;
            }
            if (T.IsNegative(x)) return Invalid();
            return FromDouble(Math.Pow(D(x), D(y)));
        }

        /// <summary>The y-th root of x (odd roots of negative numbers are allowed).</summary>
        private T NthRoot(T x, T y)
        {
            if (T.IsZero(y)) return Invalid();
            double dx = D(x), dy = D(y);
            if (dx < 0)
            {
                if (T.IsInteger(y) && T.IsOddInteger(y)) return FromDouble(-Math.Pow(-dx, 1 / dy));
                return Invalid();
            }
            return FromDouble(Math.Pow(dx, 1 / dy));
        }

        /// <summary>Logarithm of x to base b.</summary>
        private T Log(T x, T b)
        {
            double dx = D(x), db = D(b);
            if (dx <= 0 || db <= 0 || db == 1) return Invalid();
            return FromDouble(Math.Log(dx) / Math.Log(db));
        }

        private T Fact(T v)
        {
            if (!T.IsInteger(v) || T.IsNegative(v)) return Invalid();
            if (v > T.CreateChecked(3000)) return _lenient ? Invalid() : throw new OverflowException();
            int n = int.CreateChecked(v);
            T result = T.One;
            for (int i = 2; i <= n; i++) result = Check(result * T.CreateChecked(i));
            return result;
        }

        private T Apply(string name, T x)
        {
            switch (name)
            {
                case "abs": return T.Abs(x);
                case "floor": return T.Floor(x);
                case "ceil": return T.Ceiling(x);
                case "log":
                case "ln":
                    if (!T.IsPositive(x) || T.IsZero(x)) return Invalid();
                    return FromDouble(name == "log" ? Math.Log10(D(x)) : Math.Log(D(x)));
            }
            double a = D(x);
            double r = name switch
            {
                "sin" => Trig(a, 0),
                "cos" => Trig(a, 1),
                "tan" => Trig(a, 2),
                "sec" => Reciprocal(Trig(a, 1)),
                "csc" => Reciprocal(Trig(a, 0)),
                "cot" => Reciprocal(Trig(a, 2)),
                "asin" => FromRadians(Math.Asin(a)),
                "acos" => FromRadians(Math.Acos(a)),
                "atan" => FromRadians(Math.Atan(a)),
                "asec" => FromRadians(Math.Acos(Reciprocal(a))),
                "acsc" => FromRadians(Math.Asin(Reciprocal(a))),
                "acot" => FromRadians(Math.Atan(Reciprocal(a))),
                "sinh" => Math.Sinh(a),
                "cosh" => Math.Cosh(a),
                "tanh" => Math.Tanh(a),
                "sech" => 1 / Math.Cosh(a),
                "csch" => Reciprocal(Math.Sinh(a)),
                "coth" => Reciprocal(Math.Tanh(a)),
                "asinh" => Math.Asinh(a),
                "acosh" => Math.Acosh(a),
                "atanh" => Math.Atanh(a),
                "asech" => Math.Acosh(Reciprocal(a)),
                "acsch" => Math.Asinh(Reciprocal(a)),
                "acoth" => Math.Atanh(Reciprocal(a)),
                _ => throw new CalcException("Invalid expression"),
            };
            return FromDouble(r);
        }

        private double Reciprocal(double d)
        {
            if (d == 0) return _lenient ? double.NaN : throw new CalcException("Invalid input");
            return 1 / d;
        }

        private double FromRadians(double r) => _angle switch
        {
            AngleMode.Deg => r * 180 / Math.PI,
            AngleMode.Grad => r * 200 / Math.PI,
            _ => r,
        };

        /// <summary>sin (0), cos (1) or tan (2); exact at multiples of 90° so cos(90°) is 0 and tan(90°) is invalid.</summary>
        private double Trig(double a, int kind)
        {
            double degrees = _angle switch { AngleMode.Deg => a, AngleMode.Grad => a * 0.9, _ => double.NaN };
            if (!double.IsNaN(degrees) && Math.Abs(degrees / 90 - Math.Round(degrees / 90)) < 1e-12)
            {
                long q = (long)Math.Round(degrees / 90);
                int k = (int)(((q % 4) + 4) % 4);
                return kind switch
                {
                    0 => new[] { 0, 1, 0, -1 }[k],
                    1 => new[] { 1, 0, -1, 0 }[k],
                    _ => k % 2 == 0 ? 0 : _lenient ? double.NaN : throw new CalcException("Invalid input"),
                };
            }
            double rad = _angle switch { AngleMode.Deg => a * Math.PI / 180, AngleMode.Grad => a * Math.PI / 200, _ => a };
            double r = kind switch { 0 => Math.Sin(rad), 1 => Math.Cos(rad), _ => Math.Tan(rad) };
            if (kind == 2 && Math.Abs(r) > 1e15) return _lenient ? double.NaN : throw new CalcException("Invalid input");
            return r;
        }
    }
}
