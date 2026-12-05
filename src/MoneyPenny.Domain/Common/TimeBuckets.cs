namespace MoneyPenny.Domain.Common;

/// <summary>Einteilung einer Zeitachse, z. B. Einnahmen und Ausgaben pro Woche statt pro Monat.</summary>
public enum TimeGranularity
{
    Day,
    Week,
    Month,
    Quarter,
    HalfYear,
    Year,
}

/// <summary>
/// Abschnitte einer Zeitachse. Wochen beginnen montags (ISO 8601), Quartale und Halbjahre am Kalenderanfang. Der erste und
/// letzte Abschnitt werden auf den Zeitraum gekürzt – eine angeschnittene Woche zählt nur die Tage im Zeitraum.
/// </summary>
public static class TimeBuckets
{
    /// <summary>Beginn des Abschnitts, in dem <paramref name="date"/> liegt.</summary>
    public static DateOnly StartOf(DateOnly date, TimeGranularity granularity) => granularity switch
    {
        TimeGranularity.Day => date,
        TimeGranularity.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        TimeGranularity.Month => new DateOnly(date.Year, date.Month, 1),
        TimeGranularity.Quarter => new DateOnly(date.Year, (date.Month - 1) / 3 * 3 + 1, 1),
        TimeGranularity.HalfYear => new DateOnly(date.Year, date.Month <= 6 ? 1 : 7, 1),
        TimeGranularity.Year => new DateOnly(date.Year, 1, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(granularity)),
    };

    /// <summary>Beginn des folgenden Abschnitts.</summary>
    public static DateOnly Next(DateOnly start, TimeGranularity granularity) => granularity switch
    {
        TimeGranularity.Day => start.AddDays(1),
        TimeGranularity.Week => start.AddDays(7),
        TimeGranularity.Month => start.AddMonths(1),
        TimeGranularity.Quarter => start.AddMonths(3),
        TimeGranularity.HalfYear => start.AddMonths(6),
        TimeGranularity.Year => start.AddYears(1),
        _ => throw new ArgumentOutOfRangeException(nameof(granularity)),
    };

    /// <summary>Alle Abschnitte von <paramref name="from"/> bis <paramref name="to"/>, an den Rändern auf den Zeitraum gekürzt.</summary>
    public static IReadOnlyList<DateRange> Between(DateOnly from, DateOnly to, TimeGranularity granularity)
    {
        var result = new List<DateRange>();
        for (var start = StartOf(from, granularity); start <= to; start = Next(start, granularity))
        {
            var end = Next(start, granularity).AddDays(-1);
            result.Add(new DateRange(start < from ? from : start, end > to ? to : end));
        }
        return result;
    }
}
