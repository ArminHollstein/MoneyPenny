using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class ReportIntegrationTests
{
    private static readonly DateOnly Today = new(2026, 11, 17);

    private static TransactionDraft Booking(int accountId, decimal amount, int? categoryId, DateOnly date, string counterparty = "Händler") =>
        new(null, accountId, date, null, amount, counterparty, null, "Zweck", null, null, [new SplitLine(amount, categoryId)], [], false);

    private static async Task<int> CategoryId(TestDatabase db, string name) =>
        (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == name).Id;

    /// <summary>Drei Monate mit Gehalt, Miete (Fixkosten) und Supermarkt, dazu eine Umbuchung, die nirgends zählen darf.</summary>
    private static async Task<int> SeedAsync(TestDatabase db)
    {
        var giro = await db.CreateAccountAsync("Girokonto", 1000m, openingDate: new DateOnly(2026, 8, 1));
        var gehalt = await CategoryId(db, "Gehalt");
        var miete = await CategoryId(db, "Miete");
        var supermarkt = await CategoryId(db, "Supermarkt");
        var transactions = new TransactionService(db.Factory);
        foreach (var month in new[] { 8, 9, 10 })
        {
            await transactions.SaveAsync(Booking(giro, 3000m, gehalt, new DateOnly(2026, month, 1), "Arbeitgeber"));
            await transactions.SaveAsync(Booking(giro, -900m, miete, new DateOnly(2026, month, 3), "Vermieter"));
            await transactions.SaveAsync(Booking(giro, -300m, supermarkt, new DateOnly(2026, month, 12), "REWE"));
        }
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 0m, openingDate: new DateOnly(2026, 8, 1));
        await transactions.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, 10, 20), 500m, "Sparen"));
        return giro;
    }

    [Fact]
    public async Task Cashflow_SumsRegularBookingsByMonth_AndRanksCounterparties()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);

        var report = await new CashflowReportService(db.Factory).GetCashflowAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 11, 30));

        Assert.Equal(4, report.Months.Count);
        Assert.Equal((9000m, 3600m, 2700m), (report.Total.Income, report.Total.Expenses, report.FixedExpenses));
        Assert.Equal(0.6m, report.Total.SavingsRate);
        Assert.Equal(["Vermieter", "REWE"], report.TopPayees.Select(p => p.Name));
        Assert.Null(report.PreviousYear); // Buchungen reichen nicht ein Jahr zurück – kein verzerrter Vergleich
        Assert.Equal(new DateOnly(2026, 8, 1), await new CashflowReportService(db.Factory).GetFirstBookingDateAsync());
    }

    [Fact]
    public async Task TagTotals_SumPerTag_ForRegularBookingsInPeriodAndScope()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Girokonto", 0m, openingDate: new DateOnly(2026, 1, 1));
        var tages = await db.CreateAccountAsync("Tagesgeld", 0m, openingDate: new DateOnly(2026, 1, 1));
        var supermarkt = await CategoryId(db, "Supermarkt");
        var transactions = new TransactionService(db.Factory);
        TransactionDraft Tagged(int account, decimal amount, DateOnly date, params string[] tags) =>
            Booking(account, amount, supermarkt, date) with { Tags = tags };
        await transactions.SaveAsync(Tagged(giro, -100m, new DateOnly(2026, 5, 2), "Urlaub", "Familie"));
        await transactions.SaveAsync(Tagged(giro, -50m, new DateOnly(2026, 5, 20), "Urlaub"));
        await transactions.SaveAsync(Tagged(tages, -25m, new DateOnly(2026, 5, 21), "Urlaub"));
        await transactions.SaveAsync(Tagged(giro, -999m, new DateOnly(2026, 7, 1), "Urlaub")); // außerhalb des Zeitraums
        await transactions.SaveAsync(Tagged(giro, -10m, new DateOnly(2026, 5, 3))); // ohne Tag
        var reports = new CashflowReportService(db.Factory);

        var all = await reports.GetTagTotalsAsync(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31));
        var onlyGiro = await reports.GetTagTotalsAsync(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), new HashSet<int> { giro });

        Assert.Equal([("Urlaub", 175m, 3), ("Familie", 100m, 1)], all.Select(t => (t.Name, t.Expenses, t.Count)));
        Assert.Equal([("Urlaub", 150m, 2), ("Familie", 100m, 1)], onlyGiro.Select(t => (t.Name, t.Expenses, t.Count)));
    }

    [Fact]
    public async Task FirstBookingDate_CanBeLimitedToAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var alt = await db.CreateAccountAsync("Altes Konto", 0m, openingDate: new DateOnly(2025, 1, 1));
        var neu = await db.CreateAccountAsync("Neues Konto", 0m, openingDate: new DateOnly(2026, 10, 1));
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Booking(alt, -10m, null, new DateOnly(2025, 3, 1)));
        await transactions.SaveAsync(Booking(neu, -20m, null, new DateOnly(2026, 10, 5)));
        var reports = new CashflowReportService(db.Factory);

        Assert.Equal(new DateOnly(2025, 3, 1), await reports.GetFirstBookingDateAsync());
        Assert.Equal(new DateOnly(2026, 10, 5), await reports.GetFirstBookingDateAsync(new HashSet<int> { neu }));
        Assert.Null(await reports.GetFirstBookingDateAsync(new HashSet<int>()));
    }

    [Fact]
    public async Task FirstIncomeOrExpenseDate_IgnoresTransfers()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Girokonto", 0m, openingDate: new DateOnly(2022, 5, 1));
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 0m, openingDate: new DateOnly(2022, 5, 1));
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2022, 5, 10), 100m, "Sparen"));
        await transactions.SaveAsync(Booking(giro, -25m, null, new DateOnly(2024, 2, 3)));
        var reports = new CashflowReportService(db.Factory);

        Assert.Equal(new DateOnly(2022, 5, 10), await reports.GetFirstBookingDateAsync());
        Assert.Equal(new DateOnly(2024, 2, 3), await reports.GetFirstIncomeOrExpenseDateAsync());
        Assert.Equal(new DateOnly(2024, 2, 3), await reports.GetFirstIncomeOrExpenseDateAsync(new HashSet<int> { giro }));
        Assert.Null(await reports.GetFirstIncomeOrExpenseDateAsync(new HashSet<int> { tagesgeld }));
    }

    [Fact]
    public async Task CategoryBreakdown_DrillsIntoParent()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);
        var service = new CashflowReportService(db.Factory);

        var top = await service.GetCategoryBreakdownAsync(new DateOnly(2026, 1, 1), Today, CategoryDirection.Expense, null);
        var wohnen = top.Shares.First(s => s.Name == "Wohnen");
        var children = await service.GetCategoryBreakdownAsync(new DateOnly(2026, 1, 1), Today, CategoryDirection.Expense, wohnen.CategoryId);

        Assert.Equal((2700m, true), (wohnen.Amount, wohnen.CanDrillDown));
        Assert.Equal(("Miete", 2700m), (children.Shares.Single().Name, children.Shares.Single().Amount));
        Assert.Equal(["Wohnen"], children.Path.Select(c => c.Name));
    }

    [Fact]
    public async Task CategoryBreakdown_ComparesWithPreviousYear_OnlyWhenHistoryReachesBack()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Girokonto", 0m, openingDate: new DateOnly(2025, 1, 1));
        var supermarkt = await CategoryId(db, "Supermarkt");
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveAsync(Booking(giro, -50m, supermarkt, new DateOnly(2025, 2, 10)));
        await transactions.SaveAsync(Booking(giro, -200m, supermarkt, new DateOnly(2025, 3, 5)));
        await transactions.SaveAsync(Booking(giro, -260m, supermarkt, new DateOnly(2026, 3, 5)));
        var service = new CashflowReportService(db.Factory);

        var withComparison = await service.GetCategoryBreakdownAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), CategoryDirection.Expense, null);
        var withoutHistory = await service.GetCategoryBreakdownAsync(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31), CategoryDirection.Expense, null);

        var share = Assert.Single(withComparison.Shares);
        Assert.Equal((260m, 200m, 60m), (share.Amount, share.PreviousAmount, share.Change));
        Assert.All(withoutHistory.Shares, s => Assert.Null(s.PreviousAmount));
    }

    [Fact]
    public async Task CategoryTrend_SumsPerMonthAndCategory_WithoutTransfers_AndRespectsAccountScope()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await SeedAsync(db);
        var service = new CashflowReportService(db.Factory);
        var (from, to) = (new DateOnly(2026, 8, 1), new DateOnly(2026, 10, 31));

        var trend = await service.GetCategoryTrendAsync(from, to, TimeGranularity.Month, CategoryDirection.Expense, null);
        var wohnen = trend.Segments.Single(s => s.Name == "Wohnen");
        var onlyGiro = await service.GetCategoryTrendAsync(from, to, TimeGranularity.Month, CategoryDirection.Expense, null, new HashSet<int> { giro });
        var otherAccounts = await service.GetCategoryTrendAsync(from, to, TimeGranularity.Month, CategoryDirection.Expense, null, new HashSet<int>());
        var children = await service.GetCategoryTrendAsync(from, to, TimeGranularity.Quarter, CategoryDirection.Expense, wohnen.CategoryId);

        Assert.Equal(3, trend.Periods.Count);
        Assert.Equal([900m, 900m, 900m], wohnen.Amounts);
        Assert.Equal([1200m, 1200m, 1200m], Enumerable.Range(0, 3).Select(trend.TotalOf)); // Umbuchung zählt nicht
        Assert.Equal(trend.Segments.Count, onlyGiro.Segments.Count);
        Assert.True(otherAccounts.IsEmpty);
        var miete = Assert.Single(children.Segments);
        Assert.Equal("Miete", miete.Name);
        Assert.Equal([1800m, 900m], miete.Amounts); // Quartal 3 ab August angeschnitten, Quartal 4 nur Oktober
    }

    [Fact]
    public async Task AverageSavings_UsesCompletedMonthsOnly_StartingAtFirstBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await SeedAsync(db);
        var service = new CashflowReportService(db.Factory);

        // Gehalt 3.000 €, Miete 900 €, Supermarkt 300 € in August bis Oktober; der November läuft noch.
        var average = await service.GetAverageSavingsAsync(new DateOnly(2026, 11, 17));
        var fewMonths = await service.GetAverageSavingsAsync(new DateOnly(2026, 11, 17), maxMonths: 2);
        var tooEarly = await service.GetAverageSavingsAsync(new DateOnly(2026, 8, 20));

        Assert.Equal((1800m, 3), (average!.Monthly, average.Months));
        Assert.Equal(2, fewMonths!.Months);
        Assert.Null(tooEarly);
        Assert.Null(await service.GetAverageSavingsAsync(new DateOnly(2026, 11, 17), accountIds: new HashSet<int> { giro + 99 }));
    }

    [Fact]
    public async Task Wealth_TracksMonthEndBalancesOfAllAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);

        var report = await new WealthReportService(db.Factory).GetWealthAsync(new DateOnly(2026, 8, 1), Today);

        Assert.False(report.IsDaily);
        Assert.Equal([new DateOnly(2026, 8, 31), new DateOnly(2026, 9, 30), new DateOnly(2026, 10, 31), Today], report.Dates);
        // Start 1.000 €, je Monat +1.800 €; die Umbuchung verschiebt nur zwischen den Konten.
        Assert.Equal([2800m, 4600m, 6400m, 6400m], report.NetWorth);
        Assert.Equal(500m, report.Series.Single(s => s.Name == "Tagesgeld").End);
        Assert.Equal((0m, 6400m), (report.StartNetWorth, report.Change));
    }

    [Fact]
    public async Task Wealth_InShortRange_IsDaily_AndChangesFromTheDayBefore()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);

        var report = await new WealthReportService(db.Factory).GetWealthAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        Assert.True(report.IsDaily);
        Assert.Equal(31, report.Dates.Count);
        Assert.Equal((4600m, 6400m, 1800m), (report.StartNetWorth, report.EndNetWorth, report.Change));
    }

    [Fact]
    public async Task Wealth_OnlyIncludesSelectedAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await SeedAsync(db);

        var report = await new WealthReportService(db.Factory).GetWealthAsync(new DateOnly(2026, 8, 1), Today, new HashSet<int> { giro });

        Assert.Equal("Girokonto", report.Series.Single().Name);
        Assert.Equal(5900m, report.EndNetWorth); // ohne die 500 € auf dem Tagesgeld
    }

    [Fact]
    public async Task Budgets_IgnoreSpendingOnArchivedAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);
        var old = await db.CreateAccountAsync("Altes Konto", 0m, openingDate: new DateOnly(2026, 8, 1));
        var lebensmittel = await CategoryId(db, "Lebensmittel");
        await new TransactionService(db.Factory).SaveAsync(Booking(old, -50m, lebensmittel, new DateOnly(2026, 10, 15)));
        var budgets = new BudgetService(db.Factory);
        await budgets.SaveAsync(new BudgetDraft(null, lebensmittel, 250m, new DateOnly(2026, 9, 14), null));
        var october = (new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        Assert.Equal(350m, Assert.Single(await budgets.GetStatusAsync(october.Item1, october.Item2)).Status.Actual);

        await new AccountService(db.Factory).SetArchivedAsync(old, archived: true);

        Assert.Equal(300m, Assert.Single(await budgets.GetStatusAsync(october.Item1, october.Item2)).Status.Actual);
    }

    [Fact]
    public async Task Budgets_CompareSpendingWithPlan()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);
        var budgets = new BudgetService(db.Factory);
        var lebensmittel = await CategoryId(db, "Lebensmittel");

        await budgets.SaveAsync(new BudgetDraft(null, lebensmittel, 250m, new DateOnly(2026, 9, 14), null));
        var status = Assert.Single(await budgets.GetStatusAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        Assert.Equal(("Lebensmittel", 250m, 300m, true), (status.CategoryPath, status.Status.Planned, status.Status.Actual, status.Status.IsExceeded));
        Assert.Equal(new DateOnly(2026, 9, 1), status.Status.Budget.ValidFrom);
        Assert.Empty(await budgets.GetStatusAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31)));
        var quarter = Assert.Single(await budgets.GetStatusAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 10, 31)));
        Assert.Equal((500m, 600m), (quarter.Status.Planned, quarter.Status.Actual)); // Budget ab September: 2 Monate à 250 €, nur deren Ausgaben
        var gehalt = await CategoryId(db, "Gehalt");
        await Assert.ThrowsAsync<DomainException>(() => budgets.SaveAsync(new BudgetDraft(null, gehalt, 100m, Today, null)));
    }

    [Fact]
    public async Task Recurring_DetectsRentAndSalary()
    {
        await using var db = await TestDatabase.CreateAsync();
        await SeedAsync(db);

        var payments = await new RecurringPaymentService(db.Factory).DetectAsync(new DateOnly(2026, 1, 1), Today);

        Assert.Equal(["Vermieter", "REWE", "Arbeitgeber"], payments.Select(p => p.Payment.Counterparty));
        Assert.Equal(("Girokonto", "Wohnen › Miete"), (payments[0].AccountName, payments[0].CategoryPath));
    }

    [Fact]
    public async Task Recurring_WithSavings_FindsStandingOrderToSavingsAccount_OnlyWhenAskedFor()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync("Giro", 1000m);
        var shared = await db.CreateAccountAsync("Gemeinschaft", 100m);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 5000m, Domain.Banking.AccountType.Savings);
        var transactions = new TransactionService(db.Factory);
        foreach (var month in new[] { 8, 9, 10 })
        {
            await transactions.SaveTransferAsync(new TransferDraft(null, giro, tagesgeld, new DateOnly(2026, month, 15), 200m, "Sparrate"));
            await transactions.SaveTransferAsync(new TransferDraft(null, giro, shared, new DateOnly(2026, month, 20), 300m, "Haushalt"));
        }
        var service = new RecurringPaymentService(db.Factory);

        Assert.Empty(await service.DetectAsync(new DateOnly(2026, 1, 1), Today));
        var saving = Assert.Single(await service.DetectAsync(new DateOnly(2026, 1, 1), Today, includeSavings: true));
        Assert.Equal(("→ Tagesgeld", -200m, true, "Giro"), (saving.Payment.Counterparty, saving.Payment.Amount, saving.IsSaving, saving.AccountName));

        // Nur das Gemeinschaftskonto gewählt: von dort geht nichts ab.
        Assert.Empty(await service.DetectAsync(new DateOnly(2026, 1, 1), Today, new HashSet<int> { shared }, includeSavings: true));
    }

    [Fact]
    public async Task Recurring_IgnoresArchivedAccounts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await SeedAsync(db);
        await new AccountService(db.Factory).SetArchivedAsync(giro, archived: true);

        Assert.Empty(await new RecurringPaymentService(db.Factory).DetectAsync(new DateOnly(2026, 1, 1), Today));
    }
}
