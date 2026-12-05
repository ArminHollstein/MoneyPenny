using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

/// <summary>Gemeinsame Testdaten: Wohnen (fix) › Miete, Strom; Lebensmittel; Gehalt (Einnahme).</summary>
internal static class ReportFixture
{
    public const int Wohnen = 1, Miete = 2, Strom = 3, Lebensmittel = 4, Gehalt = 5;

    public static CategoryClassifier Classifier { get; } = new(new CategoryHierarchy(
    [
        new Category { Id = Wohnen, Name = "Wohnen", IsFixedCost = true, Color = "#111111" },
        new Category { Id = Miete, Name = "Miete", ParentId = Wohnen },
        new Category { Id = Strom, Name = "Strom", ParentId = Wohnen },
        new Category { Id = Lebensmittel, Name = "Lebensmittel" },
        new Category { Id = Gehalt, Name = "Gehalt", Direction = CategoryDirection.Income },
    ]));

    private static int _id;

    public static ReportEntry Entry(string date, decimal amount, int? category, string counterparty = "", int account = 1, int? transactionId = null) =>
        new(transactionId ?? ++_id, account, DateOnly.Parse(date), amount, category, counterparty);
}

public class CashflowStatisticsTests
{
    [Fact]
    public void ByMonth_SplitsFixedAndVariable_AndFillsEmptyMonths()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-05", 3000m, ReportFixture.Gehalt),
            ReportFixture.Entry("2026-01-03", -900m, ReportFixture.Miete),
            ReportFixture.Entry("2026-01-20", -250m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-03-03", -900m, ReportFixture.Miete),
        };

        var months = CashflowStatistics.ByMonth(entries, ReportFixture.Classifier, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));

        Assert.Equal(3, months.Count);
        Assert.Equal((3000m, 1150m, 900m, 250m), (months[0].Summary.Income, months[0].Summary.Expenses, months[0].FixedExpenses, months[0].VariableExpenses));
        Assert.Equal(0m, months[1].Summary.Expenses);
        Assert.Equal(900m, months[2].FixedExpenses);
    }

    [Fact]
    public void FixedCost_IsInheritedFromParent_AndRefundsReduceIt()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -100m, ReportFixture.Strom),
            ReportFixture.Entry("2026-01-10", 30m, ReportFixture.Strom),
        };

        Assert.Equal(70m, CashflowStatistics.FixedExpenses(entries, ReportFixture.Classifier));
    }
}

public class CostKindTests
{
    private static CostKind? KindOf(decimal amount, int? category) =>
        ReportFixture.Classifier.CostKindOf(ReportFixture.Entry("2026-01-03", amount, category));

    [Fact]
    public void Expense_InFixedCategory_IsFixed() =>
        Assert.Equal(CostKind.Fixed, KindOf(-900m, ReportFixture.Wohnen));

    [Fact]
    public void Expense_InSubcategoryOfFixedCategory_InheritsFixed() =>
        Assert.Equal(CostKind.Fixed, KindOf(-900m, ReportFixture.Miete));

    [Fact]
    public void Expense_InOtherCategory_IsVariable() =>
        Assert.Equal(CostKind.Variable, KindOf(-250m, ReportFixture.Lebensmittel));

    [Fact]
    public void Expense_WithoutCategory_IsVariable() =>
        Assert.Equal(CostKind.Variable, KindOf(-50m, null));

    [Fact]
    public void Refund_InExpenseCategory_KeepsTheKindOfItsCategory()
    {
        Assert.Equal(CostKind.Fixed, KindOf(30m, ReportFixture.Strom));
        Assert.Equal(CostKind.Variable, KindOf(30m, ReportFixture.Lebensmittel));
    }

    [Fact]
    public void Income_HasNoCostKind()
    {
        Assert.Null(KindOf(3000m, ReportFixture.Gehalt));
        Assert.Null(KindOf(40m, null));
    }

