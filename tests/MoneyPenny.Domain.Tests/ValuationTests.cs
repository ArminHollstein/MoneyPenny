using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class ValuationScheduleTests
{
    [Fact]
    public void Dates_UpToThreeMonths_AreDaily()
    {
        var dates = ValuationSchedule.Dates(DateOnly.Parse("2026-08-01"), DateOnly.Parse("2026-10-31")); // 92 Tage

        Assert.Equal(92, dates.Count);
        Assert.Equal(DateOnly.Parse("2026-08-01"), dates[0]);
        Assert.Equal(DateOnly.Parse("2026-10-31"), dates[^1]);
    }

    [Fact]
    public void Dates_LongerRanges_AreMonthEnds_EndingWithTheRange()
    {
        var dates = ValuationSchedule.Dates(DateOnly.Parse("2026-01-01"), DateOnly.Parse("2026-11-20"));

        Assert.Equal(11, dates.Count);
        Assert.Equal(DateOnly.Parse("2026-01-31"), dates[0]);
        Assert.Equal(DateOnly.Parse("2026-02-28"), dates[1]);
        Assert.Equal(DateOnly.Parse("2026-11-20"), dates[^1]);
    }

    [Fact]
    public void Dates_EmptyWhenEndBeforeStart()
    {
        Assert.Empty(ValuationSchedule.Dates(DateOnly.Parse("2026-12-01"), DateOnly.Parse("2026-11-20")));
    }
}

public class DepotChangeTests
{
    private const int Etf = 1;
    private static int _id;

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, decimal qty = 0, decimal price = 0, decimal fees = 0,
        decimal amount = 0) => new()
    {
        Id = ++_id, Type = type, Date = DateOnly.Parse(date), Quantity = qty, Price = price, Fees = fees, Amount = amount, SecurityId = Etf,
    };

    private static SecurityPrice Price(string date, decimal price) => new() { SecurityId = Etf, Date = DateOnly.Parse(date), Price = price };

    private static readonly SecurityTransaction[] Transactions =
    [
        Tx(SecurityTransactionType.Buy, "2026-01-10", 10, 100, fees: 5),
        Tx(SecurityTransactionType.Buy, "2026-02-15", 5, 120, fees: 5),
        Tx(SecurityTransactionType.Dividend, "2026-02-20", amount: 30),
        Tx(SecurityTransactionType.Sell, "2026-03-10", 5, 130, fees: 5),
    ];

    private static readonly PriceHistory Prices = new([Price("2026-01-31", 110), Price("2026-02-28", 120), Price("2026-03-31", 130)]);

    [Fact]
    public void ChangeBetween_SplitsPurchasesFromMarketGain()
    {
        var change = DepotHistory.ChangeBetween(Transactions, Prices, DateOnly.Parse("2026-02-01"), DateOnly.Parse("2026-02-28"));

        Assert.Equal((1100m, 1800m), (change.Start.MarketValue, change.End.MarketValue));
        Assert.Equal(605m, change.NetInvested); // Kauf samt Gebühr; die Dividende fließt aufs Konto
        Assert.Equal(95m, change.MarketGain); // +100 Kursanstieg der alten Stücke, −5 Kaufgebühr
    }

    [Fact]
    public void ChangeBetween_SaleCountsAsWithdrawal_NotAsLoss()
    {
        var change = DepotHistory.ChangeBetween(Transactions, Prices, DateOnly.Parse("2026-03-01"), DateOnly.Parse("2026-03-31"));

        Assert.Equal(-500m, change.Total);
        Assert.Equal(-645m, change.NetInvested);
        Assert.Equal(145m, change.MarketGain); // +150 Kursanstieg, −5 Verkaufsgebühr
    }

    [Fact]
    public void ChangeBetween_BeforeFirstPurchase_StartsAtZero()
    {
        var change = DepotHistory.ChangeBetween(Transactions, Prices, DateOnly.Parse("2026-01-01"), DateOnly.Parse("2026-01-31"));

        Assert.Equal(0m, change.Start.MarketValue);
        Assert.Equal((1005m, 95m), (change.NetInvested, change.MarketGain));
    }

    [Fact]
    public void DividendsBetween_CountsOnlyTheRange()
    {
        Assert.Equal(30m, DividendStatistics.Between(Transactions, DateOnly.Parse("2026-02-20"), DateOnly.Parse("2026-02-20")));
        Assert.Equal(0m, DividendStatistics.Between(Transactions, DateOnly.Parse("2026-03-01"), DateOnly.Parse("2026-12-31")));
    }
}

