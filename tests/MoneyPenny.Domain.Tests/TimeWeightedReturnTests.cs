using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Tests;

public class TimeWeightedReturnTests
{
    private static int _id;

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, decimal quantity = 0, decimal price = 0,
        decimal amount = 0, decimal taxes = 0) =>
        new() { Id = ++_id, SecurityId = 1, Type = type, Date = DateOnly.Parse(date), Quantity = quantity, Price = price, Amount = amount, Taxes = taxes };

    private static PriceHistory Prices(params (string Date, decimal Price)[] prices) =>
        new(prices.Select(p => new SecurityPrice { Id = ++_id, SecurityId = 1, Date = DateOnly.Parse(p.Date), Price = p.Price }));

    private static DateOnly Day(string date) => DateOnly.Parse(date);

    [Fact]
    public void SingleBuy_ReturnIsPriceChange_AnnualizedAfterOneYear()
    {
        var txs = new[] { Tx(SecurityTransactionType.Buy, "2025-01-01", 10, 100m) };
        var prices = Prices(("2025-01-01", 100m), ("2026-01-01", 110m));

        var twr = TimeWeightedReturn.Calculate(txs, prices, Day("2025-01-01"), Day("2026-01-01"));

        Assert.Equal((0.1m, 0.1m, 365), (twr!.Total, twr.Annualized, twr.Days));
    }

    [Fact]
    public void TimingOfDeposits_DoesNotChangeTheReturn()
    {
        // Kurs verdoppelt sich, dann wird nachgekauft, dann halbiert er sich: Das Wertpapier steht wieder bei 100 – TWR 0 %,
        // obwohl der Anleger mit dem Nachkauf Geld verloren hat (eingezahlt 3.000, Wert 2.000).
        var txs = new[]
        {
            Tx(SecurityTransactionType.Buy, "2025-01-01", 10, 100m),
            Tx(SecurityTransactionType.Buy, "2025-07-01", 10, 200m),
        };
        var prices = Prices(("2025-01-01", 100m), ("2025-07-01", 200m), ("2026-01-01", 100m));

        var twr = TimeWeightedReturn.Calculate(txs, prices, Day("2025-01-01"), Day("2026-01-01"));

        Assert.Equal(0m, twr!.Total);
    }

    [Fact]
    public void NetDividends_CountAsReturn()
    {
        var txs = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-02", 10, 100m),
            Tx(SecurityTransactionType.Dividend, "2026-03-02", amount: 50m, taxes: 10m),
        };
        var prices = Prices(("2026-01-02", 100m), ("2026-03-02", 100m), ("2026-04-01", 100m));

        var twr = TimeWeightedReturn.Calculate(txs, prices, Day("2026-01-01"), Day("2026-04-01"));

        Assert.Equal((0.04m, (decimal?)null), (twr!.Total, twr.Annualized));
    }

    [Fact]
    public void SaleOfEverything_EndsTheMeasurement_LaterEmptyTimeIsNeutral()
    {
        var txs = new[]
        {
            Tx(SecurityTransactionType.Buy, "2026-01-02", 10, 100m),
            Tx(SecurityTransactionType.Sell, "2026-02-02", 10, 120m),
        };
        var prices = Prices(("2026-01-02", 100m), ("2026-02-02", 120m));

        var twr = TimeWeightedReturn.Calculate(txs, prices, Day("2026-01-01"), Day("2026-06-30"));

        Assert.Equal(0.2m, twr!.Total);
    }

    [Fact]
    public void StalePrice_HidesTheResult()
    {
        var txs = new[] { Tx(SecurityTransactionType.Buy, "2026-01-02", 10, 100m) };
        var prices = Prices(("2026-01-02", 100m));

        Assert.Null(TimeWeightedReturn.Calculate(txs, prices, Day("2026-01-01"), Day("2026-03-01")));
    }

    [Fact]
    public void NothingInvested_HasNoResult()
    {
        Assert.Null(TimeWeightedReturn.Calculate([], Prices(), Day("2026-01-01"), Day("2026-03-01")));
    }

    [Fact]
    public void PriceDateAt_ReturnsDateOfTheUsedPrice()
    {
        var prices = Prices(("2026-01-02", 100m), ("2026-01-09", 101m));

        Assert.Equal((Day("2026-01-02"), (DateOnly?)null), (prices.PriceDateAt(1, Day("2026-01-08")), prices.PriceDateAt(1, Day("2026-01-01"))));
    }
}
