using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Tests;

public class PreciousMetalTaxFreedomTests
{
    private static SecurityTransaction Tx(SecurityTransactionType type, string date, decimal quantity, int id = 0, decimal? ratio = null) =>
        new() { Id = id, Type = type, Date = DateOnly.Parse(date), Quantity = quantity, SplitRatio = ratio };

    private static DateOnly Day(string date) => DateOnly.Parse(date);

    [Fact]
    public void TaxFreeFrom_IsTheDayAfterTheAnniversary()
    {
        Assert.Equal(Day("2026-03-02"), PreciousMetalTaxFreedom.TaxFreeFrom(Day("2025-03-01")));
        // Gibt es den Jahrestag nicht (29.02.), endet die Frist mit dem letzten Februartag.
        Assert.Equal(Day("2025-03-01"), PreciousMetalTaxFreedom.TaxFreeFrom(Day("2024-02-29")));
    }

    [Fact]
    public void Status_OnTheAnniversaryStillTaxable_NextDayFree()
    {
        var buy = new[] { Tx(SecurityTransactionType.DeliveryIn, "2025-03-01", 2) };

        var onAnniversary = PreciousMetalTaxFreedom.Status(buy, Day("2026-03-01"));
        var nextDay = PreciousMetalTaxFreedom.Status(buy, Day("2026-03-02"));

        Assert.Equal((2m, 0m, (DateOnly?)Day("2026-03-02")), (onAnniversary.Quantity, onAnniversary.TaxFreeQuantity, onAnniversary.AllTaxFreeFrom));
        Assert.True(nextDay.IsFullyTaxFree);
        Assert.Equal(2m, nextDay.TaxFreeQuantity);
    }

    [Fact]
    public void Status_SellsConsumeOldestFirst_RestIsPartlyFree()
    {
        var txs = new[]
        {
            Tx(SecurityTransactionType.Buy, "2024-01-10", 3, 1),
            Tx(SecurityTransactionType.Buy, "2026-06-01", 2, 2),
            Tx(SecurityTransactionType.Sell, "2026-07-01", 1, 3),
        };

        var status = PreciousMetalTaxFreedom.Status(txs, Day("2026-08-01"));

        Assert.Equal((4m, 2m, (DateOnly?)Day("2027-06-02")), (status.Quantity, status.TaxFreeQuantity, status.AllTaxFreeFrom));
        Assert.True(status.IsPartlyTaxFree);
    }

    [Fact]
    public void Status_LaterTransactionsAreIgnored_SplitScalesLots()
    {
        var txs = new[]
        {
            Tx(SecurityTransactionType.Buy, "2024-01-10", 1, 1),
            Tx(SecurityTransactionType.Split, "2024-06-01", 0, 2, ratio: 4),
            Tx(SecurityTransactionType.Sell, "2027-01-01", 4, 3),
        };

        var status = PreciousMetalTaxFreedom.Status(txs, Day("2026-01-01"));

        Assert.Equal((4m, 4m), (status.Quantity, status.TaxFreeQuantity));
    }

    private static SecurityTransaction Priced(SecurityTransactionType type, string date, decimal quantity, decimal price, int id, decimal fees = 0) =>
        new() { Id = id, Type = type, Date = DateOnly.Parse(date), Quantity = quantity, Price = price, Fees = fees };

    [Fact]
    public void Sales_OnlyPiecesWithinHoldingPeriodAreTaxable_FifoCost()
    {
        var txs = new[]
        {
            Priced(SecurityTransactionType.Buy, "2025-01-10", 3, 1000m, 1),
            Priced(SecurityTransactionType.Buy, "2026-06-01", 2, 1500m, 2, fees: 10m),
            Priced(SecurityTransactionType.Sell, "2026-07-01", 4, 2000m, 3, fees: 20m),
        };

        var sale = Assert.Single(PreciousMetalTaxFreedom.Sales(txs));

        // 3 Stück aus 2025 sind steuerfrei; 1 Stück aus 2026: Erlös (8.000 - 20) / 4 = 1.995 minus Einstand 1.505.
        Assert.Equal((1m, 490m, false), (sale.TaxableQuantity, sale.TaxableGain, sale.IsTaxFree));
    }

    [Fact]
    public void Sales_IgnoreDeliveryOut_AndFollowSplits()
    {
        var txs = new[]
        {
            Priced(SecurityTransactionType.Buy, "2026-01-10", 2, 1000m, 1),
            Priced(SecurityTransactionType.DeliveryOut, "2026-01-20", 1, 0m, 2),
            new SecurityTransaction { Id = 3, Type = SecurityTransactionType.Split, Date = Day("2026-02-01"), SplitRatio = 2 },
            Priced(SecurityTransactionType.Sell, "2026-03-01", 1, 600m, 4),
        };

        var sale = Assert.Single(PreciousMetalTaxFreedom.Sales(txs));

        Assert.Equal((4, 1m, 100m), (sale.Sale.Id, sale.TaxableQuantity, sale.TaxableGain));
    }

    [Fact]
    public void Sales_AfterOneYear_AreTaxFree()
    {
        var txs = new[] { Priced(SecurityTransactionType.Buy, "2024-05-01", 1, 1000m, 1), Priced(SecurityTransactionType.Sell, "2026-05-01", 1, 2500m, 2) };

        var sale = Assert.Single(PreciousMetalTaxFreedom.Sales(txs));

        Assert.Equal((true, 0m), (sale.IsTaxFree, sale.TaxableGain));
    }
}
