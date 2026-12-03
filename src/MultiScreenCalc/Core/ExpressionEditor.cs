using System.Globalization;
using System.Text;

namespace MultiScreenCalc.Core;

/// <summary>
/// Pure functions that edit an expression string the way calculator keys do.
/// Expressions use '.' as decimal point and the symbols described in <see cref="CalcEngine"/>.
/// </summary>
public static class ExpressionEditor
{
    public const int MaxDigits = 20;
    public const string BinaryOperators = "+−×÷^ʸ⨸ℓ" + ProgrammerEngine.Operators;
    private const string AllowedSymbols = "0123456789.:+−×÷()%²³!√∛^ʸ⨸ℓπℯｘ" + ProgrammerEngine.Operators + TimeEngine.Units;

    public static bool IsDigit(char c) => c >= '0' && c <= '9';
    public static bool IsDigitOrDot(char c) => IsDigit(c) || c == '.';
    /// <summary>Characters of a number token: digits, the decimal point, and ':' in clock-notation times (1:30:15).</summary>
    public static bool IsNumberChar(char c) => IsDigit(c) || c == '.' || c == TimeEngine.Colon;
    public static bool IsOperator(char c) => BinaryOperators.IndexOf(c) >= 0;
    /// <summary>Postfix symbols: % ² ³ ! and the time units (1ʰ, 30ᵐ…).</summary>
    public static bool IsPostfix(char c) => c == '%' || c == '²' || c == '³' || c == '!' || TimeEngine.IsUnit(c);
    /// <summary>π, e and the graphing variable x.</summary>
    public static bool IsConstant(char c) => c == 'π' || c == 'ℯ' || c == CalcEngine.VarX;
    public static bool IsLetter(char c) => c >= 'a' && c <= 'z';
    private static bool IsPrefix(char c) => c == '√' || c == '∛';

    public static bool EndsWithOperand(string e) =>
        e.Length > 0 && (IsNumberChar(e[^1]) || e[^1] == ')' || IsPostfix(e[^1]) || IsConstant(e[^1]));

    /// <summary>
    /// Ends with something a new number can't continue, so typing a digit next means multiplying (2π → 2π×3).
    /// Not after a time unit: "1ʰ30" continues the time.
    /// </summary>
    private static bool EndsWithClosedOperand(string e) =>
        e.Length > 0 && (e[^1] == ')' || (IsPostfix(e[^1]) && !TimeEngine.IsUnit(e[^1])) || IsConstant(e[^1]));

    /// <summary>Start index of the trailing number (digits, dots and clock-notation colons), or -1.</summary>
    public static int CurrentNumberStart(string e)
    {
        int i = e.Length;
        while (i > 0 && IsNumberChar(e[i - 1])) i--;
        return i == e.Length ? -1 : i;
    }

