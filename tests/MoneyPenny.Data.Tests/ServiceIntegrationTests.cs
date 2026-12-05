using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Rules;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class ServiceIntegrationTests
{
    private static readonly DateOnly Nov1 = new(2026, 11, 1);

    private static TransactionDraft Booking(int accountId, decimal amount, string counterparty = "Händler",
        int? categoryId = null, DateOnly? date = null, string[]? tags = null, bool applyRules = true) =>
        new(null, accountId, date ?? Nov1, null, amount, counterparty, null, "Zweck", null, null,
            [new SplitLine(amount, categoryId)], tags ?? [], applyRules);

    private static async Task<int> CategoryId(TestDatabase db, string name) =>
        (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == name).Id;

    [Fact]
    public async Task AccountBalance_IsSummedInSql_IgnoringBookingsBeforeOpeningDate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync(opening: 1000m, openingDate: new DateOnly(2026, 1, 1));
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Booking(giro, -12.34m));
        await transactions.SaveAsync(Booking(giro, 2500.01m));
        await transactions.SaveAsync(Booking(giro, -999m, date: new DateOnly(2025, 12, 31)));

        var summary = Assert.Single(await new AccountService(db.Factory).GetSummariesAsync(false));

        Assert.Equal(3487.67m, summary.Balance);
    }

    [Fact]
    public async Task SplitBooking_RoundTripsWithTags()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var supermarkt = await CategoryId(db, "Supermarkt");
        var drogerie = await CategoryId(db, "Drogerie");
        var service = new TransactionService(db.Factory);

        var id = await service.SaveAsync(Booking(giro, -60m, tags: ["Urlaub 2026", "urlaub 2026", "Familie"]) with
        {
            Splits = [new SplitLine(-45m, supermarkt), new SplitLine(-15m, drogerie, "Sonnencreme")],
        });

        var loaded = (await service.GetAsync(id))!.Transaction;
        Assert.Equal([(-45m, supermarkt), (-15m, drogerie)], loaded.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId!.Value)));
        Assert.Equal(["Familie", "Urlaub 2026"], loaded.Tags.Select(t => t.Name).Order());

        var listed = Assert.Single((await service.QueryAsync(new TransactionFilter { CategoryId = await CategoryId(db, "Shopping") })).Items);
        Assert.Equal("Aufgeteilt (2)", listed.CategoryText);
    }

    [Fact]
    public async Task EditingSplitBookingBackToSingleCategory_RemovesObsoleteSplits()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var supermarkt = await CategoryId(db, "Supermarkt");
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -60m) with
        {
            Splits = [new SplitLine(-45m, supermarkt), new SplitLine(-15m, null)],
        });

        await service.SaveAsync(Booking(giro, -70m, categoryId: supermarkt) with { Id = id });

        var loaded = (await service.GetAsync(id))!.Transaction;
        Assert.Equal((-70m, supermarkt), (Assert.Single(loaded.Splits).Amount, loaded.SingleCategoryId!.Value));
    }

    [Fact]
    public async Task Transfer_IsNeutralInCashflow_AndDeletedAsPair()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var extra = await db.CreateAccountAsync("Extra", 0m, AccountType.Savings);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, 3000m, categoryId: await CategoryId(db, "Gehalt")));
        await service.SaveTransferAsync(new TransferDraft(null, giro, extra, Nov1, 500m, "Sparen"));

        var all = await service.QueryAsync(new TransactionFilter());
        Assert.Equal((3000m, 0m), (all.Summary.Income, all.Summary.Expenses));
        var balances = (await new AccountService(db.Factory).GetSummariesAsync(false)).ToDictionary(s => s.Account.Id, s => s.Balance);
        Assert.Equal((3500m, 500m), (balances[giro], balances[extra]));

        var incoming = all.Items.Single(i => i.AccountId == extra);
        var details = (await service.GetAsync(incoming.Id))!;
        Assert.Equal((giro, extra, 500m), (details.Transfer!.FromAccountId, details.Transfer.ToAccountId, details.Transfer.Amount));

        await service.DeleteAsync(incoming.Id);
        Assert.Single((await service.QueryAsync(new TransactionFilter())).Items);
    }

    [Fact]
    public async Task ArchivedAccount_BookingsDisappearFromAllAccountsListAndSummary_UntilUnarchived()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro");
        var old = await db.CreateAccountAsync("Altes Konto");
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, -10m));
        await service.SaveAsync(Booking(old, -99m));
        var accounts = new AccountService(db.Factory);

        await accounts.SetArchivedAsync(old, true);

        var all = await service.QueryAsync(new TransactionFilter());
        Assert.Equal([-10m], all.Items.Select(i => i.Amount));
        Assert.Equal(10m, all.Summary.Expenses);
        Assert.Single((await service.QueryAsync(new TransactionFilter { AccountId = old })).Items);

        await accounts.SetArchivedAsync(old, false);
        Assert.Equal(2, (await service.QueryAsync(new TransactionFilter())).Items.Count);
    }

    [Fact]
    public async Task EditTransfer_UpdatesBothBookings()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro");
        var extra = await db.CreateAccountAsync("Extra", 0m, AccountType.Savings);
        var service = new TransactionService(db.Factory);
        await service.SaveTransferAsync(new TransferDraft(null, giro, extra, Nov1, 500m, "Sparen"));
        var outgoingId = (await service.QueryAsync(new TransactionFilter { AccountId = giro })).Items.Single().Id;

        await service.SaveTransferAsync(new TransferDraft(outgoingId, giro, extra, Nov1, 650m, "Mehr"));

        var items = (await service.QueryAsync(new TransactionFilter())).Items;
        Assert.Equal([-650m, 650m], items.Select(i => i.Amount).Order());
        Assert.All(items, i => Assert.Equal("Mehr", i.Purpose));
    }

    [Fact]
    public async Task RunningBalance_IsShownWhenFilteredByAccount()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync(opening: 100m);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, -30m, date: Nov1));
        await service.SaveAsync(Booking(giro, 50m, counterparty: "Erstattung", date: Nov1.AddDays(1)));

        var filtered = await service.QueryAsync(new TransactionFilter { AccountId = giro, SearchText = "erstattung" });

        Assert.Equal(120m, Assert.Single(filtered.Items).RunningBalance);
    }

    [Fact]
    public async Task Rules_CategorizeNewAndExistingBookings()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var strom = await CategoryId(db, "Strom");
        var transactions = new TransactionService(db.Factory);
        var existing = await transactions.SaveAsync(Booking(giro, -80m, "Stadtwerke Bonn"));

        var rules = new RuleService(db.Factory);
        var rule = new RuleDraft(null, "Strom", strom, null, true,
            [new RuleConditionDraft(RuleField.Counterparty, RuleOperator.Contains, "stadtwerke", null, null)]);
        await rules.SaveAsync(rule);

        Assert.Equal(new RuleMatchCount(1, 1), await rules.CountMatchesAsync(rule));
        Assert.Single(await transactions.ApplyRulesToUncategorizedAsync());
        Assert.Equal(strom, (await transactions.GetAsync(existing))!.Transaction.SingleCategoryId);

        var fresh = await transactions.SaveAsync(Booking(giro, -81m, "STADTWERKE Bonn"));
        Assert.Equal(strom, (await transactions.GetAsync(fresh))!.Transaction.SingleCategoryId);
    }

    private static RuleDraft StromRule(int categoryId, bool isActive = true, int? accountId = null) =>
        new(null, "Strom", categoryId, accountId, isActive,
            [new RuleConditionDraft(RuleField.Counterparty, RuleOperator.Contains, "stadtwerke", null, null)]);

    [Fact]
    public async Task ApplyRule_CategorizesOnlyUncategorizedMatches()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var strom = await CategoryId(db, "Strom");
        var supermarkt = await CategoryId(db, "Supermarkt");
        var transactions = new TransactionService(db.Factory);
        var open = await transactions.SaveAsync(Booking(giro, -80m, "Stadtwerke Bonn", applyRules: false));
        var alreadyCategorized = await transactions.SaveAsync(Booking(giro, -70m, "Stadtwerke Bonn", supermarkt, applyRules: false));
        var other = await transactions.SaveAsync(Booking(giro, -10m, "Bäcker", applyRules: false));
        var rules = new RuleService(db.Factory);
        var ruleId = await rules.SaveAsync(StromRule(strom));

        var ids = await rules.ApplyAsync(ruleId);

        Assert.Equal([open], ids);
        Assert.Equal(strom, (await transactions.GetAsync(open))!.Transaction.SingleCategoryId);
        Assert.Equal(supermarkt, (await transactions.GetAsync(alreadyCategorized))!.Transaction.SingleCategoryId);
        Assert.Null((await transactions.GetAsync(other))!.Transaction.SingleCategoryId);
    }

    [Fact]
    public async Task CountMatches_SeparatesUncategorizedFromAllMatches()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Booking(giro, -80m, "Stadtwerke Bonn", applyRules: false));
        await transactions.SaveAsync(Booking(giro, -70m, "Stadtwerke Bonn", await CategoryId(db, "Supermarkt"), applyRules: false));
        await transactions.SaveAsync(Booking(giro, -10m, "Bäcker", applyRules: false));

        var count = await new RuleService(db.Factory).CountMatchesAsync(StromRule(await CategoryId(db, "Strom")));

        Assert.Equal(new RuleMatchCount(2, 1), count);
    }

    [Fact]
    public async Task ApplyRule_IgnoresOtherRules()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var strom = await CategoryId(db, "Strom");
        var transactions = new TransactionService(db.Factory);
        var energy = await transactions.SaveAsync(Booking(giro, -80m, "Stadtwerke Bonn", applyRules: false));
        var grocery = await transactions.SaveAsync(Booking(giro, -12m, "Rewe", applyRules: false));
        var rules = new RuleService(db.Factory);
        await rules.SaveAsync(new RuleDraft(null, "Rewe", await CategoryId(db, "Supermarkt"), null, true,
            [new RuleConditionDraft(RuleField.Counterparty, RuleOperator.Contains, "rewe", null, null)]));
        var ruleId = await rules.SaveAsync(StromRule(strom));

        var ids = await rules.ApplyAsync(ruleId);

        Assert.Equal([energy], ids);
        Assert.Null((await transactions.GetAsync(grocery))!.Transaction.SingleCategoryId);
    }

    [Fact]
    public async Task ApplyRule_LeavesInactiveRuleSplitBookingsAndOtherAccountsAlone()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro");
        var other = await db.CreateAccountAsync("Zweitkonto");
        var strom = await CategoryId(db, "Strom");
        var transactions = new TransactionService(db.Factory);
        var inactiveTarget = await transactions.SaveAsync(Booking(giro, -80m, "Stadtwerke Bonn", applyRules: false));
        var rules = new RuleService(db.Factory);

        Assert.Empty(await rules.ApplyAsync(await rules.SaveAsync(StromRule(strom, isActive: false))));
        Assert.Null((await transactions.GetAsync(inactiveTarget))!.Transaction.SingleCategoryId);

        var split = await transactions.SaveAsync(Booking(giro, -60m, "Stadtwerke Bonn", applyRules: false) with
        {
            Splits = [new SplitLine(-45m, null), new SplitLine(-15m, null)],
        });
        var onOtherAccount = await transactions.SaveAsync(Booking(other, -5m, "Stadtwerke Bonn", applyRules: false));
        var accountRule = await rules.SaveAsync(StromRule(strom, accountId: giro));

        var ids = await rules.ApplyAsync(accountRule);

        Assert.Equal([inactiveTarget], ids);
        Assert.Null((await transactions.GetAsync(onOtherAccount))!.Transaction.SingleCategoryId);
        Assert.True((await transactions.GetAsync(split))!.Transaction.IsSplit);
    }

    [Fact]
    public async Task ApplyRule_WithUnknownRule_Throws()
    {
        await using var db = await TestDatabase.CreateAsync();

        await Assert.ThrowsAsync<DomainException>(() => new RuleService(db.Factory).ApplyAsync(999_999));
    }

    [Fact]
    public async Task MoveRule_SwapsPriorities()
    {
        await using var db = await TestDatabase.CreateAsync();
        var strom = await CategoryId(db, "Strom");
        var rules = new RuleService(db.Factory);
        RuleDraft Draft(string name) => new(null, name, strom, null, true,
            [new RuleConditionDraft(RuleField.Purpose, RuleOperator.Contains, name, null, null)]);
        await rules.SaveAsync(Draft("A"));
        var b = await rules.SaveAsync(Draft("B"));

        await rules.MoveAsync(b, -1);

        Assert.Equal(["B", "A"], (await rules.GetAllAsync()).Select(r => r.Name));
    }

    [Fact]
    public async Task DeleteCategory_ReassignsSplitsAndRulesOfWholeSubtree()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var categories = new CategoryService(db.Factory);
        var wohnen = await CategoryId(db, "Wohnen");
        var strom = await CategoryId(db, "Strom");
        var sonstiges = await CategoryId(db, "Sonstige Ausgaben");
        var transactions = new TransactionService(db.Factory);
        var id = await transactions.SaveAsync(Booking(giro, -80m, categoryId: strom));
        await new RuleService(db.Factory).SaveAsync(new RuleDraft(null, "Strom", strom, null, true,
            [new RuleConditionDraft(RuleField.Counterparty, RuleOperator.Contains, "x", null, null)]));

        Assert.Equal(new Application.Abstractions.CategoryUsage(1, 1, 0), await categories.GetUsageAsync(wohnen));
        await categories.DeleteAsync(wohnen, sonstiges);

        var hierarchy = await categories.GetHierarchyAsync();
        Assert.DoesNotContain(hierarchy.All, c => c.Name is "Wohnen" or "Strom" or "Miete");
        Assert.Equal(sonstiges, (await transactions.GetAsync(id))!.Transaction.SingleCategoryId);
        Assert.Equal(sonstiges, Assert.Single(await new RuleService(db.Factory).GetAllAsync()).CategoryId);
    }

    [Fact]
    public async Task DeleteSystemCategory_IsRejected()
    {
        await using var db = await TestDatabase.CreateAsync();

        await Assert.ThrowsAsync<DomainException>(async () =>
            await new CategoryService(db.Factory).DeleteAsync(await CategoryId(db, "Kapitalerträge"), null));
    }

    [Fact]
    public async Task SubcategoryInheritsDirectionOfRoot()
    {
        await using var db = await TestDatabase.CreateAsync();
        var categories = new CategoryService(db.Factory);
        var gehalt = await CategoryId(db, "Gehalt");

        var bonus = await categories.SaveAsync(new CategoryDraft(null, "Bonus", gehalt, Domain.Categories.CategoryDirection.Expense, false, null));

        Assert.Equal(Domain.Categories.CategoryDirection.Income, (await categories.GetHierarchyAsync()).Find(bonus)!.Direction);
    }

    [Fact]
    public async Task Reconciliation_ComparesStatementWithBookedBalance()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync(opening: 1000m);
        await new TransactionService(db.Factory).SaveAsync(Booking(giro, -100m));
        var accounts = new AccountService(db.Factory);

        var result = await accounts.AddCheckpointAsync(giro, Nov1, 905m, "Kontoauszug 11/2026");

        Assert.Equal((900m, -5m), (result.CalculatedBalance, result.Difference));
        Assert.Equal(-5m, (await accounts.GetSummariesAsync(false)).Single().LastReconciliation!.Value.Difference);
    }

    [Fact]
    public async Task DeleteAccountWithBookings_IsRejected()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        await new TransactionService(db.Factory).SaveAsync(Booking(giro, -1m));

        await Assert.ThrowsAsync<DomainException>(() => new AccountService(db.Factory).DeleteAsync(giro));
    }

    [Fact]
    public async Task InvalidIban_IsRejected()
    {
        await using var db = await TestDatabase.CreateAsync();
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;

        await Assert.ThrowsAsync<DomainException>(() => new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Giro", bankId, AccountType.Checking, "DE00 1234", "EUR", 0m, Nov1, null, null, null, null)));
    }

    [Fact]
    public async Task Dashboard_ComputesNetWorthAndMonthlyCashflow()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        await db.CreateAccountAsync("Kredit", -5000m, AccountType.Loan);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, 3000m, categoryId: await CategoryId(db, "Gehalt")));
        await service.SaveAsync(Booking(giro, -1200m, categoryId: await CategoryId(db, "Miete")));
        await service.SaveAsync(Booking(giro, -100m, date: new DateOnly(2026, 10, 5), applyRules: false));

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 11, 16));

        Assert.Equal((2700m, 5000m, -2300m), (dashboard.Assets, dashboard.Liabilities, dashboard.NetWorth));
        Assert.Equal((3000m, 1200m), (dashboard.CurrentMonth.Income, dashboard.CurrentMonth.Expenses));
        Assert.Equal(100m, dashboard.PreviousMonth.Expenses);
        Assert.Equal(1, dashboard.UncategorizedCount);
        Assert.Equal(3, dashboard.RecentTransactions.Count);
    }

    [Fact]
    public async Task Dashboard_ComparesMonthToDate_WithoutPostdatedBookings()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, -100m, categoryId: await CategoryId(db, "Miete")));
        await service.SaveAsync(Booking(giro, -700m, categoryId: await CategoryId(db, "Miete"), date: new DateOnly(2026, 11, 30)));

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 11, 16));

        Assert.Equal(800m, dashboard.CurrentMonth.Expenses);
        Assert.Equal(100m, dashboard.CurrentMonthToDate.Expenses);
    }

    [Fact]
    public async Task Dashboard_LeavesOutArchivedAccountsAndTheirBookings()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var old = await db.CreateAccountAsync("Altes Konto", 500m);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, -100m, categoryId: await CategoryId(db, "Miete")));
        await service.SaveAsync(Booking(old, -40m, applyRules: false));
        await new AccountService(db.Factory).SetArchivedAsync(old, true);

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 11, 16));

        Assert.Equal(900m, dashboard.NetWorth);
        Assert.Equal(["Giro"], dashboard.Accounts.Select(a => a.Name));
        Assert.Equal(100m, dashboard.CurrentMonth.Expenses);
        Assert.Equal(0, dashboard.UncategorizedCount);
        Assert.Single(dashboard.RecentTransactions);
    }

    [Fact]
    public async Task Dashboard_Available_StartsWithCheckingBalanceAtMonthEnd_AndExplainsWhatHappenedSince()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var shared = await db.CreateAccountAsync("Gemeinschaft", 100m);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 5000m, AccountType.Savings);
        await db.CreateAccountAsync("Kredit", -5000m, AccountType.Loan);
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, 3000m, categoryId: await CategoryId(db, "Gehalt"), date: new DateOnly(2026, 11, 28)));
        await service.SaveAsync(Booking(giro, -67.95m, categoryId: await CategoryId(db, "Supermarkt"), date: new DateOnly(2026, 12, 2)));
        await service.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, 12, 2), 500m, "Sparen"));
        await service.SaveTransferAsync(new TransferDraft(null, giro, shared, new DateOnly(2026, 12, 2), 200m, "Haushalt"));

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 3));

        var available = dashboard.Available!;
        Assert.Equal(["Gemeinschaft", "Giro"], available.Accounts.Select(a => a.Name));
        Assert.Equal((4100m, 0m, 67.95m), (available.Start, available.Income, available.Expenses));
        Assert.Equal((500m, 0m), (available.SetAside, available.Securities));
        Assert.Equal((3532.05m, 0m), (available.Current, available.Difference));
        Assert.Equal((3000m, 0m), (dashboard.LastFullMonth.Income, dashboard.CurrentMonth.Income));
    }

    [Fact]
    public async Task Dashboard_Available_ForAccountOpenedThisMonth_StartsWithOpeningBalance_AndCountsPending()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 250m, openingDate: new DateOnly(2026, 12, 2));
        var service = new TransactionService(db.Factory);
        await service.SaveAsync(Booking(giro, -50m, date: new DateOnly(2026, 11, 30), applyRules: false));
        await service.SaveAsync(Booking(giro, -20m, date: new DateOnly(2026, 12, 2), applyRules: false));
        await service.SaveAsync(Booking(giro, -10m, date: new DateOnly(2026, 12, 3), applyRules: false) with { IsPending = true });

        var available = (await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 3))).Available!;

        Assert.Equal((250m, 30m, 220m, 0m), (available.Start, available.Expenses, available.Current, available.Difference));
    }

    [Fact]
    public async Task Dashboard_Upcoming_ListsRecurringExpensesOfCheckingAccountsStillDueThisMonth()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 5000m, AccountType.Savings);
        var service = new TransactionService(db.Factory);
        foreach (var month in new[] { 9, 10, 11 })
        {
            await service.SaveAsync(Booking(giro, -900m, "Vermieter", date: new DateOnly(2026, month, 1), applyRules: false));
            await service.SaveAsync(Booking(giro, -12.99m, "Streamingdienst", date: new DateOnly(2026, month, 15), applyRules: false));
            await service.SaveAsync(Booking(giro, 3000m, "Arbeitgeber", date: new DateOnly(2026, month, 28), applyRules: false));
            await service.SaveAsync(Booking(tagesgeld, -5m, "Kontogebühr", date: new DateOnly(2026, month, 2), applyRules: false));
        }

        var upcoming = (await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 10))).Upcoming;

        Assert.Equal(["Vermieter", "Streamingdienst"], upcoming.Payments.Select(p => p.Counterparty));
        Assert.Equal([true, false], upcoming.Payments.Select(p => p.IsOverdue));
        Assert.Equal(912.99m, upcoming.Total);
    }

    [Fact]
    public async Task Dashboard_Upcoming_CountsMonthlySavingsTransfer_ButNotTransfersBetweenCheckingAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var shared = await db.CreateAccountAsync("Gemeinschaft", 100m);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 5000m, AccountType.Savings);
        var service = new TransactionService(db.Factory);
        foreach (var month in new[] { 9, 10, 11 })
        {
            await service.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, month, 15), 200m, "Sparrate"));
            await service.SaveTransferAsync(new TransferDraft(null, giro, shared, new DateOnly(2026, month, 20), 300m, "Haushalt"));
            await service.SaveAsync(Booking(giro, -900m, "Vermieter", date: new DateOnly(2026, month, 1), applyRules: false));
        }
        await service.SaveAsync(Booking(giro, -900m, "Vermieter", date: new DateOnly(2026, 12, 1), applyRules: false));

        var upcoming = (await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 4))).Upcoming;

        var payment = Assert.Single(upcoming.Payments);
        Assert.Equal((new DateOnly(2026, 12, 15), "→ Tagesgeld", 200m, UpcomingPaymentKind.Saving, false),
            (payment.Date, payment.Counterparty, payment.Amount, payment.Kind, payment.IsOverdue));
    }

    [Fact]
    public async Task Dashboard_Upcoming_StoppedSavingsTransfer_IsNoLongerExpected()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 5000m, AccountType.Savings);
        var service = new TransactionService(db.Factory);
        foreach (var month in new[] { 5, 6, 7 })
        {
            await service.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, month, 15), 200m, "Sparrate"));
        }
        // Sparrate im August eingestellt; das Girokonto hat aber bis Dezember Buchungen.
        foreach (var month in new[] { 8, 9, 10, 11, 12 })
        {
            await service.SaveAsync(Booking(giro, -40m, $"Laden {month}", date: new DateOnly(2026, month, 2), applyRules: false));
        }

        var upcoming = (await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 4))).Upcoming;

        Assert.Empty(upcoming.Payments);
    }

    [Fact]
    public async Task Dashboard_VariableSpending_UsesCheckingAccounts_WithoutRecurringPayments()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var karte = await db.CreateAccountAsync("Kreditkarte", 0m, AccountType.CreditCard);
        var service = new TransactionService(db.Factory);
        foreach (var (month, groceries) in new[] { (9, 400m), (10, 1200m), (11, 450m) })
        {
            await service.SaveAsync(Booking(giro, -900m, "Vermieter", date: new DateOnly(2026, month, 1), applyRules: false));
            await service.SaveAsync(Booking(giro, -groceries, $"Markt {month}", date: new DateOnly(2026, month, 12), applyRules: false));
            await service.SaveAsync(Booking(karte, -300m, $"Shop {month}", date: new DateOnly(2026, month, 5), applyRules: false));
        }

        var estimate = (await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 5))).VariableSpending!;

        Assert.Equal([400m, 1200m, 450m], estimate.Months.Select(m => m.Amount));
        Assert.Equal((450m, 27), (estimate.TypicalMonth, estimate.RemainingDays));
    }

    [Fact]
    public async Task Dashboard_Available_IsNull_WithoutCheckingAccount()
    {
        await using var db = await TestDatabase.CreateAsync();
        await db.CreateAccountAsync("Tagesgeld", 5000m, AccountType.Savings);

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2026, 12, 3));

        Assert.Null(dashboard.Available);
    }

    [Fact]
    public async Task AssignCategory_SetsCategoryOnAllBookings_AndKeepsSplitNote()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var software = await CategoryId(db, "Shopping");
        var service = new TransactionService(db.Factory);
        var first = await service.SaveAsync(Booking(giro, -20m, applyRules: false));
        var second = await service.SaveAsync(Booking(giro, -30m, applyRules: false) with
        {
            Splits = [new SplitLine(-30m, await CategoryId(db, "Supermarkt"), "Notiz")],
        });

        var result = await service.AssignCategoryAsync([first, second], software);

        Assert.Equal([first, second], result.AssignedIds.Order());
        Assert.Empty(result.SkippedIds);
        foreach (var id in new[] { first, second })
        {
            Assert.Equal(software, (await service.GetAsync(id))!.Transaction.SingleCategoryId);
        }
        Assert.Equal("Notiz", Assert.Single((await service.GetAsync(second))!.Transaction.Splits).Note);
    }

    [Fact]
    public async Task AssignCategory_WithNull_RemovesCategory()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -20m, categoryId: await CategoryId(db, "Supermarkt"), applyRules: false));

        await service.AssignCategoryAsync([id], null);

        Assert.Null((await service.GetAsync(id))!.Transaction.SingleCategoryId);
    }

    [Fact]
    public async Task AssignCategory_SkipsSplitBookingsAndTransfers()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro");
        var extra = await db.CreateAccountAsync("Extra", 0m, AccountType.Savings);
        var supermarkt = await CategoryId(db, "Supermarkt");
        var service = new TransactionService(db.Factory);
        var regular = await service.SaveAsync(Booking(giro, -10m, applyRules: false));
        var split = await service.SaveAsync(Booking(giro, -60m, applyRules: false) with
        {
            Splits = [new SplitLine(-45m, supermarkt), new SplitLine(-15m, null)],
        });
        await service.SaveTransferAsync(new TransferDraft(null, giro, extra, Nov1, 500m, "Sparen"));
        var transfer = (await service.QueryAsync(new TransactionFilter { AccountId = extra })).Items.Single().Id;

        var result = await service.AssignCategoryAsync([regular, split, transfer], await CategoryId(db, "Shopping"));

        Assert.Equal([regular], result.AssignedIds);
        Assert.Equal([split, transfer], result.SkippedIds.Order());
        Assert.True((await service.GetAsync(split))!.Transaction.IsSplit);
        Assert.Null((await service.GetAsync(transfer))!.Transaction.SingleCategoryId);
    }

    [Fact]
    public async Task AssignCategory_SetsModifiedAt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -10m, applyRules: false));
        var before = (await service.GetAsync(id))!.Transaction.LastChangedAt;
        await Task.Delay(20);

        await service.AssignCategoryAsync([id], await CategoryId(db, "Shopping"));

        Assert.True((await service.GetAsync(id))!.Transaction.LastChangedAt > before);
    }

    [Fact]
    public async Task AssignCategory_WithUnknownCategory_ThrowsAndChangesNothing()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -10m, applyRules: false));

        await Assert.ThrowsAsync<DomainException>(() => service.AssignCategoryAsync([id], 999_999));

        Assert.Null((await service.GetAsync(id))!.Transaction.SingleCategoryId);
    }

    private static async Task<Transaction> Load(TransactionService service, int id) => (await service.GetAsync(id))!.Transaction;

    [Fact]
    public async Task BulkUpdate_AddsAndRemovesTags_KeepingOtherTags()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var first = await service.SaveAsync(Booking(giro, -10m, tags: ["Urlaub", "Auto"], applyRules: false));
        var second = await service.SaveAsync(Booking(giro, -20m, tags: ["Haus", "Urlaub"], applyRules: false));

        var result = await service.BulkUpdateAsync([first, second],
            new TransactionBulkChange(AddTags: ["Steuer", "auto"], RemoveTags: ["URLAUB"]));

        Assert.Equal([first, second], result.ChangedIds.Order());
        Assert.Equal(["Auto", "Steuer"], (await Load(service, first)).Tags.Select(t => t.Name).Order());
        // „auto“ wird auf den vorhandenen Tag „Auto“ abgebildet.
        Assert.Equal(["Auto", "Haus", "Steuer"], (await Load(service, second)).Tags.Select(t => t.Name).Order());
    }

    [Fact]
    public async Task BulkUpdate_SetsAndClearsNotes_OnlyWhenRequested()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var first = await service.SaveAsync(Booking(giro, -10m, applyRules: false) with { Notes = "alt" });
        var second = await service.SaveAsync(Booking(giro, -20m, applyRules: false) with { Notes = "andere" });

        await service.BulkUpdateAsync([first, second], new TransactionBulkChange(AddTags: ["x"]));
        Assert.Equal("alt", (await Load(service, first)).Notes);
        Assert.Equal("andere", (await Load(service, second)).Notes);

        await service.BulkUpdateAsync([first, second], new TransactionBulkChange(Notes: new FieldChange<string?>(" neu ")));
        Assert.Equal("neu", (await Load(service, first)).Notes);
        Assert.Equal("neu", (await Load(service, second)).Notes);

        await service.BulkUpdateAsync([first, second], new TransactionBulkChange(Notes: new FieldChange<string?>("  ")));
        Assert.Null((await Load(service, first)).Notes);
        Assert.Null((await Load(service, second)).Notes);
    }

    [Fact]
    public async Task BulkUpdate_Category_SkipsSplitsAndTransfers_ButStillAppliesTagsAndNotes()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro");
        var extra = await db.CreateAccountAsync("Extra", 0m, AccountType.Savings);
        var supermarkt = await CategoryId(db, "Supermarkt");
        var shopping = await CategoryId(db, "Shopping");
        var service = new TransactionService(db.Factory);
        var regular = await service.SaveAsync(Booking(giro, -10m, applyRules: false));
        var split = await service.SaveAsync(Booking(giro, -60m, applyRules: false) with
        {
            Splits = [new SplitLine(-45m, supermarkt), new SplitLine(-15m, null)],
        });
        await service.SaveTransferAsync(new TransferDraft(null, giro, extra, Nov1, 500m, "Sparen"));
        var transfer = (await service.QueryAsync(new TransactionFilter { AccountId = extra })).Items.Single().Id;

        var result = await service.BulkUpdateAsync([regular, split, transfer], new TransactionBulkChange(
            Category: new FieldChange<int?>(shopping), Notes: new FieldChange<string?>("Sammelnotiz"), AddTags: ["Test"]));

        Assert.Equal([regular, split, transfer], result.ChangedIds.Order());
        Assert.Equal([split, transfer], result.CategorySkippedIds.Order());
        Assert.Equal(shopping, (await Load(service, regular)).SingleCategoryId);
        Assert.True((await Load(service, split)).IsSplit);
        foreach (var id in new[] { regular, split, transfer })
        {
            var transaction = await Load(service, id);
            Assert.Equal("Sammelnotiz", transaction.Notes);
            Assert.Equal("Test", Assert.Single(transaction.Tags).Name);
        }
    }

    [Fact]
    public async Task BulkUpdate_CategoryNull_RemovesCategory()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -10m, categoryId: await CategoryId(db, "Supermarkt"), applyRules: false));

        await service.BulkUpdateAsync([id], new TransactionBulkChange(Category: new FieldChange<int?>(null)));

        Assert.Null((await Load(service, id)).SingleCategoryId);
    }

    [Fact]
    public async Task BulkUpdate_ReportsOnlyBookingsThatActuallyChanged_AndLeavesTheRestUntouched()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var tagged = await service.SaveAsync(Booking(giro, -10m, tags: ["Urlaub"], applyRules: false));
        var untagged = await service.SaveAsync(Booking(giro, -20m, applyRules: false));
        var before = (await Load(service, tagged)).LastChangedAt;
        await Task.Delay(20);

        var result = await service.BulkUpdateAsync([tagged, untagged], new TransactionBulkChange(AddTags: ["urlaub"]));

        Assert.Equal([untagged], result.ChangedIds);
        Assert.Equal(before, (await Load(service, tagged)).LastChangedAt);
        Assert.Equal(["Urlaub"], (await Load(service, tagged)).Tags.Select(t => t.Name));
    }

    [Fact]
    public async Task BulkUpdate_TagsOnly_SetsModifiedAt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -10m, applyRules: false));
        var before = (await Load(service, id)).LastChangedAt;
        await Task.Delay(20);

        await service.BulkUpdateAsync([id], new TransactionBulkChange(AddTags: ["Neu"]));

        Assert.True((await Load(service, id)).LastChangedAt > before);
    }

    [Fact]
    public async Task BulkUpdate_WithUnknownCategory_ThrowsAndChangesNothing()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var service = new TransactionService(db.Factory);
        var id = await service.SaveAsync(Booking(giro, -10m, applyRules: false));

        await Assert.ThrowsAsync<DomainException>(() => service.BulkUpdateAsync([id],
            new TransactionBulkChange(Category: new FieldChange<int?>(999_999), AddTags: ["x"])));

        Assert.Empty((await Load(service, id)).Tags);
    }
}
