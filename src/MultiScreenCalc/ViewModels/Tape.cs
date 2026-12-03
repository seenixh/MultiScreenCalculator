using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;

namespace MultiScreenCalc.ViewModels;

public enum TapeKind
{
    Operand,
    Total,
    Gap,
}

/// <summary>One printed line of the adding-machine style tape.</summary>
public sealed class TapeLine
{
    public TapeKind Kind { get; init; }
    public string Text { get; init; } = "";
    public string Op { get; init; } = "";
    /// <summary>True for the calculation still being typed.</summary>
    public bool Live { get; init; }
    public HistoryItem? Item { get; init; }
    public decimal? Value { get; init; }
}

public static class TapeBuilder
{
    public const int MaxCalculations = 100;

    /// <summary>Splits an expression at its top-level + − × ÷ into (operand, following operator) pairs.</summary>
    public static List<(string Operand, char? Op)> Split(string expr)
    {
        var parts = new List<(string, char?)>();
        var sb = new StringBuilder();
        int depth = 0;
        foreach (char c in expr)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
            // Only + − × ÷ start a new tape line; powers, roots and mod stay together with their operands.
            bool binary = depth == 0 && "+−×÷".IndexOf(c) >= 0 && ExpressionEditor.EndsWithOperand(sb.ToString());
            if (binary)
            {
                parts.Add((sb.ToString(), c));
                sb.Clear();
            }
            else sb.Append(c);
        }
        if (sb.Length > 0) parts.Add((sb.ToString(), null));
        return parts;
    }

    private static decimal? PlainValue(string operand)
    {
        string s = operand.Replace('−', '-');
        if (s.Length == 0 || s.Any(c => !(char.IsDigit(c) || c == '.' || c == '-'))) return null;
        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    public static IEnumerable<TapeLine> Calculation(MainViewModel vm, string expr, bool complete, HistoryItem? item, decimal? result, string resultText)
    {
        foreach (var (operand, op) in Split(expr))
        {
            decimal? plain = PlainValue(operand);
            yield return new TapeLine
            {
                Kind = TapeKind.Operand,
                // In Time mode plain numbers are in the input unit, so show them as typed.
                Text = plain is decimal p && !vm.IsTime ? vm.Format(p) : vm.FormatExpr(operand),
                Op = op?.ToString() ?? (complete ? "=" : ""),
                Live = !complete,
                Item = item,
                Value = plain,
            };
        }
        yield return new TapeLine { Kind = TapeKind.Total, Text = resultText, Live = !complete, Item = item, Value = result };
    }

    public static List<TapeLine> Build(MainViewModel vm, ScreenViewModel s)
    {
        var lines = new List<TapeLine>();
        foreach (var h in s.History.Skip(System.Math.Max(0, s.History.Count - MaxCalculations)))
        {
            if (lines.Count > 0) lines.Add(new TapeLine { Kind = TapeKind.Gap });
            lines.AddRange(h.Approx is double wide
                ? Calculation(vm, h.Expression, true, h, null, vm.FormatWide(wide))
                : Calculation(vm, h.Expression, true, h, h.Result, vm.FormatStored(h.Expression, h.Result)));
        }
        if (!s.JustEvaluated && s.Expression.Length > 0)
        {
            if (lines.Count > 0) lines.Add(new TapeLine { Kind = TapeKind.Gap });
            // A function of x has no value to tally: show it once, as the graph labels it.
            if (s.IsFunction) lines.Add(new TapeLine { Kind = TapeKind.Operand, Text = "y = " + s.ResultText, Op = "", Live = true });
            else lines.AddRange(Calculation(vm, s.Expression, false, null, s.Value, s.ResultText));
        }
        return lines;
    }

    public static string ToText(IEnumerable<TapeLine> lines)
    {
        var list = lines.ToList();
        int width = list.Count == 0 ? 0 : list.Max(l => l.Text.Length);
        var sb = new StringBuilder();
        foreach (var l in list)
        {
            switch (l.Kind)
            {
                case TapeKind.Gap: sb.AppendLine(); break;
                case TapeKind.Total:
                    sb.AppendLine(new string('-', width + 2));
                    sb.AppendLine(l.Text.PadLeft(width));
                    break;
                default:
                    sb.AppendLine(l.Text.PadLeft(width) + " " + l.Op);
                    break;
            }
        }
        return sb.ToString().TrimEnd();
    }
}
