using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>
/// Beiträge vom Girokonto, erkannt an der Vertragsnummer, werden nachträglich zu Umbuchungen auf den Vertrag; die
/// Wertentwicklung zur Standmitteilung wird dabei neu berechnet.
/// </summary>
public class PensionContributionTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly YearEnd = new(2026, 12, 31);

    [Fact]
    public async Task Contributions_BecomeTransfers_AndValuationShrinksToRealGrowth()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 5000m, openingDate: Start);
        var riester = await new AccountService(db.Factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null, "EUR",
            8000m, Start, null, new DateOnly(2050, 1, 1), null, null, ContractNumber: "RV-123 456/7"));
        var transactions = new TransactionService(db.Factory);
        for (var month = 1; month <= 12; month++)
        {
            await transactions.SaveAsync(new TransactionDraft(null, giro, new DateOnly(2026, month, 1), null, -100m, "Muster Versicherung AG",
                null, $"Beitrag Vertrag RV1234567 {month:00}/2026", "Lastschrift", null, [new SplitLine(-100m, null)], [], ApplyRules: false));
        }
        // Mitteilung zuerst erfasst: ohne bekannte Beiträge steckt alles in der Wertentwicklung.
        var pension = new PensionService(db.Factory);
        Assert.Equal(1650m, await pension.RecordStatementAsync(riester, YearEnd, 9650m));

        var detection = new TransferDetectionService(db.Factory);
        var missing = await detection.FindMissingCounterpartsAsync(DateRange.All);
        Assert.Equal(12, missing.Count);
        Assert.All(missing, m => Assert.Equal(riester, m.TargetAccountId));
        await detection.CreateCounterpartsAsync(missing.Select(m => m.TransactionId).ToList());

        Assert.Equal(450m, (await pension.GetStatementsAsync(riester)).Single().Valuation);
        var balances = (await new AccountService(db.Factory).GetSummariesAsync(false)).ToDictionary(s => s.Account.Id, s => s.Balance);
        Assert.Equal((3800m, 9650m), (balances[giro], balances[riester]));
        var cashflow = await new CashflowReportService(db.Factory).GetCashflowAsync(Start, YearEnd);
        Assert.Equal(0m, cashflow.Total.Expenses);
        var invested = await new CashflowReportService(db.Factory).GetInvestedSavingsAsync(Start, YearEnd, new HashSet<int> { giro });
        Assert.Equal(1200m, invested.Total);
    }

    [Fact]
    public async Task DeletingContributionTransfer_MovesItBackIntoTheValuation()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 5000m, openingDate: Start);
        var riester = await db.CreateAccountAsync("Riester", 8000m, AccountType.Riester, Start);
        var transactions = new TransactionService(db.Factory);
        var ids = await transactions.SaveTransferAsync(new TransferDraft(null, giro, riester, new DateOnly(2026, 3, 1), 100m, "Beitrag"));
        var pension = new PensionService(db.Factory);
        Assert.Equal(400m, await pension.RecordStatementAsync(riester, YearEnd, 8500m));

        await transactions.DeleteAsync(ids[0]);

        Assert.Equal(500m, (await pension.GetStatementsAsync(riester)).Single().Valuation);
    }

    [Fact]
    public async Task ContractNumber_IsKeptOnlyForPensionAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var accounts = new AccountService(db.Factory);
        var riester = await accounts.SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null, "EUR", 0m, Start, null, null,
            null, null, ContractNumber: "  RV-1  "));
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var savings = await accounts.SaveAsync(new AccountDraft(null, "Tagesgeld", bankId, AccountType.Savings, null, "EUR", 0m, Start, null, null,
            null, null, ContractNumber: "123456"));

        Assert.Equal("RV-1", (await accounts.GetAsync(riester))!.ContractNumber);
        Assert.Null((await accounts.GetAsync(savings))!.ContractNumber);
    }
}
