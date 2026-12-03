using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace MultiScreenCalc.Core;

public enum ShiftKind
{
    Arithmetic,
    Logical,
    Rotate,
}

/// <summary>
/// Integer arithmetic for Programmer mode, like the Windows Calculator: every result is wrapped to the word size
/// (8/16/32/64 bits, two's complement), division truncates, and there are bitwise operators.
///
/// Numbers in expressions are always stored in decimal (so changing the display base never changes a calculation).
/// Operator symbols: ∧ AND, ∨ OR, ⊕ XOR, ⊼ NAND, ⊽ NOR, « shift left, » shift right, ⨸ mod, and the function not(…).
/// Precedence (high → low): unary − / not, × ÷ mod, + −, shifts, AND/NAND, XOR, OR/NOR.
/// </summary>
public static class ProgrammerEngine
{
    public const char And = '∧';
    public const char Or = '∨';
    public const char Xor = '⊕';
    public const char Nand = '⊼';
    public const char Nor = '⊽';
    public const char ShiftLeft = '«';
    public const char ShiftRight = '»';
    public const string Operators = "∧∨⊕⊼⊽«»";
    private const string IntegerSymbols = "0123456789()+−×÷⨸∧∨⊕⊼⊽«»not";

    /// <summary>True if the expression uses bitwise operators (so it must be evaluated as integers).</summary>
    public static bool UsesProgrammerSyntax(string e) =>
        e.IndexOfAny(Operators.ToCharArray()) >= 0 || e.Contains("not(", StringComparison.Ordinal);

    /// <summary>True if the expression contains only things the integer evaluator understands.</summary>
    public static bool IsIntegerExpression(string e)
    {
        foreach (char c in e) if (IntegerSymbols.IndexOf(c) < 0) return false;
        return true;
    }

    public static BigInteger Mask(int bits) => (BigInteger.One << bits) - 1;

    /// <summary>Wraps to a signed two's-complement value of the given width.</summary>
    public static BigInteger Wrap(BigInteger v, int bits)
    {
        var m = BigInteger.One << bits;
        v &= m - 1;
        if (v >= m >> 1) v -= m;
        return v;
    }

    /// <summary>The bit pattern as an unsigned number (−1 in 8 bits → 255).</summary>
    public static BigInteger Unsigned(BigInteger v, int bits) => v & Mask(bits);

    public static BigInteger Evaluate(string expr, int bits, ShiftKind shift) => new Parser(expr, bits, shift).Run();

