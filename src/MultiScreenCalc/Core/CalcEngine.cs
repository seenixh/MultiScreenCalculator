using System;
using System.Globalization;

namespace MultiScreenCalc.Core;

public sealed class CalcException : Exception
{
    public CalcException(string message) : base(message) { }
}

/// <summary>
/// Parses and evaluates calculator expressions with decimal arithmetic (so 0.1 + 0.2 is exactly 0.3).
/// Supported: + − × ÷, parentheses, unary minus, postfix % and ², prefix √, implicit multiplication.
/// Percent follows the usual calculator rule: "a + b%" adds b percent of a; elsewhere b% means b/100.
/// </summary>
public static class CalcEngine
{
    public const char Plus = '+';
    public const char Minus = '−';
    public const char Times = '×';
    public const char Divide = '÷';
    public const char Root = '√';
    public const char Squared = '²';
    public const char Percent = '%';

    private const string TrailingIncomplete = "+−×÷√(";

    /// <summary>Removes dangling operators and closes open parentheses so a half-typed expression can be previewed.</summary>
    public static string PrepareForEval(string expr)
    {
        if (string.IsNullOrEmpty(expr)) return "";
        string s = expr;
        while (s.Length > 0 && TrailingIncomplete.IndexOf(s[^1]) >= 0) s = s[..^1];
        int depth = 0;
        foreach (char c in s)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
        }
        if (depth > 0) s += new string(')', depth);
        return s;
    }

    public static bool TryEvaluate(string expr, out decimal value, out string? error)
    {
        value = 0m;
        error = null;
        if (string.IsNullOrEmpty(expr)) return true;
        try
        {
            value = new Parser(expr).Run();
            return true;
        }
        catch (DivideByZeroException) { error = "Cannot divide by zero"; }
        catch (OverflowException) { error = "Overflow"; }
        catch (CalcException ex) { error = ex.Message; }
        return false;
    }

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

    private static bool IsDigit(char c) => c >= '0' && c <= '9';

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;

        public Parser(string s) { _s = s; }

        private char Peek => _i < _s.Length ? _s[_i] : '\0';

        public decimal Run()
        {
            decimal v = ParseExpression();
            if (_i < _s.Length) throw new CalcException("Invalid expression");
            return v;
        }

        private decimal ParseExpression()
        {
            var (first, firstPct) = ParseTerm();
            decimal acc = firstPct ? first / 100m : first;
            while (Peek == Plus || Peek == Minus)
            {
                char op = _s[_i++];
                var (rhs, pct) = ParseTerm();
                decimal r = pct ? acc * rhs / 100m : rhs;
                acc = op == Plus ? acc + r : acc - r;
            }
            return acc;
        }

        private bool AtTermContinuation()
        {
            char c = Peek;
            return c == Times || c == Divide || c == '(' || c == Root || IsDigit(c) || c == '.';
        }

        private (decimal Value, bool Percent) ParseTerm()
        {
            var (f, pct) = ParseUnary();
            if (!AtTermContinuation()) return (f, pct);
            decimal acc = pct ? f / 100m : f;
            while (AtTermContinuation())
            {
                char op = Peek;
                if (op == Times || op == Divide) _i++;
                else op = Times; // implicit multiplication, e.g. 2(3) or 2√9
                var (g, gp) = ParseUnary();
                if (gp) g /= 100m;
                if (op == Times) acc *= g;
                else
                {
                    if (g == 0m) throw new DivideByZeroException();
                    acc /= g;
                }
            }
            return (acc, false);
        }

        private (decimal Value, bool Percent) ParseUnary()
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
            return ParsePostfix();
        }

        private (decimal Value, bool Percent) ParsePostfix()
        {
            decimal v = ParsePrimary();
            bool pct = false;
            while (Peek == Squared || Peek == Percent)
            {
                if (pct) { v /= 100m; pct = false; }
                if (_s[_i] == Squared) v *= v;
                else pct = true;
                _i++;
            }
            return (v, pct);
        }

        private decimal ParsePrimary()
        {
            char c = Peek;
            if (c == '(')
            {
                _i++;
                decimal v = ParseExpression();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return v;
            }
            if (c == Root)
            {
                _i++;
                var (v, p) = ParsePostfix();
                if (p) v /= 100m;
                if (v < 0) throw new CalcException("Invalid input");
                return Sqrt(v);
            }
            if (IsDigit(c) || c == '.')
            {
                int start = _i;
                while (_i < _s.Length && (IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
                string tok = _s[start.._i];
                if (tok == ".") return 0m;
                if (!decimal.TryParse(tok, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal d))
                    throw new CalcException(tok.IndexOf('.') != tok.LastIndexOf('.') ? "Invalid number" : "Number too large");
                return d;
            }
            if (c == '\0') throw new CalcException("Incomplete expression");
            throw new CalcException("Invalid expression");
        }
    }
}
