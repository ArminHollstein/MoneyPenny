using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Tests;

public class DepotGroupHistoryTests
{
    private static readonly DateOnly BuyDate = new(2026, 1, 15);

    private static SecurityTransaction Trade(SecurityTransactionType type, DateOnly date, decimal quantity, decimal price) =>
        new() { SecurityId = 1, Type = type, Date = date, Quantity = quantity, Price = price };

    private static SecurityPrice Price(DateOnly date, decimal price) => new() { SecurityId = 1, Date = date, Price = price };

    private static DepotGroupHistory History(params SecurityTransaction[] transactions) =>
        new(transactions, new PriceHistory([Price(new DateOnly(2026, 3, 1), 120m)]));

    [Fact]
    public void Between_ValuesWithLastKnownPrice_AndCostBeforeFirstPrice()
    {
        var chart = History(Trade(SecurityTransactionType.Buy, BuyDate, 10, 100)).Between(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.True(chart.IsDaily);
        Assert.Equal(31, chart.History.Count);
        Assert.Equal(1200m, chart.History[0].MarketValue);
        Assert.Equal(1000m, chart.History[0].CostBasis);
        // Ende Februar gab es noch keinen Kurs: bewertet mit dem Einstand.
        Assert.Equal(1000m, chart.Change!.Start.MarketValue);
        Assert.Equal(0m, chart.Change.NetInvested);
        Assert.Equal(200m, chart.Change.MarketGain);
    }

    [Fact]
    public void Between_BeforeFirstBuy_IsZero()
    {
        var chart = History(Trade(SecurityTransactionType.Buy, BuyDate, 10, 100)).Between(new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 31));

        Assert.All(chart.History, point => Assert.Equal(0m, point.MarketValue));
        Assert.Equal(0m, chart.Change!.Total);
    }

    [Fact]
    public void Between_AfterSale_CountsProceedsAsWithdrawn()
    {
        var history = History(
            Trade(SecurityTransactionType.Buy, BuyDate, 10, 100),
            Trade(SecurityTransactionType.Sell, new DateOnly(2026, 4, 10), 10, 130));

        var chart = history.Between(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 30));

        Assert.Equal(0m, chart.History[^1].MarketValue);
        Assert.Equal(-1300m, chart.Change!.NetInvested);
        Assert.Equal(300m, chart.Change.MarketGain);
    }

    [Fact]
    public void Between_LongPeriod_UsesMonthEnds()
    {
        var chart = History(Trade(SecurityTransactionType.Buy, BuyDate, 10, 100)).Between(new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30));

        Assert.False(chart.IsDaily);
        Assert.Equal(6, chart.History.Count);
        Assert.Equal(new DateOnly(2026, 1, 31), chart.History[0].Date);
    }

    [Fact]
    public void FirstDate_IsFirstTransaction_OrNullWithout()
    {
        Assert.Equal(BuyDate, History(Trade(SecurityTransactionType.Buy, BuyDate, 10, 100)).FirstDate);
        Assert.Null(History().FirstDate);
    }
}
