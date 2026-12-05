using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class TaxYearReportIntegrationTests
{
    private static TransactionDraft Booking(int accountId, decimal amount, int? categoryId, DateOnly date) =>
        new(null, accountId, date, null, amount, "Empfänger", null, "Zweck", null, null, [new SplitLine(amount, categoryId)], []);

    [Fact]
    public async Task TaxYear_IncludesArchivedAccounts_InterestDividendsAndExemption()
    {
        await using var db = await TestDatabase.CreateAsync();
        var categories = new CategoryService(db.Factory);
        var hierarchy = await categories.GetHierarchyAsync();
        var spenden = hierarchy.All.First(c => c.Name == "Spenden");
        var zinsen = hierarchy.All.First(c => c.SystemKey == SystemCategoryKey.Interest);
        await categories.SaveAsync(new CategoryDraft(spenden.Id, spenden.Name, spenden.ParentId, spenden.Direction, spenden.IsFixedCost, spenden.Color,
            IsTaxRelevant: true));

        var giro = await db.CreateAccountAsync("Girokonto", 1000m, openingDate: new DateOnly(2025, 1, 1));
        var alt = await db.CreateAccountAsync("Altes Konto", 0m, openingDate: new DateOnly(2025, 1, 1));
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Booking(giro, -50m, spenden.Id, new DateOnly(2026, 5, 1)));
        await transactions.SaveAsync(Booking(alt, -100m, spenden.Id, new DateOnly(2026, 2, 1)));
        await transactions.SaveAsync(Booking(giro, -999m, spenden.Id, new DateOnly(2025, 12, 31)));
        await transactions.SaveAsync(Booking(giro, 3m, zinsen.Id, new DateOnly(2026, 12, 30)));
        await new AccountService(db.Factory).SetArchivedAsync(alt, true);

        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var depot = await new DepotService(db.Factory).SaveAsync(new DepotDraft(null, "Depot", bankId, "1", giro));
        var etf = await new SecurityService(db.Factory).SaveAsync(new SecurityDraft(null, "Welt-ETF", "IE00B4L5Y983", null, SecurityType.Etf,
            AssetClass.Equities, DistributionPolicy.Distributing, "EUR", null));
        var depotTransactions = new SecurityTransactionService(db.Factory);
        await depotTransactions.SaveAsync(new SecurityTransactionDraft(null, depot, etf, SecurityTransactionType.Buy, new DateOnly(2026, 1, 15),
            10, 50m, 0, 0, 0, null, null, null));
        await depotTransactions.SaveAsync(new SecurityTransactionDraft(null, depot, etf, SecurityTransactionType.Dividend, new DateOnly(2026, 6, 20),
            0, 0, 12m, 0, 0, null, 12m, null));
        await new SavingsPlanService(db.Factory).SaveExemptionAsync(bankId, 2026, 1000m);

        var report = await new TaxYearReportService(db.Factory).GetAsync(2026);

        var spendenTotal = Assert.Single(report.Categories);
        Assert.Equal(("Spenden", 150m, 2), (spendenTotal.Path, spendenTotal.Amount, spendenTotal.TransactionIds.Count));
        Assert.Equal((12m, 3m, (int?)zinsen.Id), (report.CapitalIncome.Dividends, report.CapitalIncome.Interest, report.InterestCategoryId));
        var exemption = Assert.Single(report.Exemptions);
        Assert.Equal((1000m, 12m), (exemption.Amount, exemption.Used));
        Assert.Empty(report.PreciousMetalSales);
    }
}
