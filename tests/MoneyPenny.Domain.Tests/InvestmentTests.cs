using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class IsinTests
{
    [Theory]
    [InlineData("US0378331005")]          // Apple
    [InlineData("DE0005140008")]          // Deutsche Bank
    [InlineData("IE00B4L5Y983")]          // iShares Core MSCI World
    [InlineData(" ie00 b4l5 y983 ")]
    public void Valid(string isin) => Assert.True(Isin.TryNormalize(isin, out _));

    [Theory]
    [InlineData("US0378331006")]
    [InlineData("IE00B4L5Y984")]
    [InlineData("1234567890AB")]
    [InlineData("DE000514000")]
    [InlineData("")]
    public void Invalid(string isin) => Assert.False(Isin.TryNormalize(isin, out _));
}

public class PortfolioCalculatorTests
{
    private const int Etf = 1;
    private static int _id;

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, decimal qty = 0, decimal price = 0,
        decimal fees = 0, decimal taxes = 0, decimal amount = 0, decimal? ratio = null, int? security = Etf) => new()
    {
        Id = ++_id, Type = type, Date = DateOnly.Parse(date), Quantity = qty, Price = price, Fees = fees, Taxes = taxes,
        Amount = amount, SplitRatio = ratio, SecurityId = security,
    };

    [Fact]
    public void Buys_AverageCostIncludesFees()
    {
        var p = PortfolioCalculator.Calculate(
        [
            Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 100, fees: 5),
            Tx(SecurityTransactionType.Buy, "2025-02-10", 10, 120, fees: 5),
        ])[Etf];

        Assert.Equal((20m, 2210m, 110.5m), (p.Quantity, p.CostBasis, p.AverageCost));
    }

    [Fact]
    public void Sell_RealizesAgainstAverageCost_AndKeepsAverageForRest()
    {
        var p = PortfolioCalculator.Calculate(
        [
            Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 100),
            Tx(SecurityTransactionType.Buy, "2025-02-10", 10, 120),
            Tx(SecurityTransactionType.Sell, "2025-03-10", 5, 130, fees: 2, taxes: 10),
        ])[Etf];

        // Durchschnitt 110; Erlös 650 - 2 Gebühren - 550 Einstand = 98
        Assert.Equal((15m, 1650m, 110m, 98m, 10m), (p.Quantity, p.CostBasis, p.AverageCost, p.RealizedGain, p.Taxes));
    }

    [Fact]
    public void SellingEverything_ClosesPositionDespiteFractionalRest()
    {
        var p = PortfolioCalculator.Calculate(
        [
            Tx(SecurityTransactionType.Buy, "2025-01-10", 0.3333333m, 90),
            Tx(SecurityTransactionType.Buy, "2025-01-11", 0.6666667m, 90),
            Tx(SecurityTransactionType.Sell, "2025-01-12", 0.9999995m, 100),
        ])[Etf];

        Assert.Equal((0m, 0m), (p.Quantity, p.CostBasis));
        Assert.False(p.IsOpen);
    }

    [Fact]
    public void Split_ChangesQuantityNotCost()
    {
        var p = PortfolioCalculator.Calculate(
        [
            Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 400),
            Tx(SecurityTransactionType.Split, "2025-06-01", ratio: 4),
        ])[Etf];

        Assert.Equal((40m, 4000m, 100m), (p.Quantity, p.CostBasis, p.AverageCost));
    }

    [Fact]
    public void DividendsAndTaxes_AreTrackedSeparately()
    {
        var p = PortfolioCalculator.Calculate(
        [
            Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 100),
            Tx(SecurityTransactionType.Dividend, "2025-03-01", amount: 12.5m, taxes: 3.3m),
            Tx(SecurityTransactionType.AdvanceLumpSum, "2025-01-02", amount: 20m, taxes: 1.5m),
        ])[Etf];

        Assert.Equal((12.5m, 4.8m), (p.Dividends, p.Taxes));
    }

    [Fact]
    public void UpTo_IgnoresLaterTransactions_AndOrderIsByDate()
    {
        var txs = new[]
        {
            Tx(SecurityTransactionType.Sell, "2025-03-01", 5, 120),
            Tx(SecurityTransactionType.Buy, "2025-01-01", 10, 100),
        };

        Assert.Equal(10m, PortfolioCalculator.Calculate(txs, DateOnly.Parse("2025-02-01"))[Etf].Quantity);
        Assert.Equal(5m, PortfolioCalculator.Calculate(txs)[Etf].Quantity);
    }

    [Fact]
    public void Valuation()
    {
        var p = PortfolioCalculator.Calculate([Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 100)])[Etf];

        Assert.Equal((1250m, 250m, 0.25m), (p.MarketValue(125), p.UnrealizedGain(125), p.UnrealizedGainPercent(125)));
    }
}

public class SecurityTransactionCashTests
{
    private static int? Category(SystemCategoryKey key) => (int)key + 100;

