using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

public sealed record MonthlyCashflow(DateOnly Month, CashflowSummary Summary, decimal FixedExpenses)
{
    public decimal VariableExpenses => Summary.Expenses - FixedExpenses;
}

/// <summary>Einnahmen, Ausgaben und Fixkosten eines Abschnitts der Zeitachse (Tag, Woche … Jahr), am Rand auf den Zeitraum gekürzt.</summary>
public sealed record PeriodCashflow(DateOnly Start, DateOnly End, CashflowSummary Summary, decimal FixedExpenses)
{
    public decimal VariableExpenses => Summary.Expenses - FixedExpenses;
}

public static class CashflowStatistics
{
    public static CashflowSummary Summarize(IEnumerable<ReportEntry> entries, CategoryClassifier classifier) =>
        CashflowCalculator.Summarize(entries.Select(classifier.ToCashflowItem));

    /// <summary>Ausgaben in Fixkosten-Kategorien (abzüglich Erstattungen).</summary>
    public static decimal FixedExpenses(IEnumerable<ReportEntry> entries, CategoryClassifier classifier) =>
        entries.Where(e => classifier.CostKindOf(e) == CostKind.Fixed).Sum(classifier.ValueOf);

    /// <summary>Einnahmen, Ausgaben und Fixkosten je Monat; Monate ohne Buchungen erscheinen mit 0.</summary>
    public static IReadOnlyList<MonthlyCashflow> ByMonth(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        DateOnly from, DateOnly to)
    {
        var byMonth = entries.ToLookup(e => e.Date.FirstOfMonth());
        return Months.Between(from, to)
            .Select(month => new MonthlyCashflow(month, Summarize(byMonth[month], classifier), FixedExpenses(byMonth[month], classifier)))
            .ToList();
    }

    /// <summary>Einnahmen, Ausgaben und Fixkosten je Abschnitt; Abschnitte ohne Buchungen erscheinen mit 0.</summary>
    public static IReadOnlyList<PeriodCashflow> ByPeriod(IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        DateOnly from, DateOnly to, TimeGranularity granularity)
    {
        var byStart = entries.Where(e => e.Date >= from && e.Date <= to).ToLookup(e => TimeBuckets.StartOf(e.Date, granularity));
        return TimeBuckets.Between(from, to, granularity)
            .Select(range =>
            {
                var bucket = byStart[TimeBuckets.StartOf(range.From!.Value, granularity)];
                return new PeriodCashflow(range.From.Value, range.To!.Value, Summarize(bucket, classifier), FixedExpenses(bucket, classifier));
            })
            .ToList();
    }
}
