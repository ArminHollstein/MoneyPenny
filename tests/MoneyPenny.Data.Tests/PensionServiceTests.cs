using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Standmitteilungen erfassen, ersetzen, nachtragen und löschen – die Wertentwicklungen folgen jeweils.</summary>
public class PensionServiceTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly MidYear = new(2026, 6, 30);
    private static readonly DateOnly YearEnd = new(2026, 12, 31);

    private static async Task<(TestDatabase Db, int Riester)> ArrangeAsync()
    {
        var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 5000m, openingDate: Start);
        var riester = await db.CreateAccountAsync("Riester", 8000m, AccountType.Riester, Start);
        var transactions = new TransactionService(db.Factory);
        for (var month = 1; month <= 12; month++)
        {
            await transactions.SaveTransferAsync(new TransferDraft(null, giro, riester, new DateOnly(2026, month, 1), 100m, "Riester-Beitrag"));
        }
        return (db, riester);
    }

    private static async Task<decimal> BalanceAsync(TestDatabase db, int accountId) =>
        (await new AccountService(db.Factory).GetSummariesAsync(false)).Single(s => s.Account.Id == accountId).Balance;

    [Fact]
    public async Task Record_BooksValuation_AndBalanceEqualsStatement()
    {
        var (db, riester) = await ArrangeAsync();
        await using var _ = db;
        var service = new PensionService(db.Factory);

        var valuation = await service.RecordStatementAsync(riester, YearEnd, 9650m);

        Assert.Equal(450m, valuation);
        Assert.Equal(9650m, await BalanceAsync(db, riester));
        var statement = Assert.Single(await service.GetStatementsAsync(riester));
        Assert.Equal((YearEnd, 9650m, 450m), (statement.Date, statement.Value, statement.Valuation));
    }

    [Fact]
    public async Task SameDayReplaces_AndEarlierStatementRecalculatesLaterOne()
    {
        var (db, riester) = await ArrangeAsync();
        await using var _ = db;
        var service = new PensionService(db.Factory);
        await service.RecordStatementAsync(riester, YearEnd, 9500m);

        await service.RecordStatementAsync(riester, YearEnd, 9650m);
        await service.RecordStatementAsync(riester, MidYear, 8700m);

        var statements = await service.GetStatementsAsync(riester);
        Assert.Equal([(YearEnd, 9650m, 350m), (MidYear, 8700m, 100m)], statements.Select(s => (s.Date, s.Value, s.Valuation)));
        Assert.Equal(9650m, await BalanceAsync(db, riester));
        var listed = await new TransactionService(db.Factory).QueryAsync(new TransactionFilter { Type = TransactionType.Valuation });
        Assert.Equal(2, listed.Items.Count);
    }

    [Fact]
    public async Task Delete_RemovesStatementAndItsValuation()
    {
        var (db, riester) = await ArrangeAsync();
        await using var _ = db;
        var service = new PensionService(db.Factory);
        await service.RecordStatementAsync(riester, MidYear, 8700m);
        await service.RecordStatementAsync(riester, YearEnd, 9650m);

        await service.DeleteStatementAsync((await service.GetStatementsAsync(riester)).Single(s => s.Date == MidYear).CheckpointId);

        Assert.Equal((YearEnd, 450m), (await service.GetStatementsAsync(riester)).Select(s => (s.Date, s.Valuation)).Single());
        Assert.Equal(9650m, await BalanceAsync(db, riester));
    }

    [Fact]
    public async Task Dashboard_ReportsPensionSum_InsideNetWorth()
    {
        var (db, riester) = await ArrangeAsync();
        await using var _ = db;
        await new PensionService(db.Factory).RecordStatementAsync(riester, YearEnd, 9650m);

        var data = await new Application.Dashboard.DashboardService(db.Factory).GetAsync(YearEnd);

        Assert.Equal((9650m, 13450m), (data.Pension, data.NetWorth));
    }

    [Fact]
    public async Task Rejects_OtherAccounts_DatesBeforeStart_AndDeletingValuationDirectly()
    {
        var (db, riester) = await ArrangeAsync();
        await using var _ = db;
        var service = new PensionService(db.Factory);
        var giro = (await new AccountService(db.Factory).GetAllAsync(false)).Single(a => a.Name == "Giro").Id;

        await Assert.ThrowsAsync<DomainException>(() => service.RecordStatementAsync(giro, YearEnd, 1m));
        await Assert.ThrowsAsync<DomainException>(() => service.RecordStatementAsync(riester, Start.AddDays(-1), 1m));
        await Assert.ThrowsAsync<DomainException>(() => service.RecordStatementAsync(riester, YearEnd, -1m));

        await service.RecordStatementAsync(riester, YearEnd, 9650m);
        var valuation = (await new TransactionService(db.Factory).QueryAsync(new TransactionFilter { Type = TransactionType.Valuation })).Items.Single();
        await Assert.ThrowsAsync<DomainException>(() => new TransactionService(db.Factory).DeleteAsync(valuation.Id));
        Assert.Equal(TransactionKind.Valuation, valuation.Kind);
    }
}