    [Fact]
    public void Buy_IsNeutralTradeIncludingCosts()
    {
        var t = new SecurityTransaction { Type = SecurityTransactionType.Buy, Quantity = 2, Price = 50, Fees = 1.5m, SecurityId = 1 };

        Assert.Equal((-101.5m, TransactionKind.SecurityTrade), (t.CashAmount, t.CashKind));
        Assert.Null(Assert.Single(t.CashSplits(Category)).CategoryId);
    }

    [Fact]
    public void Dividend_SplitsGrossIncomeAndTax()
    {
        var t = new SecurityTransaction { Type = SecurityTransactionType.Dividend, Amount = 10, Taxes = 2.64m, SecurityId = 1 };

        Assert.Equal((7.36m, TransactionKind.Regular), (t.CashAmount, t.CashKind));
        Assert.Equal(
            [(10m, Category(SystemCategoryKey.Dividends)), (-2.64m, Category(SystemCategoryKey.CapitalGainsTax))],
            t.CashSplits(Category).Select(s => (s.Amount, s.CategoryId)));
    }

    [Theory]
    [InlineData(SecurityTransactionType.Split)]
    [InlineData(SecurityTransactionType.DeliveryIn)]
    [InlineData(SecurityTransactionType.DeliveryOut)]
    public void NoCash_ForNonMonetaryTransactions(SecurityTransactionType type) =>
        Assert.Null(new SecurityTransaction { Type = type, Quantity = 1, Price = 10 }.CashAmount);

    [Fact]
    public void Validate_RejectsMissingQuantityAndSecurity()
    {
        Assert.Throws<DomainException>(() => new SecurityTransaction { Type = SecurityTransactionType.Buy, SecurityId = 1 }.Validate());
        Assert.Throws<DomainException>(() => new SecurityTransaction { Type = SecurityTransactionType.Dividend, Amount = 5 }.Validate());
        new SecurityTransaction { Type = SecurityTransactionType.Fee, Amount = 5 }.Validate(); // Depotgebühr ohne Wertpapier ist erlaubt
    }
}

public class ReturnCalculatorTests
{
    [Fact]
    public void Xirr_OneYearTenPercent()
    {
        var irr = ReturnCalculator.Xirr([new(new DateOnly(2024, 1, 1), -1000m), new(new DateOnly(2024, 12, 31), 1100m)]);

        Assert.Equal(0.1, (double)irr!, 3);
    }

    [Fact]
    public void Xirr_SavingsPlanWithPartialYear()
    {
        // 2 x 1.000 € im Abstand eines halben Jahres, nach einem Jahr 2.100 € wert → etwa 6,6 % p. a.
        var irr = ReturnCalculator.Xirr(
        [
            new(new DateOnly(2024, 1, 1), -1000m),
            new(new DateOnly(2024, 7, 1), -1000m),
            new(new DateOnly(2025, 1, 1), 2100m),
        ]);

        Assert.InRange((double)irr!, 0.064, 0.068);
    }

    [Fact]
    public void Xirr_Loss()
    {
        var irr = ReturnCalculator.Xirr([new(new DateOnly(2024, 1, 1), -1000m), new(new DateOnly(2025, 1, 1), 800m)]);

        Assert.Equal(-0.2, (double)irr!, 3);
    }

    [Fact]
    public void Xirr_UndefinedWithoutReturns() =>
        Assert.Null(ReturnCalculator.Xirr([new(new DateOnly(2024, 1, 1), -1000m), new(new DateOnly(2024, 6, 1), -500m)]));

    [Fact]
    public void CashFlows_IncludeMarketValueAtValuationDate()
    {
        var flows = ReturnCalculator.CashFlows(
        [
            new SecurityTransaction { Type = SecurityTransactionType.Buy, Date = new DateOnly(2024, 1, 1), Quantity = 10, Price = 100, Fees = 5, SecurityId = 1 },
            new SecurityTransaction { Type = SecurityTransactionType.Dividend, Date = new DateOnly(2024, 6, 1), Amount = 20, Taxes = 5, SecurityId = 1 },
        ], new DateOnly(2025, 1, 1), 1200m);

        Assert.Equal([-1005m, 15m, 1200m], flows.Select(f => f.Amount));
    }
}

public class SavingsPlanTests
{
    [Fact]
    public void DueDates_ClampDayToMonthEnd()
    {
        var plan = new SavingsPlan { StartDate = new DateOnly(2025, 1, 31), DayOfMonth = 31, Interval = RecurrenceInterval.Monthly };

        Assert.Equal(
            [new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 31)],
            plan.DueDates(new DateOnly(2025, 4, 15)));
    }

    [Fact]
    public void DueDates_RespectEndAndQuarterlyInterval()
    {
        var plan = new SavingsPlan
        {
            StartDate = new DateOnly(2025, 1, 1), DayOfMonth = 15, Interval = RecurrenceInterval.Quarterly, EndDate = new DateOnly(2025, 8, 1),
        };

        Assert.Equal([new DateOnly(2025, 1, 15), new DateOnly(2025, 4, 15), new DateOnly(2025, 7, 15)], plan.DueDates(new DateOnly(2026, 1, 1)));
    }
}
