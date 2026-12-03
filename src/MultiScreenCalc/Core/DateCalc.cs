using System;
using System.Collections.Generic;

namespace MultiScreenCalc.Core;

/// <summary>Date calculations, like the Windows Calculator's "Date calculation" mode.</summary>
public static class DateCalc
{
    public readonly record struct Difference(int Years, int Months, int Weeks, int Days, int TotalDays);

    /// <summary>The difference between two dates, in calendar years/months/weeks/days and in total days (order doesn't matter).</summary>
    public static Difference Between(DateTime a, DateTime b)
    {
        a = a.Date;
        b = b.Date;
        if (a > b) (a, b) = (b, a);
        int total = (b - a).Days;

        int years = 0;
        while (TryAddYears(a, years + 1, out var next) && next <= b) years++;
        var t = a.AddYears(years);
        int months = 0;
        while (TryAddMonths(t, months + 1, out var next) && next <= b) months++;
        t = t.AddMonths(months);
        int days = (b - t).Days;
        return new Difference(years, months, days / 7, days % 7, total);
    }

    /// <summary>"1 year, 2 months, 3 weeks, 4 days", or "Same dates".</summary>
    public static string Describe(Difference d)
    {
        if (d.TotalDays == 0) return "Same dates";
        var parts = new List<string>();
        void Add(int n, string unit)
        {
            if (n != 0) parts.Add($"{n:N0} {unit}{(n == 1 ? "" : "s")}");
        }
        Add(d.Years, "year");
        Add(d.Months, "month");
        Add(d.Weeks, "week");
        Add(d.Days, "day");
        return string.Join(", ", parts);
    }

    /// <summary>Adds (or subtracts) years, then months, then days. Null if the result is outside the supported range.</summary>
    public static DateTime? Add(DateTime from, int years, int months, int days, bool subtract)
    {
        int s = subtract ? -1 : 1;
        try
        {
            return from.Date.AddYears(s * years).AddMonths(s * months).AddDays(s * days);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static bool TryAddYears(DateTime d, int years, out DateTime result)
    {
        try { result = d.AddYears(years); return true; }
        catch (ArgumentOutOfRangeException) { result = default; return false; }
    }

    private static bool TryAddMonths(DateTime d, int months, out DateTime result)
    {
        try { result = d.AddMonths(months); return true; }
        catch (ArgumentOutOfRangeException) { result = default; return false; }
    }
}