    /// <summary>
    /// Start index of the last complete operand (a number, a constant, or a parenthesised group with an optional
    /// function name — each with any leading √/∛ and trailing % ² ³ !), or -1 when there is none.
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
            while (i > 0 && IsLetter(e[i - 1])) i--; // function name, e.g. sin(…)
        }
        else if (IsNumberChar(c))
        {
            while (i > 0 && IsNumberChar(e[i - 1])) i--;
        }
        else if (IsConstant(c))
        {
            i--;
        }
        else return -1;
        while (i > 0 && IsPrefix(e[i - 1])) i--;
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
        foreach (char c in s) if (!IsNumberChar(c)) return false;
        return true;
    }

    private static bool IsSimpleOperand(string s) =>
        IsPlainNumber(s) || IsSingleGroup(s) || (s.Length == 1 && IsConstant(s[0]));

    private static bool IsUnaryMinusAt(string e, int k) =>
        k >= 0 && k < e.Length && e[k] == '−' && (k == 0 || e[k - 1] == '(' || IsOperator(e[k - 1]) || IsPrefix(e[k - 1]));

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

    /// <summary>
    /// Programmer mode: types a digit in <paramref name="base"/>. Numbers are stored in decimal, so the current
    /// number becomes value × base + digit. Ignored if it would no longer fit in the word size.
    /// </summary>
    public static string AppendDigitInBase(string e, int digit, int @base, int bits)
    {
        if (EndsWithClosedOperand(e)) e += '×';
        int ns = CurrentNumberStart(e);
        if (ns >= 0)
        {
            string token = e[ns..];
            if (token.Contains('.') || token.Contains(TimeEngine.Colon)) return e;
            var value = System.Numerics.BigInteger.Parse(token, CultureInfo.InvariantCulture) * @base + digit;
            if (value > ProgrammerEngine.Mask(bits)) return e;
            return e[..ns] + value.ToString(CultureInfo.InvariantCulture);
        }
        return e + digit.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Programmer mode backspace: removes the last digit of the current number in <paramref name="base"/>.</summary>
    public static string BackspaceInBase(string e, int @base)
    {
        int ns = CurrentNumberStart(e);
        if (ns < 0 || e[ns..].Contains('.') || e[ns..].Contains(TimeEngine.Colon)) return Backspace(e);
        var value = System.Numerics.BigInteger.Parse(e[ns..], CultureInfo.InvariantCulture);
        if (value < @base) return e[..ns];
        return e[..ns] + (value / @base).ToString(CultureInfo.InvariantCulture);
    }

    public static string AppendDecimal(string e)
    {
        if (EndsWithClosedOperand(e)) e += '×';
        int ns = CurrentNumberStart(e);
        if (ns >= 0) return e[ns..].Contains('.') ? e : e + '.';
        return e + "0.";
    }

    /// <summary>":" in clock notation: 1:30 is 1 hour 30 minutes, 1:30:15 adds seconds. At most two per time.</summary>
    public static string AppendColon(string e)
    {
        if (EndsWithClosedOperand(e)) return e;
        int ns = CurrentNumberStart(e);
        if (ns < 0) return e.Length > 0 && TimeEngine.IsUnit(e[^1]) ? e : e + "0:";
        string num = e[ns..];
        int colons = 0;
        foreach (char c in num) if (c == TimeEngine.Colon) colons++;
        if (num.Contains('.') || num.EndsWith(TimeEngine.Colon) || colons >= 2) return e;
        return e + TimeEngine.Colon;
    }

    /// <summary>Puts a time unit (ʰ ᵐ ˢ ₘ) after the current number or group; pressing another unit replaces it.</summary>
    public static string AppendUnit(string e, char unit)
    {
        if (e.Length == 0) return e;
        char last = e[^1];
        if (TimeEngine.IsUnit(last)) return e[..^1] + unit;
        int ns = CurrentNumberStart(e);
        if (ns >= 0)
        {
            string num = e[ns..];
            return num.Contains(TimeEngine.Colon) || num == "." ? e : e + unit;
        }
        return last == ')' ? e + unit : e;
    }

    /// <summary>The graphing variable x. Directly after a number it multiplies: 2x.</summary>
    public static string AppendVariable(string e) => e + CalcEngine.VarX;

    public static string AppendOperator(string e, char op)
    {
        if (e.Length == 0) return op == '−' ? "−" : "0" + op;
        char last = e[^1];
        if (IsOperator(last))
        {
            // "5×−", "2^−" let you use a negative number after an operator.
            if (op == '−' && last != '+' && last != '−') return e + op;
            string t = e;
            while (t.Length > 0 && IsOperator(t[^1])) t = t[..^1];
            if (t.Length == 0) return e;
            if (t[^1] == '(' || IsPrefix(t[^1])) return op == '−' && t[^1] == '(' ? t + '−' : t;
            return t + op;
        }
        if (last == '(') return op == '−' ? e + '−' : e;
        if (IsPrefix(last)) return e;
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

    /// <summary>Deletes the last character, or a whole function name like "sin(".</summary>
    public static string Backspace(string e)
    {
        if (e.Length == 0) return e;
        if (e[^1] == '(')
        {
            int k = e.Length - 1;
            while (k > 0 && IsLetter(e[k - 1])) k--;
            return e[..k];
        }
        return e[..^1];
    }

    /// <summary>CE: removes the last operand (the number currently being entered).</summary>
    public static string ClearEntry(string e)
    {
        int s = LastOperandStart(e);
        return s < 0 ? e : e[..s];
    }

    public static string Percent(string e) =>
        EndsWithOperand(e) && e[^1] != '%' ? e + "%" : e;

    /// <summary>Applies a postfix operator (² ³ !) to the last operand.</summary>
    public static string Postfix(string e, char symbol)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e;
        string op = e[s..];
        return e[..s] + (IsSimpleOperand(op) ? op + symbol : "(" + op + ")" + symbol);
    }

    public static string Square(string e) => Postfix(e, '²');
    public static string Cube(string e) => Postfix(e, '³');
    public static string Factorial(string e) => Postfix(e, '!');

    /// <summary>Applies a prefix root (√ ∛) to the last operand, or starts one.</summary>
    private static string PrefixRoot(string e, char symbol)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e.Length > 0 && e[^1] == '.' ? e : e + symbol;
        string op = e[s..];
        return e[..s] + (IsPlainNumber(op) || IsSingleGroup(op) ? symbol + op : symbol + "(" + op + ")");
    }

    public static string SquareRoot(string e) => PrefixRoot(e, '√');
    public static string CubeRoot(string e) => PrefixRoot(e, '∛');

    public static string Reciprocal(string e)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e;
        return e[..s] + "(1÷" + e[s..] + ")";
    }

    /// <summary>Applies a function (sin, log, abs…) to the last operand, or starts "name(".</summary>
    public static string InsertFunction(string e, string name)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e.Length > 0 && e[^1] == '.' ? e : e + name + "(";
        string op = e[s..];
        return e[..s] + name + (IsSingleGroup(op) ? op : "(" + op + ")");
    }

    public static string AppendConstant(string e, char constant) =>
        EndsWithOperand(e) ? e + "×" + constant : e + constant;

    /// <summary>10ˣ, 2ˣ, eˣ: raises the base to the last operand, or starts "base^".</summary>
    public static string PowerOf(string e, string @base)
    {
        int s = LastOperandStart(e);
        if (s < 0) return e.Length > 0 && e[^1] == '.' ? e : e + @base + "^";
        string op = e[s..];
        return e[..s] + @base + "^" + (IsSimpleOperand(op) ? op : "(" + op + ")");
    }

    /// <summary>"exp": scientific-notation entry, e.g. 2 exp 3 → 2×10^3.</summary>
    public static string AppendExp(string e) => EndsWithOperand(e) ? e + "×10^" : e;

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
    public static string InsertValue(string e, decimal value) => InsertToken(e, NumberFormatter.ToPlain(value));

    /// <summary>Inserts a number token (plain, or a clock-notation time such as "1:30:00") as an operand.</summary>
    public static string InsertToken(string e, string t)
    {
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
                case '(': case ')': case '%': case '²': case '³': case '√': case '∛': case '^': case '!': case 'π':
                    sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Keeps only valid expression characters (used when loading files).</summary>
    public static string Clean(string? e, int maxLength)
    {
        if (string.IsNullOrEmpty(e)) return "";
        var sb = new StringBuilder(e.Length);
        foreach (char c in e) if (AllowedSymbols.IndexOf(c) >= 0 || IsLetter(c)) sb.Append(c);
        return sb.Length > maxLength ? sb.ToString(0, maxLength) : sb.ToString();
    }
}
