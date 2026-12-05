namespace MoneyPenny.Domain.Common;

/// <summary>Abkürzung für einen Zeitraum, z. B. „Dieser Monat“ – füllt nur Von/Bis, die eigentliche Auswahl.</summary>
public interface IPeriodShortcut
{
    string Label { get; }

    /// <param name="firstBooking">Datum der ersten Buchung; <c>null</c>, solange es keine gibt.</param>
    DateRange Resolve(DateOnly today, DateOnly? firstBooking);
}

public sealed class ThisMonthShortcut : IPeriodShortcut
{
    public string Label => "Dieser Monat";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) => DateRange.Month(today.Year, today.Month);
}

public sealed class LastMonthShortcut : IPeriodShortcut
{
    public string Label => "Letzter Monat";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking)
    {
        var lastMonth = today.FirstOfMonth().AddMonths(-1);
        return DateRange.Month(lastMonth.Year, lastMonth.Month);
    }
}

public sealed class ThisYearShortcut : IPeriodShortcut
{
    public string Label => "Dieses Jahr";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) => DateRange.Year(today.Year);
}

/// <summary>Die letzten zwölf ganzen Monate einschließlich des laufenden.</summary>
public sealed class Last12MonthsShortcut : IPeriodShortcut
{
    public string Label => "Letzte 12 Monate";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) =>
        new(today.FirstOfMonth().AddMonths(-11), today.LastOfMonth());
}

/// <summary>Die letzten 36 ganzen Monate einschließlich des laufenden.</summary>
public sealed class Last3YearsShortcut : IPeriodShortcut
{
    public string Label => "Letzte 3 Jahre";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) =>
        new(today.FirstOfMonth().AddMonths(-35), today.LastOfMonth());
}

/// <summary>Die letzten <paramref name="months"/> Monate bis heute – für Kurse, die täglich vorliegen (kein Monatsraster).</summary>
public sealed class RollingMonthsShortcut(string label, int months) : IPeriodShortcut
{
    public string Label => label;

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) => new(today.AddMonths(-months), today);
}

/// <summary>Vom ersten Vorgang (z. B. Kauf) bis heute; ohne ihn das letzte Jahr.</summary>
public sealed class SinceFirstBookingShortcut(string label) : IPeriodShortcut
{
    public string Label => label;

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) => new(firstBooking is { } first && first < today ? first : today.AddYears(-1), today);
}

public sealed class YearShortcut(int year) : IPeriodShortcut
{
    public string Label => year.ToString();

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking) => DateRange.Year(year);
}

/// <summary>Vom Monat der ersten Buchung bis zum Ende des laufenden Monats.</summary>
public sealed class AllShortcut : IPeriodShortcut
{
    public string Label => "Alles";

    public DateRange Resolve(DateOnly today, DateOnly? firstBooking)
    {
        var monthStart = today.FirstOfMonth();
        var first = firstBooking?.FirstOfMonth() is { } f && f < monthStart ? f : monthStart;
        return new DateRange(first, today.LastOfMonth());
    }
}

public static class PeriodShortcuts
{
    /// <summary>Dieser Monat, letzter Monat, dieses Jahr, letzte 12 Monate, letzte 3 Jahre, Vorjahr, alles.</summary>
    public static IReadOnlyList<IPeriodShortcut> Standard(DateOnly today) =>
    [
        new ThisMonthShortcut(),
        new LastMonthShortcut(),
        new ThisYearShortcut(),
        new Last12MonthsShortcut(),
        new Last3YearsShortcut(),
        new YearShortcut(today.Year - 1),
        new AllShortcut(),
    ];

    /// <summary>1 Monat, 6 Monate, 1 Jahr, 3 Jahre und seit Kauf – für den Kursverlauf einer Position.</summary>
    public static IReadOnlyList<IPeriodShortcut> ForPriceChart() =>
    [
        new RollingMonthsShortcut("1 Monat", 1),
        new RollingMonthsShortcut("6 Monate", 6),
        new RollingMonthsShortcut("1 Jahr", 12),
        new RollingMonthsShortcut("3 Jahre", 36),
        new SinceFirstBookingShortcut("Seit Kauf"),
    ];

    /// <summary>Die Abkürzung, die genau <paramref name="range"/> ergibt; <c>null</c> nach freier Eingabe.</summary>
    public static IPeriodShortcut? Matching(IEnumerable<IPeriodShortcut> shortcuts, DateRange range, DateOnly today, DateOnly? firstBooking) =>
        shortcuts.FirstOrDefault(s => s.Resolve(today, firstBooking) == range);
}
