using MoneyPenny.Application.Reports;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Ein Budget im Vergleich mit den Ausgaben des Zeitraums; alle Beträge sind positiv.</summary>
internal sealed record BudgetLine(
    string Category,
    decimal Planned,
    decimal Actual,
    decimal Remaining,
    decimal? UsedPercent,
    bool IsExceeded,
    bool IsAheadOfPace,
    decimal? PlannedToDate)
{
    public static BudgetLine From(BudgetView view)
    {
        var status = view.Status;
        return new BudgetLine(
            view.CategoryPath,
            status.Planned,
            status.Actual,
            status.Remaining,
            status.Ratio is { } ratio ? Math.Round(ratio * 100, 1) : null,
            status.IsExceeded,
            status.IsAheadOfPace,
            status.PlannedToDate);
    }
}

/// <summary>
/// Ergebnis von <c>budget_status</c>. <see cref="PlannedToDate"/> je Budget ist der bis <see cref="AsOf"/> anteilig fällige
/// Teil des Solls; <c>IsAheadOfPace</c> heißt, es wurde mehr ausgegeben, ohne das Budget schon zu überschreiten.
/// </summary>
internal sealed record BudgetOverview(
    DateOnly From,
    DateOnly To,
    DateOnly AsOf,
    int Count,
    decimal TotalPlanned,
    decimal TotalActual,
    IReadOnlyList<BudgetLine> Budgets)
{
    public static BudgetOverview Of(DateOnly from, DateOnly to, DateOnly asOf, IReadOnlyList<BudgetView> views)
    {
        var lines = views.Select(BudgetLine.From).ToList();
        return new BudgetOverview(from, to, asOf, lines.Count, lines.Sum(l => l.Planned), lines.Sum(l => l.Actual), lines);
    }
}
