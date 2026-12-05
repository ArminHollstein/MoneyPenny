namespace MoneyPenny.Domain.Reporting;

/// <summary>Variable Ausgaben eines vollen Monats; <see cref="Month"/> ist der Monatserste.</summary>
public readonly record struct MonthlySpending(DateOnly Month, decimal Amount);

/// <summary>
/// Schätzung der variablen Ausgaben bis Monatsende: typischer Monat (Median der Basismonate), umgelegt auf die restlichen Tage.
/// </summary>
/// <param name="RemainingDays">Tage bis Monatsende einschließlich heute.</param>
public sealed record VariableSpendingEstimate(IReadOnlyList<MonthlySpending> Months, decimal TypicalMonth, int RemainingDays, decimal ExpectedRest);

/// <summary>
/// Schätzt, was an variablen Ausgaben (Lebensmittel, Tanken …) bis Monatsende noch kommt – vorsichtig pro restlichem Tag,
/// ohne anzurechnen, was in diesem Monat schon ausgegeben ist. Variabel heißt: Ausgabenkategorie ohne „Fixkosten“ oder ohne
/// Kategorie, Erstattungen mindern. Buchungen erkannter regelmäßiger Zahlungen bleiben außen vor, die zählen schon als
/// „noch fällig“.
/// </summary>
public static class VariableSpendingForecast
{
    public const int BasisMonths = 3;

    /// <param name="entries">Buchungsteile der betrachteten Konten, mindestens der <see cref="BasisMonths"/> vollen Vormonate.</param>
    /// <param name="recurringTransactionIds">Buchungen, aus denen regelmäßige Zahlungen erkannt wurden.</param>
    /// <returns><c>null</c>, wenn einer der Basismonate gar keine Buchung hat – dann reicht der Datenbestand nicht.</returns>
    public static VariableSpendingEstimate? Estimate(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        IReadOnlySet<int> recurringTransactionIds, DateOnly today)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var basisStart = monthStart.AddMonths(-BasisMonths);
        var basis = entries.Where(e => e.Date >= basisStart && e.Date < monthStart).ToList();

        var months = Enumerable.Range(0, BasisMonths).Select(i => basisStart.AddMonths(i)).ToList();
        if (months.Any(m => !basis.Any(e => StartOfMonth(e.Date) == m)))
        {
            return null;
        }

        var totals = months
            .Select(m => new MonthlySpending(m, basis
                .Where(e => StartOfMonth(e.Date) == m && !recurringTransactionIds.Contains(e.TransactionId))
                .Where(e => classifier.CostKindOf(e) == CostKind.Variable)
                .Sum(classifier.ValueOf)))
            .ToList();
        var typical = Math.Max(0, Median(totals.Select(t => t.Amount)));

        var daysInMonth = DateTime.DaysInMonth(today.Year, today.Month);
        var remainingDays = daysInMonth - today.Day + 1;
        return new VariableSpendingEstimate(totals, typical, remainingDays, Math.Round(typical * remainingDays / daysInMonth, 2));
    }

    private static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
