using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Offene Position eines Depots; Renditen in Prozent.</summary>
internal sealed record PositionLine(
    string Name,
    string? Isin,
    string Type,
    string AssetClass,
    string? Metal,
    decimal Quantity,
    decimal AverageCost,
    decimal? Price,
    DateOnly? PriceDate,
    decimal MarketValue,
    decimal CostBasis,
    decimal? UnrealizedGain,
    decimal? UnrealizedGainPercent,
    decimal? TerPercent)
{
    public static PositionLine From(PositionView view)
    {
        var security = view.Security;
        return new PositionLine(
            security.Name,
            string.IsNullOrWhiteSpace(security.Isin) ? null : security.Isin,
            security.Type.ToString(),
            security.AssetClass.ToString(),
            security.Metal?.ToString(),
            view.State.Quantity,
            Math.Round(view.State.AverageCost, 4),
            view.Price,
            view.PriceDate,
            view.MarketValue,
            view.State.CostBasis,
            view.UnrealizedGain,
            Percent(view.UnrealizedGainPercent),
            security.TerPercent);
    }

    internal static decimal? Percent(decimal? ratio) => ratio is { } r ? Math.Round(r * 100, 2) : null;
}

internal sealed record DepotLine(
    string Name,
    decimal MarketValue,
    decimal CostBasis,
    decimal UnrealizedGain,
    decimal? UnrealizedGainPercent,
    decimal RealizedGain,
    decimal DividendsTotal,
    decimal DividendsThisYear,
    decimal Fees,
    decimal Taxes,
    decimal AnnualTerCosts,
    int PositionsWithoutPrice,
    IReadOnlyList<PositionLine> Positions)
{
    public static DepotLine From(DepotSummary summary) => new(
        summary.Depot.Name,
        summary.MarketValue,
        summary.CostBasis,
        summary.UnrealizedGain,
        PositionLine.Percent(summary.UnrealizedGainPercent),
        summary.RealizedGain,
        summary.Dividends,
        summary.DividendsThisYear,
        summary.Fees,
        summary.Taxes,
        Math.Round(summary.AnnualTerCosts, 2),
        summary.PositionsWithoutPrice,
        summary.Positions.Where(p => p.State.IsOpen).Select(PositionLine.From).ToList());
}

/// <summary>
/// Ergebnis von <c>depot_positions</c>. Bestand und Kennzahlen gelten zum Stichtag <see cref="AsOf"/>; Dividenden im
/// Zeitraum, Prognose und zeitgewichtete Rendite gelten für <see cref="From"/> bis <see cref="To"/>. Positionen ohne Kurs
/// sind mit ihrem Einstand bewertet (<see cref="DepotLine.PositionsWithoutPrice"/>).
/// </summary>
internal sealed record DepotOverview(
    DateOnly From,
    DateOnly To,
    DateOnly AsOf,
    int DepotCount,
    decimal MarketValue,
    decimal CostBasis,
    decimal UnrealizedGain,
    decimal? UnrealizedGainPercent,
    decimal DividendsInPeriod,
    decimal DividendForecastNextTwelveMonths,
    decimal? TimeWeightedReturnPercent,
    decimal? TimeWeightedReturnAnnualizedPercent,
    IReadOnlyList<DepotLine> Depots)
{
    public static DepotOverview Of(DateOnly from, DateOnly to, DateOnly asOf, IReadOnlyList<DepotSummary> summaries, DepotReport report)
    {
        var marketValue = summaries.Sum(s => s.MarketValue);
        var costBasis = summaries.Sum(s => s.CostBasis);
        return new DepotOverview(
            from,
            to,
            asOf,
            summaries.Count,
            marketValue,
            costBasis,
            marketValue - costBasis,
            costBasis == 0 ? null : PositionLine.Percent((marketValue - costBasis) / costBasis),
            report.DividendsInPeriod,
            report.DividendForecast,
            PositionLine.Percent(report.TimeWeighted?.Total),
            PositionLine.Percent(report.TimeWeighted?.Annualized),
            summaries.Select(DepotLine.From).ToList());
    }
}
