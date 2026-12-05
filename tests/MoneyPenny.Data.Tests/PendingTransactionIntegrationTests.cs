using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Vormerkungen werden gespeichert, zählen im Saldo mit und bleiben aus Abgleich und Automatiken heraus.</summary>
public class PendingTransactionIntegrationTests
{
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static async Task<(int Booked, int Pending)> SaveBookedAndPendingAsync(TestDatabase db, int account)
    {
        await using var uow = db.Factory.Create();
        var categoryId = (await uow.Categories.GetAllAsync()).First(c => c.Name == "Gehalt").Id;
        var booked = Transaction.Create(account, Day, -30m, "Muster Markt", "Einkauf", categoryId);
        var pending = Transaction.Create(account, Day, -20m, "Muster Markt", "Einkauf", categoryId);
        pending.MarkPending();
        uow.Transactions.Add(booked);
        uow.Transactions.Add(pending);
        await uow.SaveChangesAsync();
        return (booked.Id, pending.Id);
    }

    [Fact]
    public async Task PendingFlag_IsStoredAndReportedInBalanceAndReportEntries()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(opening: 100m);
        var (_, pendingId) = await SaveBookedAndPendingAsync(db, account);

        await using var uow = db.Factory.Create();
        Assert.True((await uow.Transactions.FindAsync(pendingId))!.IsPending);
        Assert.Single(await uow.Accounts.GetBalanceEntriesAsync(account), e => e.IsPending && e.TransactionId == pendingId);
        Assert.Single(await uow.Transactions.GetReportEntriesAsync(DateRange.All), e => e.IsPending);
    }

    [Fact]
    public async Task Automatics_IgnorePendingTransactions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var (bookedId, _) = await SaveBookedAndPendingAsync(db, account);

        await using var uow = db.Factory.Create();
        Assert.Single(await uow.Transactions.GetExistingBookingsAsync(account));
        Assert.Single(await uow.Transactions.GetCategorizedBookingsAsync());
        Assert.Equal([bookedId], (await uow.Transactions.GetBookingFactsAsync()).Select(f => f.TransactionId));
        Assert.Equal([bookedId], (await uow.Transactions.GetUnlinkedTransferCandidatesAsync(0, DateRange.All)).Select(c => c.TransactionId));
    }

    private static TransactionDraft Draft(int account, DateOnly date, decimal amount, bool pending, int? id = null) =>
        new(id, account, date, null, amount, "Muster Markt", null, "Einkauf", null, null, [new SplitLine(amount, null)], [],
            ApplyRules: false, IsPending: pending);

    [Fact]
    public async Task Save_SetsAndClearsPendingFromDraft()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);

        var id = await service.SaveAsync(Draft(account, Day, -20m, pending: true));
        Assert.True((await service.GetAsync(id))!.Transaction.IsPending);
        Assert.True(Assert.Single((await service.QueryAsync(new TransactionFilter())).Items).IsPending);

        await service.SaveAsync(Draft(account, Day, -20m, pending: false, id));
        Assert.False((await service.GetAsync(id))!.Transaction.IsPending);
    }

    [Fact]
    public async Task Balances_IncludePendingBecauseTheyAreAlreadyPaid()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(opening: 100m);
        await SaveBookedAndPendingAsync(db, account);

        var summary = Assert.Single(await new AccountService(db.Factory).GetSummariesAsync(includeArchived: false));
        Assert.Equal((50m, -20m, 70m), (summary.Balance, summary.PendingAmount, summary.BookedBalance));

        var data = await new DashboardService(db.Factory).GetAsync(Day);
        var dashboard = Assert.Single(data.Accounts);
        Assert.Equal((50m, -20m, true), (dashboard.Balance, dashboard.PendingAmount, dashboard.HasPending));
        Assert.Equal(50m, data.NetWorth);
    }

    [Fact]
    public async Task OverduePending_AreThoseAnImportShouldHaveBookedLongAgo()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var withoutImport = await db.CreateAccountAsync("Bargeld");
        var service = new TransactionService(db.Factory);
        var overdue = await service.SaveAsync(Draft(account, Day.AddDays(-20), -5m, pending: true));
        await service.SaveAsync(Draft(account, Day.AddDays(-3), -6m, pending: true));
        await service.SaveAsync(Draft(withoutImport, Day.AddDays(-20), -7m, pending: true));
        await using (var uow = db.Factory.Create())
        {
            var batch = new ImportBatch { AccountId = account, FileName = "Umsatzanzeige.csv", ImportedAt = DateTime.Now };
            uow.Imports.AddBatch(batch);
            var imported = Transaction.Create(account, Day, -1m, "Bäcker", "");
            imported.ImportHash = "hash";
            imported.ImportBatch = batch;
            uow.Transactions.Add(imported);
            await uow.SaveChangesAsync();
        }

        Assert.Equal([overdue], await service.GetOverduePendingIdsAsync());
    }

    [Fact]
    public async Task Reports_CountPendingInPeriodForTheHint()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var (_, pendingId) = await SaveBookedAndPendingAsync(db, account);
        var reports = new CashflowReportService(db.Factory);

        var inPeriod = await reports.GetPendingAsync(Day.AddDays(-5), Day);
        var before = await reports.GetPendingAsync(Day.AddDays(-30), Day.AddDays(-1));

        Assert.Equal([pendingId], inPeriod.TransactionIds);
        Assert.Equal(-20m, inPeriod.Amount);
        Assert.Equal(0, before.Count);
    }

    [Fact]
    public async Task Checkpoint_ReconcilesWithoutPendingTransactions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(opening: 100m);
        await SaveBookedAndPendingAsync(db, account);

        var reconciliation = await new AccountService(db.Factory).AddCheckpointAsync(account, Day, 70m, null);

        Assert.True(reconciliation.IsBalanced);
    }
}
