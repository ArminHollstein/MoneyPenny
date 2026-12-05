using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Bewertet ein Depot zum Stichtag aus seinen Transaktionen und den letzten bekannten Kursen.</summary>
public static class DepotValuation
{
    public static DepotSummary Valuate(Depot depot, IReadOnlyCollection<SecurityTransaction> transactions,
        IReadOnlyDictionary<int, SecurityPrice> latestPrices, IReadOnlyDictionary<int, Security> securities, DateOnly asOf,
        IReadOnlyDictionary<int, PricePoint>? previousPrices = null, PriceHistory? priceHistory = null)
    {
        var relevant = transactions.Where(t => t.Date <= asOf).ToList();
        var states = PortfolioCalculator.Calculate(relevant);

        var positions = states.Values
            .Where(s => s.IsOpen)
            .Select(s => latestPrices.TryGetValue(s.SecurityId, out var price)
                ? new PositionView(securities[s.SecurityId], s, price.Price, price.Date) { PreviousPrice = previousPrices?.GetValueOrDefault(s.SecurityId) }
                : new PositionView(securities[s.SecurityId], s, null, null))
            .Select(p => p with { TaxFree = TaxFreeOf(p.Security, relevant, asOf) })
            .OrderByDescending(p => p.MarketValue)
            .ToList();

        var marketValue = positions.Sum(p => p.MarketValue);
        var costBasis = positions.Sum(p => p.State.CostBasis);
        var realized = states.Values.Sum(s => s.RealizedGain);
        var dividends = states.Values.Sum(s => s.Dividends);
        var depotLevelFees = relevant.Where(t => t.SecurityId is null && t.Type == SecurityTransactionType.Fee).Sum(t => t.Amount);
        var depotLevelTaxes = relevant.Where(t => t.SecurityId is null && t.Type == SecurityTransactionType.Tax).Sum(t => t.Amount);
        var dividendsThisYear = relevant
            .Where(t => t.Type == SecurityTransactionType.Dividend && t.Date.Year == asOf.Year)
            .Sum(t => t.Amount);

        var invested = relevant.Where(t => t.Type is SecurityTransactionType.Buy or SecurityTransactionType.DeliveryIn)
            .Sum(t => t.Volume + t.Fees + t.Taxes);
        var totalGain = marketValue - costBasis + realized + dividends
                        - states.Values.Sum(s => s.Taxes) - depotLevelFees - depotLevelTaxes;

        return new DepotSummary(
            depot,
            positions,
            marketValue,
            costBasis,
            positions.Sum(p => p.UnrealizedGain ?? 0),
            realized,
            dividends,
            dividendsThisYear,
            states.Values.Sum(s => s.Fees) + depotLevelFees,
            states.Values.Sum(s => s.Taxes) + depotLevelTaxes,
            ReturnCalculator.Xirr(ReturnCalculator.CashFlows(relevant, asOf, marketValue)),
            ReturnCalculator.SimpleReturn(invested, totalGain))
        {
            DocumentsUntil = relevant.Where(t => SecurityTransactionNotes.DocumentFileName(t.Notes) is not null).Select(t => (DateOnly?)t.Date).Max(),
            TimeWeighted = priceHistory is null || relevant.Count == 0
                ? null
                : TimeWeightedReturn.Calculate(relevant, priceHistory, relevant.Min(t => t.Date), asOf),
        };
    }

    private static TaxFreeStatus? TaxFreeOf(Security security, IEnumerable<SecurityTransaction> transactions, DateOnly asOf) =>
        security.IsPreciousMetal ? PreciousMetalTaxFreedom.Status(transactions.Where(t => t.SecurityId == security.Id), asOf) : null;
}
