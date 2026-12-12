using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>
/// Wertentwicklung eines Altersvorsorge-Vertrags: zählt zum Kontostand, ist aber weder Einnahme noch Ausgabe, keine Umbuchung
/// und kein Kandidat für die Umbuchungserkennung.
/// </summary>
public class PensionValuationTests
{
    private static readonly DateOnly Day = new(2026, 12, 31);

    private static async Task<(TestDatabase Db, int Giro, int Riester, int Valuation)> ArrangeAsync()
    {
        var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var riester = await db.CreateAccountAsync("Riester", 8000m, AccountType.Riester);
        var salary = (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == "Gehalt").Id;
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, giro, Day, null, 3000m, "Arbeitgeber", null, "Gehalt",
            null, null, [new SplitLine(3000m, salary)], [], ApplyRules: false));
        // Gleicher Betrag mit umgekehrtem Vorzeichen am selben Tag: sähe sonst wie eine Umbuchung aus.
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, giro, Day, null, -450m, "Händler", null, "Einkauf",
            null, null, [new SplitLine(-450m, null)], [], ApplyRules: false));

        await using var uow = db.Factory.Create();
        var valuation = Transaction.Create(riester, Day, 450m, "Standmitteilung", "Wertentwicklung", kind: TransactionKind.Valuation);
        uow.Transactions.Add(valuation);
        await uow.SaveChangesAsync();
        return (db, giro, riester, valuation.Id);
    }

    [Fact]
    public async Task Valuation_ChangesBalance_ButNotIncomeExpensesOrExcludedBookings()
    {
        var (db, _, riester, _) = await ArrangeAsync();
        await using var _db = db;

        var balances = (await new AccountService(db.Factory).GetSummariesAsync(false)).ToDictionary(s => s.Account.Id, s => s.Balance);
        Assert.Equal(8450m, balances[riester]);

        var reports = new CashflowReportService(db.Factory);
        var cashflow = await reports.GetCashflowAsync(Day.AddDays(-30), Day);
        Assert.Equal((3000m, 450m), (cashflow.Total.Income, cashflow.Total.Expenses));
        var excluded = await reports.GetExcludedAsync(Day.AddDays(-30), Day);
        Assert.Empty(excluded.TransactionIds);
        var invested = await reports.GetInvestedSavingsAsync(Day.AddDays(-30), Day);
        Assert.Equal(0m, invested.Total);
    }

    [Fact]
    public async Task Valuation_HasOwnTypeInListAndFilter_AndIsNoTransferCandidate()
    {
        var (db, _, _, valuation) = await ArrangeAsync();
        await using var _db = db;
        var service = new TransactionService(db.Factory);

        var found = Assert.Single((await service.QueryAsync(new TransactionFilter { Type = TransactionType.Valuation })).Items);
        Assert.Equal((valuation, TransactionListItemMapper.ValuationText, true), (found.Id, found.CategoryText, found.IsCategorized));
        Assert.DoesNotContain((await service.QueryAsync(new TransactionFilter { Type = TransactionType.Income })).Items, i => i.Id == valuation);
        Assert.DoesNotContain((await service.QueryAsync(new TransactionFilter { OnlyUncategorized = true })).Items, i => i.Id == valuation);
        Assert.Empty(await new TransferDetectionService(db.Factory).FindAsync(DateRange.All));
    }
}