    [Fact]
    public void AmountOverload_AgreesWithEntryOverload() =>
        Assert.Equal(CostKind.Fixed, ReportFixture.Classifier.CostKindOf(ReportFixture.Strom, -80m));
}

public class CategoryBreakdownTests
{
    private static readonly ReportEntry[] Entries =
    [
        ReportFixture.Entry("2026-01-03", -900m, ReportFixture.Miete),
        ReportFixture.Entry("2026-01-04", -80m, ReportFixture.Strom),
        ReportFixture.Entry("2026-01-05", -20m, ReportFixture.Wohnen),
        ReportFixture.Entry("2026-01-06", -300m, ReportFixture.Lebensmittel),
        ReportFixture.Entry("2026-01-07", -50m, null),
        ReportFixture.Entry("2026-01-08", 3000m, ReportFixture.Gehalt),
    ];

    [Fact]
    public void TopLevel_RollsUpChildren_AndListsUncategorized()
    {
        var shares = CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Expense, null);

        Assert.Equal(["Wohnen", "Lebensmittel", CategoryBreakdown.UncategorizedName], shares.Select(s => s.Name));
        Assert.Equal([1000m, 300m, 50m], shares.Select(s => s.Amount));
        Assert.True(shares[0].CanDrillDown);
        Assert.Equal("#111111", shares[0].Color);
    }

    [Fact]
    public void DrillDown_ShowsChildren_AndDirectAmountOfParent()
    {
        var shares = CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Expense, ReportFixture.Wohnen);

        Assert.Equal(["Miete", "Strom", "Wohnen (direkt)"], shares.Select(s => s.Name));
        Assert.True(shares[2].IsDirect);
        // Unterkategorien: eigene Abstufungen der Elternfarbe; „(direkt)“ behält die Farbe der Elternkategorie.
        Assert.Equal("#111111", shares[2].Color);
        Assert.Equal(3, shares.Select(s => s.Color).Distinct().Count());
    }

    [Fact]
    public void Income_IsSeparateFromExpenses()
    {
        var share = Assert.Single(CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Income, null));
        Assert.Equal(("Gehalt", 3000m), (share.Name, share.Amount));
    }

    [Fact]
    public void WithPrevious_AddsPreviousAmountPerCategory_AndTreatsMissingAsZero()
    {
        var previousEntries = new[]
        {
            ReportFixture.Entry("2025-01-03", -800m, ReportFixture.Miete),
            ReportFixture.Entry("2025-01-06", -350m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2025-01-07", -40m, ReportFixture.Strom),
        };
        var current = CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Expense, null);
        var previous = CategoryBreakdown.Of(previousEntries, ReportFixture.Classifier, CategoryDirection.Expense, null);

        var shares = CategoryBreakdown.WithPrevious(current, previous);

        Assert.Equal([("Wohnen", 840m, 160m), ("Lebensmittel", 350m, -50m), (CategoryBreakdown.UncategorizedName, 0m, 50m)],
            shares.Select(s => (s.Name, s.PreviousAmount!.Value, s.Change!.Value)));
    }

    [Fact]
    public void WithPrevious_MatchesDirectAmountOfParentSeparately()
    {
        var previousEntries = new[]
        {
            ReportFixture.Entry("2025-01-03", -700m, ReportFixture.Miete),
            ReportFixture.Entry("2025-01-05", -10m, ReportFixture.Wohnen),
        };
        var current = CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Expense, ReportFixture.Wohnen);
        var previous = CategoryBreakdown.Of(previousEntries, ReportFixture.Classifier, CategoryDirection.Expense, ReportFixture.Wohnen);

        var shares = CategoryBreakdown.WithPrevious(current, previous);

        Assert.Equal([("Miete", 700m), ("Strom", 0m), ("Wohnen (direkt)", 10m)], shares.Select(s => (s.Name, s.PreviousAmount!.Value)));
    }

    [Fact]
    public void Of_LeavesPreviousAmountEmpty_WithoutComparison()
    {
        var shares = CategoryBreakdown.Of(Entries, ReportFixture.Classifier, CategoryDirection.Expense, null);

        Assert.All(shares, s => Assert.Null(s.Change));
    }
}

