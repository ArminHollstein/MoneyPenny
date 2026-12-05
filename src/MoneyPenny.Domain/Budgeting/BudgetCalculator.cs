using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Budgeting;

/// <param name="PlannedToDate">Der Teil des Solls, der bis zum Stichtag „fällig“ ist (anteilig nach Tagen); leer ohne Stichtag.</param>
public sealed record BudgetStatus(Budget Budget, decimal Planned, decimal Actual, decimal? PlannedToDate = null)
{
    public decimal Remaining => Planned - Actual;
    public decimal? Ratio => Planned == 0 ? null : Actual / Planned;
    public bool IsExceeded => Actual > Planned;

    /// <summary>Anteil des Zeitraums, der am Stichtag vorbei ist (nach Budgethöhe gewichtet); leer ohne Stichtag.</summary>
    public decimal? ElapsedRatio => PlannedToDate is { } due && Planned != 0 ? due / Planned : null;

    /// <summary>Mehr ausgegeben, als bis zum Stichtag anteilig vorgesehen war – das Budget ist noch nicht überschritten.</summary>
    public bool IsAheadOfPace => !IsExceeded && PlannedToDate is { } due && Actual > due;
}

public static class BudgetCalculator
{
    /// <summary>Soll/Ist je Kategorie für einen Monat, siehe <see cref="StatusFor(IEnumerable{Budget}, IEnumerable{ReportEntry}, CategoryClassifier, DateRange)"/>.</summary>
    public static IReadOnlyList<BudgetStatus> StatusFor(IEnumerable<Budget> budgets, IEnumerable<ReportEntry> entries,
        CategoryClassifier classifier, DateOnly month) =>
        StatusFor(budgets, entries, classifier, DateRange.Month(month.Year, month.Month));

    /// <summary>
    /// Soll/Ist je Kategorie in einem Zeitraum: Das Soll ist die Summe der Monatsbudgets der berührten Monate, ein nur
    /// angebrochener Monat zählt anteilig nach Tagen; das Ist sind die Ausgaben im Zeitraum. Unterkategorien zählen zum Budget
    /// der Elternkategorie; gelten in einem Monat mehrere Budgets derselben Kategorie, gewinnt das zuletzt begonnene.
    /// </summary>
    /// <param name="asOf">Stichtag für <see cref="BudgetStatus.PlannedToDate"/>; ohne ihn gilt der ganze Zeitraum als vorbei.</param>
    public static IReadOnlyList<BudgetStatus> StatusFor(IEnumerable<Budget> budgets, IEnumerable<ReportEntry> entries,
        CategoryClassifier classifier, DateRange range, DateOnly? asOf = null)
    {
        if (range is not { From: { } from, To: { } to } || to < from)
        {
            return [];
        }
        var budgetList = budgets.ToList();
        var entryList = entries.Where(e => range.Contains(e.Date)).ToList();

        var totals = new Dictionary<int, (Budget Budget, decimal Planned, decimal Actual, decimal Due)>();
        foreach (var month in Months.Between(from, to))
        {
            var covered = new DateRange(Latest(month.FirstOfMonth(), from), Earliest(month.LastOfMonth(), to));
            var share = (decimal)(covered.To!.Value.DayNumber - covered.From!.Value.DayNumber + 1) / DateTime.DaysInMonth(month.Year, month.Month);
            foreach (var budget in EffectiveBudgets(budgetList, month))
            {
                var ids = classifier.Hierarchy.SelfAndDescendantIds(budget.CategoryId);
                var actual = entryList.Where(e => covered.Contains(e.Date) && e.CategoryId is { } id && ids.Contains(id)).Sum(classifier.ValueOf);
                var planned = Math.Round(budget.MonthlyAmount * share, 2);
                var previous = totals.GetValueOrDefault(budget.CategoryId);
                totals[budget.CategoryId] = (budget, previous.Planned + planned, previous.Actual + actual,
                    previous.Due + Math.Round(planned * ElapsedShare(covered, asOf), 2));
            }
        }
        return totals.Values.Select(t => new BudgetStatus(t.Budget, t.Planned, t.Actual, asOf is null ? null : t.Due)).ToList();
    }

    /// <summary>Anteil der Tage von <paramref name="covered"/>, die am Stichtag vorbei sind (inklusive Stichtag).</summary>
    private static decimal ElapsedShare(DateRange covered, DateOnly? asOf)
    {
        if (asOf is not { } day || day >= covered.To!.Value)
        {
            return 1;
        }
        if (day < covered.From!.Value)
        {
            return 0;
        }
        return (decimal)(day.DayNumber - covered.From.Value.DayNumber + 1) / (covered.To.Value.DayNumber - covered.From.Value.DayNumber + 1);
    }

    private static IEnumerable<Budget> EffectiveBudgets(IEnumerable<Budget> budgets, DateOnly month) =>
        budgets.Where(b => b.IsActiveIn(month))
            .GroupBy(b => b.CategoryId)
            .Select(g => g.OrderByDescending(b => b.ValidFrom).ThenByDescending(b => b.Id).First());

    private static DateOnly Latest(DateOnly a, DateOnly b) => a > b ? a : b;

    private static DateOnly Earliest(DateOnly a, DateOnly b) => a < b ? a : b;
}
