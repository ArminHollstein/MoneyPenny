using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class TransferDetectionTests
{
    private static readonly DateOnly Day = new(2020, 5, 4);

    private static Task<int> BookAsync(TransactionService transactions, int account, int dayOffset, decimal amount, string counterparty) =>
        transactions.SaveAsync(new TransactionDraft(null, account, Day.AddDays(dayOffset), null, amount, counterparty, null, "Text", null, null,
            [new SplitLine(amount, null)], [], ApplyRules: false));

    [Fact]
    public async Task FindsUnlinkedTransfer_LinksIt_AndItDisappearsFromSuggestions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro alt", 0m, AccountType.Checking);
        var extra = await db.CreateAccountAsync("Extra alt", 0m, AccountType.Savings);
        var transactions = new TransactionService(db.Factory);
        var outgoing = await BookAsync(transactions, giro, 0, -5000m, "Extra alt");
        var incoming = await BookAsync(transactions, extra, 1, 5000m, "Giro alt");
        await BookAsync(transactions, giro, 0, -30m, "Bäckerei");
        var detection = new TransferDetectionService(db.Factory);

        var suggestion = Assert.Single(await detection.FindAsync(DateRange.All));
        Assert.Equal((outgoing, incoming, 5000m, "Giro alt", "Extra alt"),
            (suggestion.OutgoingId, suggestion.IncomingId, suggestion.Amount, suggestion.FromAccount, suggestion.ToAccount));
        Assert.Equal(1, await detection.CountAsync(new DateRange(Day, Day), new HashSet<int> { extra }));
        Assert.Equal(0, await detection.CountAsync(new DateRange(Day.AddMonths(1), null)));

        Assert.Equal([outgoing, incoming], await detection.LinkAsync([(outgoing, incoming)]));

        Assert.Empty(await detection.FindAsync(DateRange.All));
        var linked = await transactions.GetAsync(outgoing);
        Assert.NotNull(linked!.Transfer);

        // Verknüpft zählen beide Seiten nicht mehr als Einnahme bzw. Ausgabe.
        var report = await new CashflowReportService(db.Factory).GetCashflowAsync(Day, Day.AddDays(5));
        Assert.Equal((0m, 30m), (report.Total.Income, report.Total.Expenses));
    }

    [Fact]
    public async Task ChangesAreStamped_AndCanBeFilteredByChangeAndIds()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 0m, AccountType.Checking);
        var transactions = new TransactionService(db.Factory);
        var old = await BookAsync(transactions, giro, 0, -10m, "Alt");
        var other = await BookAsync(transactions, giro, 1, -20m, "Andere");
        var start = DateTime.Now;

        // Kategorisieren ersetzt nur die Teilbeträge – die Buchung gilt trotzdem als geändert.
        var categoryId = (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First().Id;
        await transactions.SaveAsync(new TransactionDraft(old, giro, Day, null, -10m, "Alt", null, "Text", null, null,
            [new SplitLine(-10m, categoryId)], [], ApplyRules: false));

        var changed = await transactions.QueryAsync(new TransactionFilter { ChangedSince = start });
        Assert.Equal([old], changed.Items.Select(i => i.Id));

        var byIds = await transactions.QueryAsync(new TransactionFilter { Ids = new HashSet<int> { other } });
        Assert.Equal([other], byIds.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task CashflowReport_CanBeLimitedToAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 0m, AccountType.Checking);
        var old = await db.CreateAccountAsync("Giro alt", 0m, AccountType.Checking);
        var transactions = new TransactionService(db.Factory);
        await BookAsync(transactions, giro, 0, -100m, "Supermarkt");
        await BookAsync(transactions, old, 0, -40m, "Supermarkt");
        var reports = new CashflowReportService(db.Factory);

        Assert.Equal(140m, (await reports.GetCashflowAsync(Day, Day)).Total.Expenses);
        Assert.Equal(100m, (await reports.GetCashflowAsync(Day, Day, new HashSet<int> { giro })).Total.Expenses);

        // Beide Buchungen haben keine Kategorie – der Hinweis nennt Anzahl und Anteil.
        var uncategorized = await reports.GetUncategorizedAsync(Day, Day, new HashSet<int> { giro });
        Assert.Equal((1, 100m, 1m), (uncategorized.Count, uncategorized.Expenses, uncategorized.ExpenseShare));
    }

    [Fact]
    public async Task OwnIbanWithoutCounterBooking_IsSuggestedAndTheCounterpartIsCreated()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await db.CreateAccountAsync("Extra-Konto", 20_000m, AccountType.Savings, new DateOnly(2020, 1, 1));
        var savings = await db.CreateAccountAsync("Sparbrief", 0m, AccountType.FixedDeposit, new DateOnly(2020, 1, 1));
        await using (var uow = db.Factory.Create())
        {
            (await uow.Accounts.FindAsync(savings))!.Iban = "DE02120300000000202051";
            await uow.SaveChangesAsync();
        }
        var transactions = new TransactionService(db.Factory);
        var withIban = await transactions.SaveAsync(new TransactionDraft(null, extra, Day, null, -10_000m, "Max Mustermann", null,
            "DE89370400440532013000 an DE02120300000000202051", null, null, [new SplitLine(-10_000m, null)], [], ApplyRules: false));
        await BookAsync(transactions, extra, 0, -30m, "Bäckerei");
        var detection = new TransferDetectionService(db.Factory);

        Assert.Empty(await detection.FindAsync(DateRange.All));
        var suggestion = Assert.Single(await detection.FindMissingCounterpartsAsync(DateRange.All));
        Assert.Equal((withIban, savings, -10_000m, "Extra-Konto", "Sparbrief"),
            (suggestion.TransactionId, suggestion.TargetAccountId, suggestion.Amount, suggestion.Account, suggestion.TargetAccount));
        Assert.Equal(1, await detection.CountAsync(DateRange.All));
        Assert.Empty(await detection.FindMissingCounterpartsAsync(DateRange.All, new HashSet<int> { savings }));

        var linked = await detection.CreateCounterpartsAsync([withIban]);

        Assert.Equal(2, linked.Count);
        Assert.Empty(await detection.FindMissingCounterpartsAsync(DateRange.All));
        var summaries = await new AccountService(db.Factory).GetSummariesAsync(includeArchived: false);
        Assert.Equal(10_000m, summaries.Single(s => s.Account.Id == savings).Balance);
        Assert.Equal(TransactionKind.Transfer, (await transactions.GetAsync(withIban))!.Transaction.Kind);
        await Assert.ThrowsAsync<DomainException>(() => detection.CreateCounterpartsAsync([withIban]));
    }
}
