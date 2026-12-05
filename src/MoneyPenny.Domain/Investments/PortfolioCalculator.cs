namespace MoneyPenny.Domain.Investments;

/// <summary>Stand einer Position nach allen Transaktionen bis zu einem Stichtag.</summary>
public sealed record PositionState(
    int SecurityId,
    decimal Quantity,
    decimal CostBasis,
    decimal RealizedGain,
    decimal Dividends,
    decimal Fees,
    decimal Taxes)
{
    public static PositionState Empty(int securityId) => new(securityId, 0, 0, 0, 0, 0, 0);

    public bool IsOpen => Quantity != 0;

    /// <summary>Durchschnittlicher Einstand je Stück inkl. Kaufnebenkosten.</summary>
    public decimal AverageCost => Quantity == 0 ? 0 : CostBasis / Quantity;

    public decimal MarketValue(decimal price) => Quantity * price;

    public decimal UnrealizedGain(decimal price) => MarketValue(price) - CostBasis;

    public decimal? UnrealizedGainPercent(decimal price) => CostBasis == 0 ? null : UnrealizedGain(price) / CostBasis;
}

/// <summary>
/// Bestandsrechnung nach der Durchschnittskostenmethode:
/// Kauf erhöht Stück und Einstand (inkl. Gebühren/Steuern als Anschaffungsnebenkosten),
/// Verkauf mindert beides anteilig zum Durchschnittseinstand und realisiert die Differenz zum Erlös,
/// Split ändert nur die Stückzahl. Das Finanzamt rechnet beim Verkauf nach FIFO – die Werte hier sind
/// betriebswirtschaftlich, nicht steuerlich.
/// </summary>
public static class PortfolioCalculator
{
    /// <summary>Unterhalb dieser Stückzahl gilt eine Position als geschlossen (Rundungsreste aus Bruchstücken).</summary>
    private const decimal QuantityTolerance = 0.000001m;

    public static IReadOnlyDictionary<int, PositionState> Calculate(IEnumerable<SecurityTransaction> transactions, DateOnly? upTo = null)
    {
        var positions = new Dictionary<int, PositionState>();
        foreach (var t in Ordered(transactions).Where(t => t.SecurityId is not null && (upTo is null || t.Date <= upTo)))
        {
            var id = t.SecurityId!.Value;
            positions[id] = Apply(positions.GetValueOrDefault(id) ?? PositionState.Empty(id), t);
        }
        return positions;
    }

    /// <summary>Stückzahl einer Position am Ende eines Tages, ohne eine bestimmte Transaktion (für die Prüfung beim Bearbeiten).</summary>
    public static decimal QuantityAt(IEnumerable<SecurityTransaction> transactions, int securityId, DateOnly date, int? excludeTransactionId = null) =>
        Calculate(transactions.Where(t => t.SecurityId == securityId && t.Id != excludeTransactionId), date)
            .GetValueOrDefault(securityId)?.Quantity ?? 0;

    public static PositionState Apply(PositionState p, SecurityTransaction t)
    {
        switch (t.Type)
        {
            case SecurityTransactionType.Buy:
            case SecurityTransactionType.DeliveryIn:
                return p with
                {
                    Quantity = p.Quantity + t.Quantity,
                    CostBasis = p.CostBasis + t.Volume + t.Fees + t.Taxes,
                    Fees = p.Fees + t.Fees,
                };

            case SecurityTransactionType.Sell:
            case SecurityTransactionType.DeliveryOut:
            {
                var sold = Math.Min(t.Quantity, p.Quantity);
                var costOfSold = p.Quantity == 0 ? 0 : p.CostBasis * sold / p.Quantity;
                var remaining = p.Quantity - sold;
                var closed = Math.Abs(remaining) < QuantityTolerance;
                var realized = t.Type == SecurityTransactionType.Sell ? t.Volume - t.Fees - costOfSold : 0;
                return p with
                {
                    Quantity = closed ? 0 : remaining,
                    CostBasis = closed ? 0 : p.CostBasis - costOfSold,
                    RealizedGain = p.RealizedGain + realized,
                    Fees = p.Fees + t.Fees,
                    Taxes = p.Taxes + t.Taxes,
                };
            }

            case SecurityTransactionType.Dividend:
                return p with { Dividends = p.Dividends + t.Amount, Taxes = p.Taxes + t.Taxes };

            case SecurityTransactionType.Fee:
                return p with { Fees = p.Fees + t.Amount };

            case SecurityTransactionType.Tax:
                return p with { Taxes = p.Taxes + t.Amount };

            case SecurityTransactionType.AdvanceLumpSum:
                return p with { Taxes = p.Taxes + t.Taxes };

            case SecurityTransactionType.Split when t.SplitRatio is { } ratio and > 0:
                return p with { Quantity = p.Quantity * ratio };

            default:
                return p;
        }
    }

    public static IEnumerable<SecurityTransaction> Ordered(IEnumerable<SecurityTransaction> transactions) =>
        transactions.OrderBy(t => t.Date).ThenBy(t => t.Id);
}