public class CounterpartyRankingTests
{
    [Fact]
    public void Top_GroupsSpellingsAndCountsTransactions()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -60m, ReportFixture.Lebensmittel, "REWE Markt"),
            ReportFixture.Entry("2026-01-10", -40m, ReportFixture.Lebensmittel, "rewe  markt"),
            ReportFixture.Entry("2026-01-12", -30m, ReportFixture.Lebensmittel, "REWE Markt"),
            ReportFixture.Entry("2026-01-05", -900m, ReportFixture.Miete, "Vermieter"),
        };

        var top = CounterpartyRanking.Top(entries, ReportFixture.Classifier, CategoryDirection.Expense, 10);

        Assert.Equal([("Vermieter", 900m, 1), ("REWE Markt", 130m, 3)], top.Select(t => (t.Name, t.Amount, t.Count)));
    }
}

public class RecurringDetectorTests
{
    private static readonly DateOnly Today = new(2026, 11, 17);

    private static IEnumerable<ReportEntry> Monthly(string counterparty, decimal amount, int months, int day = 1, int account = 1) =>
        Enumerable.Range(0, months).Select(i =>
            ReportFixture.Entry(new DateOnly(2026, 11, day).AddMonths(-i).ToString("yyyy-MM-dd"), amount, null, counterparty, account));

    [Fact]
    public void DetectsMonthlySubscription_WithNextDate()
    {
        var payment = Assert.Single(RecurringDetector.Detect(Monthly("Netflix", -12.99m, 6, day: 5), Today));

        Assert.Equal((RecurrenceInterval.Monthly, -12.99m, new DateOnly(2026, 12, 5), 6),
            (payment.Interval, payment.Amount, payment.NextDate, payment.Occurrences));
    }

    [Fact]
    public void DetectsYearlyPayment_AndConvertsToMonthlyAmount()
    {
        var entries = new[] { "2023-12-01", "2024-12-02", "2025-12-01" }
            .Select(d => ReportFixture.Entry(d, -120m, null, "Haftpflicht AG"));

        var payment = Assert.Single(RecurringDetector.Detect(entries, Today));

        Assert.Equal((RecurrenceInterval.Yearly, -10m), (payment.Interval, payment.MonthlyAmount));
    }

    [Fact]
    public void IgnoresIrregularPayments_AndEndedContracts()
    {
        var irregular = new[] { "2026-01-03", "2026-01-09", "2026-03-20", "2026-07-01" }
            .Select(d => ReportFixture.Entry(d, -50m, null, "Baumarkt"));
        var ended = Enumerable.Range(0, 6).Select(i =>
            ReportFixture.Entry(new DateOnly(2025, 12, 1).AddMonths(-i).ToString("yyyy-MM-dd"), -30m, null, "Altes Fitnessstudio"));

        Assert.Empty(RecurringDetector.Detect(irregular.Concat(ended), Today));
    }

    [Fact]
    public void StaysActive_WhenAccountDataEndsBeforeNextDueDate()
    {
        // Letzter Import Anfang September: die Oktober- und Novemberabbuchung kann noch gar nicht da sein.
        var entries = Enumerable.Range(0, 5).Select(i =>
            ReportFixture.Entry(new DateOnly(2026, 9, 1).AddMonths(-i).ToString("yyyy-MM-dd"), -9.99m, null, "Spotify", account: 7));

        Assert.Single(RecurringDetector.Detect(entries, Today));
    }

