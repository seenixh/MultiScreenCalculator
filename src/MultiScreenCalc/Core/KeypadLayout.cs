using System;
using System.Collections.Generic;
using System.Linq;

namespace MultiScreenCalc.Core;

/// <summary>The order of the keypad keys, which the user can rearrange.</summary>
public static class KeypadLayout
{
    /// <summary>The first slots are the small memory row; the rest form the 4-column keypad.</summary>
    public const int MemorySlots = 7;
    public const int Columns = 4;

    public static readonly IReadOnlyList<string> Default = new[]
    {
        "MC", "MR", "M+", "M−", "MS", "(", ")",
        "%", "CE", "C", "back",
        "inv", "sqr", "sqrt", "÷",
        "7", "8", "9", "×",
        "4", "5", "6", "−",
        "1", "2", "3", "+",
        "neg", "0", ".", "=",
    };

    /// <summary>Returns the saved layout if it's a valid arrangement of all keys, otherwise the default.</summary>
    public static string[] Normalize(IList<string>? saved)
    {
        if (saved == null || saved.Count != Default.Count) return Default.ToArray();
        var a = saved.OrderBy(x => x, StringComparer.Ordinal);
        var b = Default.OrderBy(x => x, StringComparer.Ordinal);
        return a.SequenceEqual(b) ? saved.ToArray() : Default.ToArray();
    }

    public static bool IsDefault(IList<string> layout) => layout.SequenceEqual(Default);

    /// <summary>Swaps two keys; returns false if either tag is unknown.</summary>
    public static bool Swap(string[] layout, string a, string b)
    {
        int i = Array.IndexOf(layout, a), j = Array.IndexOf(layout, b);
        if (i < 0 || j < 0) return false;
        (layout[i], layout[j]) = (layout[j], layout[i]);
        return true;
    }

    public static string DisplayName(string tag) => tag switch
    {
        "back" => "Backspace",
        "inv" => "1/x",
        "sqr" => "x²",
        "sqrt" => "√x",
        "neg" => "±",
        "." => "decimal point",
        _ => tag,
    };
}