public class SecurityTransactionFilterTests
{
    private static int _id;

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, int? security = 1) =>
        new() { Id = ++_id, Type = type, Date = DateOnly.Parse(date), SecurityId = security };

    private static readonly SecurityTransaction[] All =
    [
        Tx(SecurityTransactionType.Buy, "2026-01-10"),
        Tx(SecurityTransactionType.Buy, "2026-02-10", security: 2),
        Tx(SecurityTransactionType.Sell, "2026-03-10"),
        Tx(SecurityTransactionType.Dividend, "2026-03-15", security: 2),
        Tx(SecurityTransactionType.Fee, "2026-03-20", security: null),
        Tx(SecurityTransactionType.Tax, "2026-03-21", security: null),
        Tx(SecurityTransactionType.AdvanceLumpSum, "2026-03-22"),
        Tx(SecurityTransactionType.DeliveryIn, "2026-04-01"),
        Tx(SecurityTransactionType.DeliveryOut, "2026-04-02"),
        Tx(SecurityTransactionType.Split, "2026-04-03"),
    ];

    private static DateRange Range(string from, string to) => new(DateOnly.Parse(from), DateOnly.Parse(to));

    private static List<SecurityTransaction> Apply(SecurityTransactionFilter filter) => All.Where(filter.Matches).ToList();

    [Fact]
    public void Range_LimitsByDate_InclusiveBounds()
    {
        Assert.Equal(2, Apply(new SecurityTransactionFilter(Range("2026-01-10", "2026-02-10"))).Count);
        Assert.Equal(All.Length, Apply(new SecurityTransactionFilter(DateRange.All)).Count);
    }

    [Fact]
    public void Security_KeepsOnlyThatSecurity_AndExcludesDepotWideBookings()
    {
        var result = Apply(new SecurityTransactionFilter(DateRange.All, SecurityId: 2));

        Assert.Equal([SecurityTransactionType.Buy, SecurityTransactionType.Dividend], result.Select(t => t.Type));
    }

    [Theory]
    [InlineData(SecurityTransactionGroup.Buy, 2)]
    [InlineData(SecurityTransactionGroup.Sell, 1)]
    [InlineData(SecurityTransactionGroup.Dividend, 1)]
    [InlineData(SecurityTransactionGroup.Fee, 1)]
    [InlineData(SecurityTransactionGroup.Tax, 2)] // Steuer und Vorabpauschale
    [InlineData(SecurityTransactionGroup.Delivery, 2)]
    [InlineData(SecurityTransactionGroup.Split, 1)]
    [InlineData(SecurityTransactionGroup.Any, 10)]
    public void Group_MatchesRelatedTypes(SecurityTransactionGroup group, int expected)
    {
        Assert.Equal(expected, Apply(new SecurityTransactionFilter(DateRange.All, Group: group)).Count);
    }

    [Fact]
    public void Criteria_Combine()
    {
        var result = Apply(new SecurityTransactionFilter(Range("2026-03-01", "2026-12-31"), SecurityId: 1, Group: SecurityTransactionGroup.Sell));

        Assert.Equal(SecurityTransactionType.Sell, Assert.Single(result).Type);
    }
}

public class PriceChartShortcutTests
{
    private static readonly DateOnly Today = DateOnly.Parse("2026-11-20");

    [Fact]
    public void ForPriceChart_ResolvesRollingRanges_AndSinceFirstTrade()
    {
        var resolved = PeriodShortcuts.ForPriceChart().ToDictionary(s => s.Label, s => s.Resolve(Today, DateOnly.Parse("2025-03-05")));

        Assert.Equal(new DateRange(DateOnly.Parse("2026-10-20"), Today), resolved["1 Monat"]);
        Assert.Equal(new DateRange(DateOnly.Parse("2026-05-20"), Today), resolved["6 Monate"]);
        Assert.Equal(new DateRange(DateOnly.Parse("2025-11-20"), Today), resolved["1 Jahr"]);
        Assert.Equal(new DateRange(DateOnly.Parse("2023-11-20"), Today), resolved["3 Jahre"]);
        Assert.Equal(new DateRange(DateOnly.Parse("2025-03-05"), Today), resolved["Seit Kauf"]);
    }

    [Fact]
    public void SinceFirstBooking_WithoutTrade_FallsBackToLastYear()
    {
        Assert.Equal(new DateRange(DateOnly.Parse("2025-11-20"), Today), new SinceFirstBookingShortcut("Seit Kauf").Resolve(Today, null));
    }
}
