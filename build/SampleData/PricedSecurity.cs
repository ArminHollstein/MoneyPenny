using MoneyPenny.Domain.Investments;

namespace MoneyPenny.SampleData;

/// <summary>Wertpapier mit erfundenem, wöchentlichem Kursverlauf (Random Walk mit leichtem Aufwärtstrend).</summary>
internal sealed class PricedSecurity
{
    private readonly List<(DateOnly Date, decimal Price)> _prices = [];

    public PricedSecurity(Security security, DateOnly from, DateOnly to, decimal startPrice, decimal weeklyVolatility, Random random)
    {
        Security = security;
        var price = startPrice;
        for (var date = from; date <= to; date = date.AddDays(7))
        {
            _prices.Add((date, price));
            var change = ((decimal)random.NextDouble() - 0.48m) * 2 * weeklyVolatility;
            price = Math.Max(1m, Math.Round(price * (1 + change), 2));
        }
        if (_prices[^1].Date != to)
        {
            _prices.Add((to, price));
        }
    }

    public Security Security { get; }

    /// <summary>Kursverlauf als Entitäten – erst nach dem Speichern des Wertpapiers möglich (Id nötig).</summary>
    public IEnumerable<SecurityPrice> CreatePrices() => _prices.Select(p => new SecurityPrice
    {
        SecurityId = Security.Id, Date = p.Date, Price = p.Price, Source = PriceSource.Manual,
    });

    public decimal PriceAt(DateOnly date) => _prices.LastOrDefault(p => p.Date <= date).Price is var price and > 0 ? price : _prices[0].Price;
}
