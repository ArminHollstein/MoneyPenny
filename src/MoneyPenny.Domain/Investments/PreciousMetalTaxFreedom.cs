namespace MoneyPenny.Domain.Investments;

/// <summary>Wie viel eines physischen Edelmetalls bereits länger als ein Jahr gehalten wird (privates Veräußerungsgeschäft, § 23 EStG).</summary>
/// <param name="AllTaxFreeFrom">Ab diesem Tag ist der ganze Bestand steuerfrei; <c>null</c>, wenn er es schon ist.</param>
public sealed record TaxFreeStatus(decimal Quantity, decimal TaxFreeQuantity, DateOnly? AllTaxFreeFrom)
{
    public bool IsFullyTaxFree => AllTaxFreeFrom is null;
    public bool IsPartlyTaxFree => TaxFreeQuantity > 0 && !IsFullyTaxFree;
}

/// <summary>Verkauf eines Edelmetalls; steuerpflichtig ist nur der Teil, der beim Verkauf höchstens ein Jahr gehalten wurde.</summary>
/// <param name="TaxableGain">Gewinn (negativ: Verlust) des steuerpflichtigen Teils: anteiliger Erlös nach Kosten minus Anschaffungskosten der verkauften Stücke (FIFO).</param>
public sealed record PreciousMetalSale(SecurityTransaction Sale, decimal TaxableQuantity, decimal TaxableGain)
{
    public bool IsTaxFree => TaxableQuantity == 0;
}

/// <summary>
/// Haltedauer je Einlieferung bzw. Kauf. Verkäufe verbrauchen die ältesten Stücke zuerst (FIFO), wie das Finanzamt es bei
/// privaten Veräußerungsgeschäften ansetzt. Eine Orientierung, keine Steuerberatung.
/// </summary>
public static class PreciousMetalTaxFreedom
{
    /// <summary>Die Frist beginnt am Tag nach der Anschaffung und endet mit Ablauf des Jahrestags; erst danach ist ein Verkauf steuerfrei.</summary>
    public static DateOnly TaxFreeFrom(DateOnly acquired) => acquired.AddYears(1).AddDays(1);

    /// <param name="transactions">Alle Vorgänge eines Wertpapiers (andere Arten werden ignoriert).</param>
    public static TaxFreeStatus Status(IEnumerable<SecurityTransaction> transactions, DateOnly asOf)
    {
        var lots = Replay(transactions.Where(t => t.Date <= asOf));
        var open = lots.Where(l => TaxFreeFrom(l.Date) > asOf).ToList();
        return new TaxFreeStatus(
            lots.Sum(l => l.Quantity),
            lots.Where(l => TaxFreeFrom(l.Date) <= asOf).Sum(l => l.Quantity),
            open.Count == 0 ? null : open.Max(l => TaxFreeFrom(l.Date)));
    }

    /// <summary>Alle Verkäufe eines Wertpapiers mit ihrem steuerpflichtigen Anteil; Auslieferungen sind keine Verkäufe.</summary>
    /// <param name="transactions">Alle Vorgänge eines Wertpapiers (andere Arten werden ignoriert).</param>
    public static IReadOnlyList<PreciousMetalSale> Sales(IEnumerable<SecurityTransaction> transactions)
    {
        var sales = new List<PreciousMetalSale>();
        Replay(transactions, (sale, consumed) =>
        {
            var taxable = consumed.Where(l => TaxFreeFrom(l.Date) > sale.Date).ToList();
            var quantity = taxable.Sum(l => l.Quantity);
            var netPerPiece = (sale.Volume - sale.Fees - sale.Taxes) / sale.Quantity;
            var gain = quantity * netPerPiece - taxable.Sum(l => l.Quantity * l.UnitCost);
            sales.Add(new PreciousMetalSale(sale, quantity, Math.Round(gain, 2, MidpointRounding.AwayFromZero)));
        });
        return sales;
    }

    /// <summary>Angeschaffte Stücke mit Datum und Anschaffungskosten je Stück (inkl. Nebenkosten, wie im Einstand).</summary>
    private sealed record Lot(DateOnly Date, decimal Quantity, decimal UnitCost);

    /// <summary>Spielt die Vorgänge nach FIFO ab; <paramref name="onSale"/> erhält je Verkauf die verbrauchten Stücke.</summary>
    private static List<Lot> Replay(IEnumerable<SecurityTransaction> transactions, Action<SecurityTransaction, IReadOnlyList<Lot>>? onSale = null)
    {
        var lots = new List<Lot>();
        foreach (var t in PortfolioCalculator.Ordered(transactions))
        {
            switch (t.Type)
            {
                case SecurityTransactionType.Buy or SecurityTransactionType.DeliveryIn when t.Quantity > 0:
                    lots.Add(new Lot(t.Date, t.Quantity, (t.Volume + t.Fees + t.Taxes) / t.Quantity));
                    break;
                case SecurityTransactionType.Sell or SecurityTransactionType.DeliveryOut:
                    var consumed = ConsumeOldest(lots, t.Quantity);
                    if (t.Type == SecurityTransactionType.Sell && t.Quantity > 0)
                    {
                        onSale?.Invoke(t, consumed);
                    }
                    break;
                case SecurityTransactionType.Split when t.SplitRatio is { } ratio and > 0:
                    lots = lots.Select(l => l with { Quantity = l.Quantity * ratio, UnitCost = l.UnitCost / ratio }).ToList();
                    break;
            }
        }
        return lots;
    }

    private static List<Lot> ConsumeOldest(List<Lot> lots, decimal quantity)
    {
        var consumed = new List<Lot>();
        while (quantity > 0 && lots.Count > 0)
        {
            var taken = Math.Min(quantity, lots[0].Quantity);
            quantity -= taken;
            consumed.Add(lots[0] with { Quantity = taken });
            if (taken >= lots[0].Quantity)
            {
                lots.RemoveAt(0);
            }
            else
            {
                lots[0] = lots[0] with { Quantity = lots[0].Quantity - taken };
            }
        }
        return consumed;
    }
}
