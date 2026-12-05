using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Stichtage für Verläufe (Vermögen, Depotwert) in einem Zeitraum: bis drei Monate jeder Tag, sonst jedes Monatsende.
/// Der letzte Stichtag ist immer das Ende des Zeitraums.
/// </summary>
public static class ValuationSchedule
{
    /// <summary>Längster Zeitraum mit täglichen Stichtagen – drei Monate, auch wenn sie zusammen 92 Tage haben.</summary>
    public const int MaxDailyDays = 92;

    public static bool IsDaily(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1 <= MaxDailyDays;

    public static IReadOnlyList<DateOnly> Dates(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            return [];
        }
        if (IsDaily(from, to))
        {
            return Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).ToList();
        }
        return Months.Between(from, to).Select(m => m.LastOfMonth() < to ? m.LastOfMonth() : to).ToList();
    }
}
