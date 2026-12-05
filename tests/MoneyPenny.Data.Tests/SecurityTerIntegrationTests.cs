using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Data.Tests;

public class SecurityTerIntegrationTests
{
    private static SecurityDraft Etf(string name, string isin, decimal? ter, SecurityType type = SecurityType.Etf) =>
        new(null, name, isin, null, type, AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null, TerPercent: ter);

    [Fact]
    public async Task Ter_IsSavedWithFourDecimals_AndDroppedForTypesWithoutTer()
    {
        await using var db = await TestDatabase.CreateAsync();
        var securities = new SecurityService(db.Factory);

        var etf = await securities.SaveAsync(Etf("Welt-ETF", "IE00B4L5Y983", 0.0725m));
        var stock = await securities.SaveAsync(Etf("Muster AG", "DE0007164600", 0.5m, SecurityType.Stock));

        Assert.Equal((0.0725m, (decimal?)null), ((await securities.GetAsync(etf))!.TerPercent, (await securities.GetAsync(stock))!.TerPercent));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(10.5)]
    public async Task Ter_OutOfRange_IsRejected(double ter)
    {
        await using var db = await TestDatabase.CreateAsync();

        await Assert.ThrowsAsync<DomainException>(() => new SecurityService(db.Factory).SaveAsync(Etf("Welt-ETF", "IE00B4L5Y983", (decimal)ter)));
    }

    [Fact]
    public async Task DepotSummary_SumsAnnualTerCosts_AndCountsFundsWithoutTer()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Girokonto", 100_000m, openingDate: new DateOnly(2025, 1, 1));
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var depot = await new DepotService(db.Factory).SaveAsync(new DepotDraft(null, "Depot", bankId, "1", giro));
        var securities = new SecurityService(db.Factory);
        var withTer = await securities.SaveAsync(Etf("Welt-ETF", "IE00B4L5Y983", 0.2m));
        var withoutTer = await securities.SaveAsync(Etf("Schwellenländer-ETF", "IE00BKM4GZ66", null));
        var transactions = new SecurityTransactionService(db.Factory);
        foreach (var id in new[] { withTer, withoutTer })
        {
            await transactions.SaveAsync(new SecurityTransactionDraft(null, depot, id, SecurityTransactionType.Buy, new DateOnly(2025, 1, 2),
                10, 1000m, 0, 0, 0, null, null, null));
        }

        var summary = Assert.Single(await new DepotService(db.Factory).GetSummariesAsync(new DateOnly(2025, 6, 1)));

        // 10 Stück × 1.000 € (ohne Kurs mit dem Einstand bewertet) × 0,2 % = 20 €
        Assert.Equal((true, 20m, 1), (summary.HasTerCosts, summary.AnnualTerCosts, summary.PositionsWithoutTer));
    }
}