    /// <summary>
    /// Formats a value in a base. Decimal is signed; hex/octal/binary show the two's-complement bit pattern.
    /// With grouping, hex and binary are grouped by 4 digits, octal by 3, decimal by the culture's separator.
    /// </summary>
    public static string Format(BigInteger value, int @base, int bits, bool grouping)
    {
        value = Wrap(value, bits);
        if (@base == 10)
        {
            string s = value.ToString(grouping ? "N0" : "D", CultureInfo.CurrentCulture);
            return s;
        }
        string digits = ToBase(Unsigned(value, bits), @base);
        if (!grouping) return digits;
        int group = @base == 8 ? 3 : 4;
        var sb = new StringBuilder();
        int lead = digits.Length % group;
        if (lead > 0) sb.Append(digits, 0, lead);
        for (int i = lead; i < digits.Length; i += group)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(digits, i, group);
        }
        return sb.ToString();
    }

    /// <summary>Non-negative number → digits in base 2, 8, 10 or 16 (uppercase).</summary>
    public static string ToBase(BigInteger value, int @base)
    {
        if (value.IsZero) return "0";
        if (value.Sign < 0) throw new ArgumentOutOfRangeException(nameof(value));
        var sb = new StringBuilder();
        while (!value.IsZero)
        {
            int d = (int)(value % @base);
            sb.Insert(0, (char)(d < 10 ? '0' + d : 'A' + d - 10));
            value /= @base;
        }
        return sb.ToString();
    }

    private sealed class Parser
    {
        private readonly string _s;
        private readonly int _bits;
        private readonly ShiftKind _shift;
        private int _i;

        public Parser(string s, int bits, ShiftKind shift)
        {
            _s = s;
            _bits = bits;
            _shift = shift;
        }

        private char Peek => _i < _s.Length ? _s[_i] : '\0';
        private BigInteger W(BigInteger v) => Wrap(v, _bits);

        public BigInteger Run()
        {
            if (_s.Length == 0) return BigInteger.Zero;
            var v = ParseOr();
            if (_i < _s.Length) throw new CalcException("Invalid expression");
            return v;
        }

        private BigInteger ParseOr()
        {
            var acc = ParseXor();
            while (Peek == Or || Peek == Nor)
            {
                char op = _s[_i++];
                var r = ParseXor();
                acc = op == Or ? W(acc | r) : W(~(acc | r));
            }
            return acc;
        }

        private BigInteger ParseXor()
        {
            var acc = ParseAnd();
            while (Peek == Xor)
            {
                _i++;
                acc = W(acc ^ ParseAnd());
            }
            return acc;
        }

        private BigInteger ParseAnd()
        {
            var acc = ParseShift();
            while (Peek == And || Peek == Nand)
            {
                char op = _s[_i++];
                var r = ParseShift();
                acc = op == And ? W(acc & r) : W(~(acc & r));
            }
            return acc;
        }

        private BigInteger ParseShift()
        {
            var acc = ParseAdditive();
            while (Peek == ShiftLeft || Peek == ShiftRight)
            {
                char op = _s[_i++];
                var n = ParseAdditive();
                acc = Shift(acc, n, op == ShiftLeft);
            }
            return acc;
        }

        private BigInteger ParseAdditive()
        {
            var acc = ParseMultiplicative();
            while (Peek == '+' || Peek == '−')
            {
                char op = _s[_i++];
                var r = ParseMultiplicative();
                acc = W(op == '+' ? acc + r : acc - r);
            }
            return acc;
        }

        private BigInteger ParseMultiplicative()
        {
            var acc = ParseUnary();
            while (Peek == '×' || Peek == '÷' || Peek == '⨸' || Peek == '(')
            {
                char op = Peek;
                if (op != '(') _i++;
                else op = '×'; // 2(3)
                var r = ParseUnary();
                if (op == '×') acc = W(acc * r);
                else
                {
                    if (r.IsZero) throw new DivideByZeroException();
                    acc = W(op == '÷' ? BigInteger.Divide(acc, r) : BigInteger.Remainder(acc, r));
                }
            }
            return acc;
        }

        private BigInteger ParseUnary()
        {
            if (Peek == '−') { _i++; return W(-ParseUnary()); }
            if (Peek == '+') { _i++; return ParseUnary(); }
            return ParsePrimary();
        }

        private BigInteger ParsePrimary()
        {
            char c = Peek;
            if (c == '(')
            {
                _i++;
                var v = ParseOr();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return v;
            }
            if (string.CompareOrdinal(_s, _i, "not(", 0, 4) == 0)
            {
                _i += 4;
                var v = ParseOr();
                if (Peek == ')') _i++;
                else if (_i < _s.Length) throw new CalcException("Invalid expression");
                return W(~v);
            }
            if (c >= '0' && c <= '9')
            {
                int start = _i;
                while (_i < _s.Length && _s[_i] >= '0' && _s[_i] <= '9') _i++;
                return W(BigInteger.Parse(_s.AsSpan(start, _i - start), CultureInfo.InvariantCulture));
            }
            if (c == '\0') throw new CalcException("Incomplete expression");
            throw new CalcException("Invalid expression");
        }

        private BigInteger Shift(BigInteger a, BigInteger amount, bool left)
        {
            if (amount.Sign < 0) throw new CalcException("Invalid input");
            int n = amount > 4096 ? 4096 : (int)amount;
            var u = Unsigned(a, _bits);
            switch (_shift)
            {
                case ShiftKind.Rotate:
                    n %= _bits;
                    if (n == 0) return a;
                    var rotated = left ? (u << n) | (u >> (_bits - n)) : (u >> n) | (u << (_bits - n));
                    return W(rotated);
                case ShiftKind.Logical:
                    return left ? W(u << n) : W(u >> n);
                default: // arithmetic: right shifts keep the sign
                    return left ? W(a << n) : W(n >= _bits ? (a.Sign < 0 ? BigInteger.MinusOne : BigInteger.Zero) : a >> n);
            }
        }
    }
}
