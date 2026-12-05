namespace MoneyPenny.Domain.Investments;

/// <summary>Zahlung aus Sicht des Anlegers: negativ = eingezahlt, positiv = zurückerhalten.</summary>
public readonly record struct CashFlow(DateOnly Date, decimal Amount);

/// <summary>Renditekennzahlen für Depots und Positionen.</summary>
public static class ReturnCalculator
{
    private const int MaxIterations = 200;
    private const double Tolerance = 1e-9;

    /// <summary>
    /// Zahlungsströme einer Depot-Historie für die IRR: Käufe/Einlieferungen als Einzahlung,
    /// Verkäufe und Dividenden (netto) als Rückfluss, Gebühren und Steuern als Einzahlung.
    /// Der aktuelle Depotwert kommt als letzter Rückfluss zum Stichtag hinzu.
    /// </summary>
    public static IReadOnlyList<CashFlow> CashFlows(IEnumerable<SecurityTransaction> transactions, DateOnly asOf, decimal marketValue)
    {
        var flows = new List<CashFlow>();
        foreach (var t in PortfolioCalculator.Ordered(transactions).Where(t => t.Date <= asOf))
        {
            var amount = t.Type switch
            {
                SecurityTransactionType.DeliveryIn => -(t.Volume + t.Fees),
                SecurityTransactionType.DeliveryOut => t.Volume,
                _ => t.CashAmount ?? 0,
            };
            if (amount != 0)
            {
                flows.Add(new CashFlow(t.Date, amount));
            }
        }
        if (marketValue != 0)
        {
            flows.Add(new CashFlow(asOf, marketValue));
        }
        return flows;
    }

    /// <summary>
    /// Interner Zinsfuß p. a. (XIRR, Tage/365). Berücksichtigt, wann wie viel Geld investiert war –
    /// bei Sparplänen deutlich aussagekräftiger als Gewinn/Einstand. <c>null</c>, wenn nicht bestimmbar
    /// (z. B. nur Einzahlungen oder Zeitraum unter einem Tag).
    /// </summary>
    public static decimal? Xirr(IReadOnlyList<CashFlow> flows)
    {
        if (flows.Count < 2 || !flows.Any(f => f.Amount < 0) || !flows.Any(f => f.Amount > 0))
        {
            return null;
        }
        var start = flows.Min(f => f.Date);
        if (flows.Max(f => f.Date).DayNumber - start.DayNumber < 1)
        {
            return null;
        }

        var points = flows.Select(f => ((f.Date.DayNumber - start.DayNumber) / 365.0, (double)f.Amount)).ToList();
        double Npv(double rate) => points.Sum(p => p.Item2 / Math.Pow(1 + rate, p.Item1));

        // Bisektion zwischen -99,99 % und +1.000.000 % – robust, auch wo Newton springt.
        double low = -0.9999, high = 10_000;
        double npvLow = Npv(low), npvHigh = Npv(high);
        if (Math.Sign(npvLow) == Math.Sign(npvHigh))
        {
            return null;
        }
        for (var i = 0; i < MaxIterations; i++)
        {
            var mid = (low + high) / 2;
            var npvMid = Npv(mid);
            if (Math.Abs(npvMid) < Tolerance || (high - low) / 2 < Tolerance)
            {
                return (decimal)Math.Round(mid, 6);
            }
            if (Math.Sign(npvMid) == Math.Sign(npvLow))
            {
                (low, npvLow) = (mid, npvMid);
            }
            else
            {
                high = mid;
            }
        }
        return (decimal)Math.Round((low + high) / 2, 6);
    }

    /// <summary>Gesamtrendite ohne Zeitbezug: (Gewinn inkl. Dividenden) / eingesetztes Kapital.</summary>
    public static decimal? SimpleReturn(decimal invested, decimal totalGain) => invested == 0 ? null : totalGain / invested;
}
