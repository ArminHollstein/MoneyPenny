namespace MoneyPenny.Domain.Common;

/// <summary>Monatsrechnung für Auswertungen; ein Monat wird durch seinen Ersten dargestellt.</summary>
public static class Months
{
    public static DateOnly FirstOfMonth(this DateOnly date) => new(date.Year, date.Month, 1);

    public static DateOnly LastOfMonth(this DateOnly date) => date.FirstOfMonth().AddMonths(1).AddDays(-1);

    /// <summary>Alle Monate von <paramref name="from"/> bis einschließlich <paramref name="to"/>, jeweils als Monatserster.</summary>
    public static IReadOnlyList<DateOnly> Between(DateOnly from, DateOnly to)
    {
        var result = new List<DateOnly>();
        for (var month = from.FirstOfMonth(); month <= to; month = month.AddMonths(1))
        {
            result.Add(month);
        }
        return result;
    }
}
