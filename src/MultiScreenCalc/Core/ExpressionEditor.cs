using System.Globalization;
using System.Text;

namespace MultiScreenCalc.Core;

/// <summary>
/// Pure functions that edit an expression string the way calculator keys do.
/// Expressions use '.' as decimal point and the symbols + − × ÷ ( ) % ² √ internally.
/// </summary>
public static class ExpressionEditor
{
    public const int MaxDigits = 20;
    private const string AllowedChars = "0123456789.+−×÷()%²√";

    public static bool IsDigit(char c) => c >= '0' && c <= '9';
    public static bool IsDigitOrDot(char c) => IsDigit(c) || c == '.';
    public static bool IsOperator(char c) => c == '+' || c == '−' || c == '×' || c == '÷';
    public static bool IsPostfix(char c) => c == '%' || c == '²';

    public static bool EndsWithOperand(string e) =>
        e.Length > 0 && (IsDigitOrDot(e[^1]) || e[^1] == ')' || IsPostfix(e[^1]));

    private static bool EndsWithClosedOperand(string e) =>
        e.Length > 0 && (e[^1] == ')' || IsPostfix(e[^1]));

    /// <summary>Start index of the trailing run of digits/dots, or -1.</summary>
    public static int CurrentNumberStart(string e)
    {
        int i = e.Length;
        while (i > 0 && IsDigitOrDot(e[i - 1])) i--;
        return i == e.Length ? -1 : i;
    }

    /// <summary>
    /// Start index of the last complete operand (a number or a parenthesised group, with any
    /// leading √ and trailing % / ²), or -1 when the expression doesn't end with an operand.
    /// </summary>
    public static int LastOperandStart(string e)
    {
        int i = e.Length;
        if (i == 0) return -1;
        while (i > 0 && IsPostfix(e[i - 1])) i--;
        if (i == 0) return -1;
        char c = e[i - 1];
        if (c == ')')
        {
            int depth = 0;
            int j = i - 1;
            for (; j >= 0; j--)
            {
                if (e[j] == ')') depth++;
                else if (e[j] == '(')
                {
                    depth--;
                    if (depth == 0) break;
                }
            }
            if (j < 0) return -1;
            i = j;
        }
        else if (IsDigitOrDot(c))
        {
            while (i > 0 && IsDigitOrDot(e[i - 1])) i--;
        }
        else return -1;
        while (i > 0 && e[i - 1] == '√') i--;
        return i;
    }

