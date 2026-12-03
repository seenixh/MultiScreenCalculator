using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MultiScreenCalc.Core;

public static class NumberFormatter
{
    private static NumberFormatInfo Nfi => CultureInfo.CurrentCulture.NumberFormat;

    private static readonly Dictionary<string, string> FunctionDisplayNames = new(StringComparer.Ordinal)
    {
        ["asin"] = "sin⁻¹", ["acos"] = "cos⁻¹", ["atan"] = "tan⁻¹",
        ["asec"] = "sec⁻¹", ["acsc"] = "csc⁻¹", ["acot"] = "cot⁻¹",
        ["asinh"] = "sinh⁻¹", ["acosh"] = "cosh⁻¹", ["atanh"] = "tanh⁻¹",
        ["asech"] = "sech⁻¹", ["acsch"] = "csch⁻¹", ["acoth"] = "coth⁻¹",
    };

    /// <summary>
    /// Formats a result. decimals = -1 means automatic (up to 12 places, trailing zeros trimmed).
    /// <paramref name="scientific"/> shows it in e-notation (the F-E option).
    /// </summary>
    public static string FormatResult(decimal v, int decimals, bool grouping, bool scientific = false)
    {
        if (scientific) return FormatScientific((double)v, decimals);
        var nfi = Nfi;
        if (decimals >= 0)
        {
            int d = Math.Min(decimals, 20);
            decimal r = Math.Round(v, d, MidpointRounding.AwayFromZero);
            if (r == 0m) r = 0m;
            return r.ToString((grouping ? "N" : "F") + d.ToString(CultureInfo.InvariantCulture), nfi);
        }
        decimal a = Math.Round(v, 12, MidpointRounding.AwayFromZero);
        if (a == 0m) a = 0m;
        return a.ToString(grouping ? "#,##0.############" : "0.############", nfi);
    }

    /// <summary>e-notation, e.g. 1.25e+3. Used for F-E and for results too large for normal display.</summary>
    public static string FormatScientific(double v, int decimals)
    {
        if (v == 0) return "0";
        string mantissa = decimals switch
        {
            < 0 => "0.##############",
            0 => "0",
            _ => "0." + new string('0', Math.Min(decimals, 14)),
        };
        return v.ToString(mantissa + "E+0", Nfi).Replace("E", "e");
    }

    /// <summary>Formats a value as expression characters, e.g. "−1250.5".</summary>
    public static string ToPlain(decimal v, int maxDecimals = 12)
    {
        decimal r = Math.Round(v, maxDecimals, MidpointRounding.AwayFromZero);
        if (r == 0m) return "0";
        string s = r.ToString("0.############################", CultureInfo.InvariantCulture);
        if (s.StartsWith('-')) s = CalcEngine.Minus + s[1..];
        return s;
    }

    /// <summary>
    /// Formats an internal expression for display (culture decimal point, digit grouping, readable symbols).
    /// In Programmer mode <paramref name="numberBase"/> shows whole numbers in hex, octal or binary.
    /// </summary>
    public static string FormatExpression(string expr, bool grouping, int numberBase = 10)
    {
        if (string.IsNullOrEmpty(expr)) return "";
        var nfi = Nfi;
        var sb = new StringBuilder(expr.Length + 8);
        int i = 0;
        while (i < expr.Length)
        {
            char c = expr[i];
            if (ExpressionEditor.IsNumberChar(c))
            {
                int start = i;
                while (i < expr.Length && ExpressionEditor.IsNumberChar(expr[i])) i++;
                string num = expr[start..i];
                if (num.Contains(TimeEngine.Colon))
                {
                    sb.Append(num.Replace(".", nfi.NumberDecimalSeparator)); // clock notation, e.g. 1:30:15.5
                    continue;
                }
                if (numberBase != 10 && !num.Contains('.'))
                {
                    sb.Append(ProgrammerEngine.ToBase(System.Numerics.BigInteger.Parse(num, CultureInfo.InvariantCulture), numberBase));
                    continue;
                }
                int dot = num.IndexOf('.');
                string ip = dot >= 0 ? num[..dot] : num;
                if (grouping && ip.Length > 3) ip = Group(ip, nfi.NumberGroupSeparator);
                sb.Append(ip);
                if (dot >= 0) sb.Append(nfi.NumberDecimalSeparator).Append(num[(dot + 1)..]);
            }
            else if (ExpressionEditor.IsLetter(c))
            {
                int start = i;
                while (i < expr.Length && ExpressionEditor.IsLetter(expr[i])) i++;
                string name = expr[start..i];
                sb.Append(name == "not" ? "NOT" : FunctionDisplayNames.TryGetValue(name, out var display) ? display : name);
            }
            else if (TimeEngine.IsUnit(c))
            {
                sb.Append(c switch
                {
                    TimeEngine.Hours => " h",
                    TimeEngine.Minutes => " min",
                    TimeEngine.Seconds => " s",
                    _ => " ms",
                });
                i++;
                if (i < expr.Length && ExpressionEditor.IsDigitOrDot(expr[i])) sb.Append(' '); // 1 h 30 min
            }
            else
            {
                sb.Append(c switch
                {
                    CalcEngine.VarX => "x",
                    CalcEngine.Euler => "e",
                    CalcEngine.YRoot => " yroot ",
                    CalcEngine.Mod => " mod ",
                    CalcEngine.LogBase => " log base ",
                    ProgrammerEngine.And => " AND ",
                    ProgrammerEngine.Or => " OR ",
                    ProgrammerEngine.Xor => " XOR ",
                    ProgrammerEngine.Nand => " NAND ",
                    ProgrammerEngine.Nor => " NOR ",
                    ProgrammerEngine.ShiftLeft => " Lsh ",
                    ProgrammerEngine.ShiftRight => " Rsh ",
                    _ => c.ToString(),
                });
                i++;
            }
        }
        return sb.ToString();
    }

    private static string Group(string digits, string sep)
    {
        var sb = new StringBuilder(digits.Length + digits.Length / 3);
        int lead = digits.Length % 3;
        if (lead > 0) sb.Append(digits, 0, lead);
        for (int i = lead; i < digits.Length; i += 3)
        {
            if (sb.Length > 0) sb.Append(sep);
            sb.Append(digits, i, 3);
        }
        return sb.ToString();
    }
}
