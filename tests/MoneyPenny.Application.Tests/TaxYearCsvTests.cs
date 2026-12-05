using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Tests;

public class TaxYearCsvTests
{
    private static TaxYearReport Report() => new(
        2026,
        [new TaxCategoryTotal(1, "Haushalt; Handwerker", "#111111", CategoryDirection.Expense, 1234.5m, [1, 2])],
        new CapitalIncomeSummary(12m, 3m, 100m, 0m, 26.5m),
        null,
        [new TaxExemptionView(1, "ING", 2026, 1000m, 12m)],
        [new PreciousMetalSaleView(
            new PreciousMetalSale(new SecurityTransaction { Date = new DateOnly(2026, 3, 1), Quantity = 1 }, 1m, 200m), "Maple Leaf", "Tresor")]);

    [Fact]
    public void Build_WritesGermanFormatWithBlocksAndEscaping()
    {
        var lines = TaxYearCsv.Build(Report()).Split(Environment.NewLine);

        Assert.Equal("Steuer-Jahresübersicht 2026", lines[0]);
        Assert.Contains("\"Haushalt; Handwerker\";Ausgabe;1234,50", lines);
        Assert.Contains("Summe;115,00", lines);
        Assert.Contains("Einbehaltene Steuern (abzüglich Erstattungen);26,50", lines);
        Assert.Contains("ING;1000,00;12,00;988,00", lines);
        Assert.Contains("01.03.2026;Maple Leaf;Tresor;1;200,00", lines);
    }
}