    public static bool IsSingleGroup(string s)
    {
        if (s.Length < 2 || s[0] != '(' || s[^1] != ')') return false;
        int depth = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')')
            {
                depth--;
                if (depth == 0 && i != s.Length - 1) return false;
            }
        }
        return depth == 0;
    }

    private static bool IsPlainNumber(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (!IsDigitOrDot(c)) return false;
        return true;
    }

    private static bool IsUnaryMinusAt(string e, int k) =>
        k >= 0 && k < e.Length && e[k] == '−' && (k == 0 || "(+−×÷√".IndexOf(e[k - 1]) >= 0);

    /// <summary>Wraps the whole expression in parentheses unless it already is a single operand.</summary>
    public static string AsOperand(string e)
    {
        if (e.Length == 0) return e;
        return LastOperandStart(e) == 0 ? e : "(" + e + ")";
    }

    public static string AppendDigit(string e, char d)
    {
        if (EndsWithClosedOperand(e)) e += '×';
        int ns = CurrentNumberStart(e);
        if (ns >= 0)
        {
            string num = e[ns..];
            if (num == "0") return e[..ns] + d;
            int digits = 0;
            foreach (char c in num) if (IsDigit(c)) digits++;
            if (digits >= MaxDigits) return e;
        }
        return e + d;
    }

    public static string AppendDecimal(string e)
    {
        if (EndsWithClosedOperand(e)) e += '×';
        int ns = CurrentNumberStart(e);
        if (ns >= 0) return e[ns..].Contains('.') ? e : e + '.';
        return e + "0.";
    }

    public static string AppendOperator(string e, char op)
    {
        if (e.Length == 0) return op == '−' ? "−" : "0" + op;
        char last = e[^1];
        if (IsOperator(last))
        {
            // "5×−" lets you multiply by a negative number.
            if (op == '−' && (last == '×' || last == '÷')) return e + op;
            string t = e;
            while (t.Length > 0 && IsOperator(t[^1])) t = t[..^1];
            if (t.Length == 0) return e;
            if (t[^1] == '(' || t[^1] == '√') return op == '−' && t[^1] == '(' ? t + '−' : t;
            return t + op;
        }
        if (last == '(') return op == '−' ? e + '−' : e;
        if (last == '√') return e;
        return e + op;
    }

    public static string OpenParen(string e) => EndsWithOperand(e) ? e + "×(" : e + "(";

    public static string CloseParen(string e)
    {
        int open = 0;
        foreach (char c in e)
        {
            if (c == '(') open++;
            else if (c == ')') open--;
        }
        if (open <= 0 || !EndsWithOperand(e)) return e;
        return e + ")";
    }

    public static string Backspace(string e) => e.Length == 0 ? e : e[..^1];

    /// <summary>CE: removes the last operand (the number currently being entered).</summary>
    public static string ClearEntry(string e)
    {
        int s = LastOperandStart(e);
        return s < 0 ? e : e[..s];
    }

    public static string Percent(string e) =>
        EndsWithOperand(e) && e[^1] != '%' ? e + "%" : e;

    public static string Square(string e)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e;
        string op = e[s..];
        return e[..s] + (IsPlainNumber(op) || IsSingleGroup(op) ? op + "²" : "(" + op + ")²");
    }

    public static string SquareRoot(string e)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e.Length > 0 && e[^1] == '.' ? e : e + "√";
        string op = e[s..];
        return e[..s] + (IsPlainNumber(op) || IsSingleGroup(op) ? "√" + op : "√(" + op + ")");
    }

    public static string Reciprocal(string e)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e;
        return e[..s] + "(1÷" + e[s..] + ")";
    }

    /// <summary>±: toggles the sign of the last operand.</summary>
    public static string Negate(string e)
    {
        if (e.Length == 0) return "−";
        int s = LastOperandStart(e);
        if (s < 0)
        {
            int k = e.Length - 1;
            if (IsUnaryMinusAt(e, k)) return e[..k];
            char last = e[k];
            if (last == '(') return e + "−";
            if (IsOperator(last)) return e + "(−";
            return e;
        }
        string opnd = e[s..];
        if (opnd.StartsWith("(−") && IsSingleGroup(opnd)) return e[..s] + opnd[2..^1];
        if (s > 0 && IsUnaryMinusAt(e, s - 1)) return e[..(s - 1)] + opnd;
        return e[..s] + "(−" + opnd + ")";
    }

    /// <summary>Inserts a value as an operand (memory recall, another screen's result, the total…).</summary>
    public static string InsertValue(string e, decimal value)
    {
        string t = NumberFormatter.ToPlain(value);
        bool negative = t.StartsWith('−');
        if (e.Length == 0) return t;
        if (EndsWithOperand(e))
        {
            int ns = CurrentNumberStart(e);
            if (ns >= 0)
            {
                string before = e[..ns];
                return before + (negative && before.Length > 0 ? "(" + t + ")" : t);
            }
            return e + "×" + (negative ? "(" + t + ")" : t);
        }
        return e + (negative ? "(" + t + ")" : t);
    }

    /// <summary>Turns clipboard text such as "1,234.50 × 3" into expression characters.</summary>
    public static string SanitizePaste(string text, CultureInfo culture)
    {
        bool commaDecimal = culture.NumberFormat.NumberDecimalSeparator == ",";
        var sb = new StringBuilder();
        foreach (char ch in text)
        {
            switch (ch)
            {
                case >= '0' and <= '9': sb.Append(ch); break;
                case '.': if (!commaDecimal) sb.Append('.'); break;
                case ',': if (commaDecimal) sb.Append('.'); break;
                case '+': sb.Append('+'); break;
                case '-': case '−': case '–': sb.Append('−'); break;
                case '*': case '×': case 'x': case 'X': sb.Append('×'); break;
                case '/': case '÷': case ':': sb.Append('÷'); break;
                case '(': case ')': case '%': case '²': case '√': sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Keeps only valid expression characters (used when loading files).</summary>
    public static string Clean(string? e, int maxLength)
    {
        if (string.IsNullOrEmpty(e)) return "";
        var sb = new StringBuilder(e.Length);
        foreach (char c in e) if (AllowedChars.IndexOf(c) >= 0) sb.Append(c);
        return sb.Length > maxLength ? sb.ToString(0, maxLength) : sb.ToString();
    }
}
