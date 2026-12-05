namespace MoneyPenny.Domain.Common;

/// <summary>Geschlossener Datumsbereich; <c>null</c> steht für "offen".</summary>
public readonly record struct DateRange(DateOnly? From, DateOnly? To)
{
    public static DateRange All => new(null, null);

    public static DateRange Month(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return new DateRange(first, first.AddMonths(1).AddDays(-1));
    }

    /// <summary>Vom Ersten des Vormonats bis zum gleichen Tag wie <paramref name="today"/> (im kürzeren Vormonat bis zu dessen Ende).</summary>
    public static DateRange PreviousMonthToDate(DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var last = new DateOnly(first.Year, first.Month, Math.Min(today.Day, DateTime.DaysInMonth(first.Year, first.Month)));
        return new DateRange(first, last);
    }

    public static DateRange Year(int year) => new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    public bool Contains(DateOnly date) => (From is null || date >= From) && (To is null || date <= To);

    /// <summary>Beginnt am Monatsersten und endet an einem Monatsletzten – z. B. ein Monat, ein Quartal oder ein Jahr.</summary>
    public bool IsWholeMonths => From is { Day: 1 } && To is { } to && to.AddDays(1).Day == 1;

    /// <summary>
    /// Verschiebt den Bereich um seine eigene Länge, <paramref name="steps"/> mal (negativ = zurück). Ganze Monate bleiben
    /// ganze Monate (Februar → Januar, 2025 → 2024), sonst wird um die Anzahl Tage verschoben. Offene Bereiche bleiben gleich.
    /// </summary>
    public DateRange Shift(int steps)
    {
        if (From is not { } from || To is not { } to)
        {
            return this;
        }
        if (IsWholeMonths)
        {
            var months = (to.Year - from.Year) * 12 + to.Month - from.Month + 1;
            var first = from.AddMonths(months * steps);
            return new DateRange(first, first.AddMonths(months).AddDays(-1));
        }
        var days = (to.DayNumber - from.DayNumber + 1) * steps;
        return new DateRange(from.AddDays(days), to.AddDays(days));
    }
}
