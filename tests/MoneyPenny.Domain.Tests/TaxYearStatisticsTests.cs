using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class TaxYearStatisticsTests
{
    private const int Haushalt = 1, Handwerker = 2, Lebensmittel = 3, Zinsen = 4, Etf = 10, Goldmuenze = 11;

    private static readonly CategoryClassifier Classifier = new(new CategoryHierarchy(
    [
        new Category { Id = Haushalt, Name = "Haushalt", IsTaxRelevant = true, Color = "#111111" },
        new Category { Id = Handwerker, Name = "Handwerker", ParentId = Haushalt },
        new Category { Id = Lebensmittel, Name = "Lebensmittel" },
        new Category { Id = Zinsen, Name = "Zinsen", Direction = CategoryDirection.Income, SystemKey = SystemCategoryKey.Interest },
    ]));

    private static int _id;

    private static ReportEntry Entry(string date, decimal amount, int? category) =>
        new(++_id, 1, DateOnly.Parse(date), amount, category, "Gegenpartei");

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, int security = Etf, decimal quantity = 0, decimal price = 0,
        decimal amount = 0, decimal taxes = 0, int depot = 1) =>
        new()
        {
            Id = ++_id, DepotId = depot, SecurityId = security, Type = type, Date = DateOnly.Parse(date),
            Quantity = quantity, Price = price, Amount = amount, Taxes = taxes,
        };

    private static bool IsPreciousMetal(int securityId) => securityId == Goldmuenze;

    [Fact]
    public void CategoryTotals_OnlyTaxRelevant_PerBookedCategory_RefundsReduce()
    {
        var entries = new[]
        {
            Entry("2026-03-01", -300m, Handwerker),
            Entry("2026-04-01", 20m, Handwerker),
            Entry("2026-05-01", -50m, Haushalt),
            Entry("2026-05-02", -100m, Lebensmittel),
        };

        var totals = TaxYearStatistics.CategoryTotals(entries, Classifier);

        Assert.Equal([("Haushalt › Handwerker", 280m, 2), ("Haushalt", 50m, 1)], totals.Select(t => (t.Path, t.Amount, t.TransactionIds.Count)));
    }

    [Fact]
    public void CapitalIncome_SumsYear_RealizedGainsOnlyFromThisYear_WithoutPreciousMetal()
    {
        var entries = new[] { Entry("2026-12-31", 12.5m, Zinsen), Entry("2026-06-01", -40m, Lebensmittel) };
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2025-01-10", quantity: 10, price: 100m),
            Tx(SecurityTransactionType.Sell, "2025-06-01", quantity: 2, price: 110m),
            Tx(SecurityTransactionType.Dividend, "2025-12-01", amount: 10m),
            Tx(SecurityTransactionType.Sell, "2026-02-01", quantity: 5, price: 120m, taxes: 20m),
            Tx(SecurityTransactionType.Dividend, "2026-03-01", amount: 30m, taxes: 7m),
            Tx(SecurityTransactionType.AdvanceLumpSum, "2026-01-02", amount: 15m, taxes: 4m),
            Tx(SecurityTransactionType.Tax, "2026-04-01", amount: -5m),
            Tx(SecurityTransactionType.Buy, "2026-01-05", Goldmuenze, quantity: 1, price: 1000m, depot: 2),
            Tx(SecurityTransactionType.Sell, "2026-02-05", Goldmuenze, quantity: 1, price: 1100m, depot: 2),
        };

        var income = TaxYearStatistics.CapitalIncome(2026, entries, Classifier, Zinsen, transactions, IsPreciousMetal);

        // Verkauf 2026: 5 × 120 − 5 × Ø-Einstand 100 = 100; der Verkauf aus 2025 zählt nicht mit.
        Assert.Equal((30m, 12.5m, 100m, 15m, 26m), (income.Dividends, income.Interest, income.RealizedGains, income.AdvanceLumpSum, income.TaxesPaid));
        Assert.Equal(157.5m, income.Total);
    }

    [Fact]
    public void CapitalIncome_WithoutInterestCategory_HasNoInterest()
    {
        var income = TaxYearStatistics.CapitalIncome(2026, [Entry("2026-01-01", 5m, Zinsen)], Classifier, null, [], IsPreciousMetal);

        Assert.Equal(0m, income.Interest);
    }

    [Fact]
    public void PreciousMetalSales_OnlyMetalsAndOnlyThisYear()
    {
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2025-11-01", Goldmuenze, quantity: 2, price: 1000m),
            Tx(SecurityTransactionType.Sell, "2025-12-01", Goldmuenze, quantity: 1, price: 1050m),
            Tx(SecurityTransactionType.Sell, "2026-03-01", Goldmuenze, quantity: 1, price: 1200m),
            Tx(SecurityTransactionType.Buy, "2026-01-01", quantity: 1, price: 100m),
            Tx(SecurityTransactionType.Sell, "2026-02-01", quantity: 1, price: 150m),
        };

        var sale = Assert.Single(TaxYearStatistics.PreciousMetalSales(2026, transactions, IsPreciousMetal));

        Assert.Equal((new DateOnly(2026, 3, 1), 1m, 200m), (sale.Sale.Date, sale.TaxableQuantity, sale.TaxableGain));
    }
}
