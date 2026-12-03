using System;
using System.Globalization;
using System.Text;

namespace MultiScreenCalc.Core;

public static class NumberFormatter
{
    private static NumberFormatInfo Nfi => CultureInfo.CurrentCulture.NumberFormat;

    /// <summary>Formats a result. decimals = -1 means automatic (up to 12 places, trailing zeros trimmed).</summary>
    public static string FormatResult(decimal v, int decimals, bool grouping)
    {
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

    /// <summary>Formats a value as expression characters, e.g. "−1250.5".</summary>
    public static string ToPlain(decimal v, int maxDecimals = 12)
    {
        decimal r = Math.Round(v, maxDecimals, MidpointRounding.AwayFromZero);
        if (r == 0m) return "0";
        string s = r.ToString("0.############################", CultureInfo.InvariantCulture);
        if (s.StartsWith('-')) s = CalcEngine.Minus + s[1..];
        return s;
    }

    /// <summary>Formats an internal expression for display (culture decimal point, optional digit grouping).</summary>
    public static string FormatExpression(string expr, bool grouping)
    {
        if (string.IsNullOrEmpty(expr)) return "";
        var nfi = Nfi;
        var sb = new StringBuilder(expr.Length + 8);
        int i = 0;
        while (i < expr.Length)
        {
            char c = expr[i];
            if (ExpressionEditor.IsDigitOrDot(c))
            {
                int start = i;
                while (i < expr.Length && ExpressionEditor.IsDigitOrDot(expr[i])) i++;
                string num = expr[start..i];
                int dot = num.IndexOf('.');
                string ip = dot >= 0 ? num[..dot] : num;
                if (grouping && ip.Length > 3) ip = Group(ip, nfi.NumberGroupSeparator);
                sb.Append(ip);
                if (dot >= 0) sb.Append(nfi.NumberDecimalSeparator).Append(num[(dot + 1)..]);
            }
            else
            {
                sb.Append(c);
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
