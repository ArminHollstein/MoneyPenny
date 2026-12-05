using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Buchungen vor dem Anfangsdatum werden erkannt; das Anfangsdatum lässt sich vorziehen, ohne andere Buchungen doppelt zu zählen.</summary>
public class OpeningDateIntegrationTests
{
    private static readonly DateOnly Opening = new(2026, 11, 29);

    [Fact]
    public async Task TransferBeforeOpening_IsFoundAndCountsAfterMovingTheOpeningDate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Extra-Konto", opening: 20_000m, openingDate: new DateOnly(2026, 1, 1));
        var savings = await db.CreateAccountAsync("Sparbrief", opening: 0m, type: AccountType.FixedDeposit, openingDate: Opening);
        var accounts = new AccountService(db.Factory);

        var ids = await new TransactionService(db.Factory).SaveTransferAsync(
            new TransferDraft(null, giro, savings, new DateOnly(2026, 11, 28), 10_000m, "Sparbrief"));

        var hint = Assert.Single(await accounts.FindBeforeOpeningAsync(ids));
        Assert.Equal((savings, Opening, new DateOnly(2026, 11, 28)), (hint.AccountId, hint.OpeningDate, hint.EarliestDate));
        Assert.Equal(0m, await BalanceAsync(accounts, savings));

        await accounts.MoveOpeningDateAsync(savings, hint.EarliestDate, hint.TransactionIds);

        Assert.Equal(10_000m, await BalanceAsync(accounts, savings));
        Assert.Empty(await accounts.FindBeforeOpeningAsync(ids));
    }

    [Fact]
    public async Task MoveOpeningDate_KeepsBookingsInTheGapOutOfTheBalance()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(opening: 500m, openingDate: Opening);
        var transactions = new TransactionService(db.Factory);
        var accounts = new AccountService(db.Factory);
        await transactions.SaveAsync(Draft(account, new DateOnly(2026, 11, 27), -30m)); // steckt schon im Anfangssaldo
        var forgotten = await transactions.SaveAsync(Draft(account, new DateOnly(2026, 11, 25), -20m));

        await accounts.MoveOpeningDateAsync(account, new DateOnly(2026, 11, 25), [forgotten]);

        Assert.Equal(480m, await BalanceAsync(accounts, account));
        await using var uow = db.Factory.Create();
        var moved = (await uow.Accounts.FindAsync(account))!;
        Assert.Equal((new DateOnly(2026, 11, 25), 530m), (moved.OpeningDate, moved.OpeningBalance));
    }

    [Fact]
    public async Task MoveOpeningDate_RejectsALaterDate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(openingDate: Opening);

        await Assert.ThrowsAsync<DomainException>(() =>
            new AccountService(db.Factory).MoveOpeningDateAsync(account, Opening.AddDays(1), []));
    }

    [Fact]
    public async Task ListItem_MarksBookingsBeforeOpening()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync(openingDate: Opening);
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Draft(account, Opening.AddDays(-1), -10m));
        await transactions.SaveAsync(Draft(account, Opening, -10m));

        var items = (await transactions.QueryAsync(new TransactionFilter())).Items;

        Assert.Equal([true, false], items.OrderBy(i => i.BookingDate).Select(i => i.IsBeforeOpening));
    }

    private static async Task<decimal> BalanceAsync(AccountService accounts, int accountId) =>
        (await accounts.GetSummariesAsync(includeArchived: false)).Single(s => s.Account.Id == accountId).Balance;

    private static TransactionDraft Draft(int account, DateOnly date, decimal amount) =>
        new(null, account, date, null, amount, "Muster Markt", null, "Einkauf", null, null, [new SplitLine(amount, null)], [],
            ApplyRules: false);
}