    [Fact]
    public void ListsTheDetectedTransactions_OldestFirst()
    {
        var entries = new[] { "2026-11-05", "2026-09-05", "2026-10-05" }
            .Select((d, i) => ReportFixture.Entry(d, -12.99m, null, "Netflix", transactionId: 500 + i));

        var payment = Assert.Single(RecurringDetector.Detect(entries, Today));

        Assert.Equal([501, 502, 500], payment.TransactionIds);
    }

    [Fact]
    public void SeparatesDifferentAmountsOfSameCounterparty()
    {
        var entries = Monthly("Versicherung", -20m, 4).Concat(Monthly("Versicherung", -85m, 4, day: 15));

        var payments = RecurringDetector.Detect(entries, Today);

        Assert.Equal([-85m, -20m], payments.Select(p => p.Amount));
    }

    [Fact]
    public void MergesSplitsOfOneTransaction()
    {
        var entries = Enumerable.Range(0, 4).SelectMany(i =>
        {
            var date = new DateOnly(2026, 11, 1).AddMonths(-i).ToString("yyyy-MM-dd");
            var id = 9000 + i;
            return new[]
            {
                ReportFixture.Entry(date, -700m, ReportFixture.Miete, "Vermieter", transactionId: id),
                ReportFixture.Entry(date, -100m, ReportFixture.Strom, "Vermieter", transactionId: id),
            };
        });

        var payment = Assert.Single(RecurringDetector.Detect(entries, Today));

        Assert.Equal((-800m, ReportFixture.Miete), (payment.Amount, payment.CategoryId));
    }
}

public class BudgetCalculatorTests
{
    [Fact]
    public void Status_IncludesChildCategories_AndLatestBudgetWins()
    {
        var budgets = new[]
        {
            new Budget { Id = 1, CategoryId = ReportFixture.Wohnen, MonthlyAmount = 900m, ValidFrom = new DateOnly(2025, 1, 1) },
            new Budget { Id = 2, CategoryId = ReportFixture.Wohnen, MonthlyAmount = 1000m, ValidFrom = new DateOnly(2026, 1, 1) },
            new Budget { Id = 3, CategoryId = ReportFixture.Lebensmittel, MonthlyAmount = 300m, ValidFrom = new DateOnly(2025, 1, 1), ValidTo = new DateOnly(2025, 12, 31) },
        };
        var entries = new[]
        {
            ReportFixture.Entry("2026-02-01", -900m, ReportFixture.Miete),
            ReportFixture.Entry("2026-02-10", -150m, ReportFixture.Strom),
            ReportFixture.Entry("2026-03-01", -900m, ReportFixture.Miete),
        };

        var status = Assert.Single(BudgetCalculator.StatusFor(budgets, entries, ReportFixture.Classifier, new DateOnly(2026, 2, 1)));

        Assert.Equal((2, 1000m, 1050m, true, -50m), (status.Budget.Id, status.Planned, status.Actual, status.IsExceeded, status.Remaining));
    }

    private static readonly Budget[] RangeBudgets =
    [
        new() { Id = 1, CategoryId = ReportFixture.Lebensmittel, MonthlyAmount = 300m, ValidFrom = new DateOnly(2026, 1, 1), ValidTo = new DateOnly(2026, 2, 28) },
        new() { Id = 2, CategoryId = ReportFixture.Lebensmittel, MonthlyAmount = 400m, ValidFrom = new DateOnly(2026, 3, 1) },
    ];

    [Fact]
    public void StatusForRange_SumsMonthlyBudgets_AndChangedBudgetsApplyPerMonth()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-15", -250m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-03-02", -500m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-05-02", -999m, ReportFixture.Lebensmittel), // außerhalb des Zeitraums
        };

        var status = Assert.Single(BudgetCalculator.StatusFor(RangeBudgets, entries, ReportFixture.Classifier,
            new DateRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31))));

        Assert.Equal((2, 1000m, 750m), (status.Budget.Id, status.Planned, status.Actual)); // 300 + 300 + 400
    }

    [Fact]
    public void StatusForRange_PartialMonthCountsProRata()
    {
        var entries = new[] { ReportFixture.Entry("2026-03-20", -100m, ReportFixture.Lebensmittel) };

        // 16.-31. März = 16 von 31 Tagen
        var status = Assert.Single(BudgetCalculator.StatusFor(RangeBudgets, entries, ReportFixture.Classifier,
            new DateRange(new DateOnly(2026, 3, 16), new DateOnly(2026, 3, 31))));

        Assert.Equal((206.45m, 100m), (status.Planned, status.Actual));
    }

    private static Budget[] AprilBudget() =>
        [new Budget { Id = 1, CategoryId = ReportFixture.Lebensmittel, MonthlyAmount = 300m, ValidFrom = new DateOnly(2026, 4, 1) }];

    private static readonly DateRange April = new(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));

    [Fact]
    public void StatusForRange_WithAsOf_SplitsPlannedIntoElapsedPart_AndFlagsAheadOfPace()
    {
        var entries = new[] { ReportFixture.Entry("2026-04-05", -180m, ReportFixture.Lebensmittel) };

        var onDay12 = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), entries, ReportFixture.Classifier, April, new DateOnly(2026, 4, 12)));
        var onDay20 = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), entries, ReportFixture.Classifier, April, new DateOnly(2026, 4, 20)));

        Assert.Equal((120m, 0.4m, true), (onDay12.PlannedToDate, onDay12.ElapsedRatio, onDay12.IsAheadOfPace));
        Assert.Equal((200m, false), (onDay20.PlannedToDate, onDay20.IsAheadOfPace));
    }

    [Fact]
    public void StatusForRange_AsOfOutsidePeriod_IsAllOrNothingElapsed()
    {
        var after = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), [], ReportFixture.Classifier, April, new DateOnly(2026, 6, 1)));
        var before = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), [], ReportFixture.Classifier, April, new DateOnly(2026, 3, 1)));
        var none = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), [], ReportFixture.Classifier, April));

        Assert.Equal((300m, 0m, (decimal?)null), (after.PlannedToDate, before.PlannedToDate, none.PlannedToDate));
    }

    [Fact]
    public void StatusForRange_ExceededBudget_IsNotAlsoAheadOfPace()
    {
        var entries = new[] { ReportFixture.Entry("2026-04-02", -350m, ReportFixture.Lebensmittel) };

        var status = Assert.Single(BudgetCalculator.StatusFor(AprilBudget(), entries, ReportFixture.Classifier, April, new DateOnly(2026, 4, 10)));

        Assert.Equal((true, false), (status.IsExceeded, status.IsAheadOfPace));
    }

    [Fact]
    public void StatusForRange_NoBudgetInRange_IsEmpty()
    {
        Assert.Empty(BudgetCalculator.StatusFor(RangeBudgets, [], ReportFixture.Classifier,
            new DateRange(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31))));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(100, "2025-12-31")]
    public void Validate_RejectsInvalidBudgets(int amount, string? validTo)
    {
        var budget = new Budget { MonthlyAmount = amount, ValidFrom = new DateOnly(2026, 1, 1), ValidTo = validTo is null ? null : DateOnly.Parse(validTo) };
        Assert.Throws<DomainException>(budget.Validate);
    }
}

public class BalanceHistoryTests
{
    private static readonly Account Giro = new() { Id = 1, OpeningBalance = 1000m, OpeningDate = new DateOnly(2026, 1, 1) };

    private static readonly BalanceEntry[] Entries =
    [
        new(1, new DateOnly(2025, 11, 15), -200m),
        new(2, new DateOnly(2025, 12, 15), 300m),
        new(3, new DateOnly(2026, 1, 15), 50m),
    ];

    [Theory]
    [InlineData("2025-11-01", 0)]        // vor der ersten Buchung: Konto zählt noch nicht
    [InlineData("2025-11-30", 700)]      // 1000 - 300 (Dezember-Gutschrift steckt im Anfangssaldo)
    [InlineData("2025-12-31", 1000)]
    [InlineData("2026-01-31", 1050)]
    public void BalanceAt_CalculatesBackwardsBeforeOpeningDate(string date, int expected) =>
        Assert.Equal(expected, BalanceHistory.BalanceAt(Giro, Entries, DateOnly.Parse(date)));

    [Fact]
    public void AccountWithoutEarlierBookings_StartsAtOpeningDate() =>
        Assert.Equal(0m, BalanceHistory.BalanceAt(Giro, [], new DateOnly(2025, 12, 31)));
}

public class DepotHistoryTests
{
    private static int _id;

    private static SecurityTransaction Tx(SecurityTransactionType type, string date, decimal qty = 0, decimal price = 0, decimal amount = 0,
        decimal taxes = 0, int security = 1) => new()
    {
        Id = ++_id, Type = type, Date = DateOnly.Parse(date), Quantity = qty, Price = price, Amount = amount, Taxes = taxes, SecurityId = security,
    };

    [Fact]
    public void ValueAt_UsesLatestPriceUpToDate_ElseCostBasis()
    {
        var transactions = new[] { Tx(SecurityTransactionType.Buy, "2026-01-10", 10, 100) };
        var prices = new PriceHistory(
        [
            new SecurityPrice { Id = 1, SecurityId = 1, Date = new DateOnly(2026, 2, 27), Price = 110m },
            new SecurityPrice { Id = 2, SecurityId = 1, Date = new DateOnly(2026, 4, 30), Price = 90m },
        ]);

        Assert.Equal(1000m, DepotHistory.ValueAt(transactions, prices, new DateOnly(2026, 1, 31)).MarketValue);
        Assert.Equal(1100m, DepotHistory.ValueAt(transactions, prices, new DateOnly(2026, 3, 31)).MarketValue);
        Assert.Equal(-100m, DepotHistory.ValueAt(transactions, prices, new DateOnly(2026, 5, 31)).Gain);
        Assert.Equal(0m, DepotHistory.ValueAt(transactions, prices, new DateOnly(2025, 12, 31)).MarketValue);
    }

    [Fact]
    public void PriceHistory_PrefersManualPriceOnSameDay()
    {
        var prices = new PriceHistory(
        [
            new SecurityPrice { Id = 1, SecurityId = 1, Date = new DateOnly(2026, 2, 27), Price = 110m, Source = PriceSource.Manual },
            new SecurityPrice { Id = 2, SecurityId = 1, Date = new DateOnly(2026, 2, 27), Price = 111m, Source = PriceSource.Provider },
        ]);

        Assert.Equal(110m, prices.PriceAt(1, new DateOnly(2026, 2, 27)));
    }

    [Fact]
    public void Dividends_ByYearAndForecastScaledToCurrentHoldings()
    {
        var transactions = new[]
        {
            Tx(SecurityTransactionType.Buy, "2025-01-10", 10, 100),
            Tx(SecurityTransactionType.Dividend, "2025-06-15", amount: 10m, taxes: 2m),
            Tx(SecurityTransactionType.Dividend, "2026-06-15", amount: 12m, taxes: 3m),
            Tx(SecurityTransactionType.Buy, "2026-08-10", 10, 120),
        };

        Assert.Equal([(2025, 10m, 8m), (2026, 12m, 9m)], DividendStatistics.ByYear(transactions).Select(d => (d.Year, d.Gross, d.Net)));
        Assert.Equal(12m, DividendStatistics.LastTwelveMonths(transactions, new DateOnly(2026, 11, 17)));
        // 1,20 € je Stück im letzten Jahr × heute 20 Stück
        Assert.Equal(24m, DividendStatistics.ForecastNextTwelveMonths(transactions, new DateOnly(2026, 11, 17)));
    }
}
