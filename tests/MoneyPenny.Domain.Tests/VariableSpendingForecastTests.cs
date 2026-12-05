using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class VariableSpendingForecastTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    private static readonly CategoryClassifier Classifier = new(new CategoryHierarchy(
    [
        new Category { Id = 1, Name = "Gehalt", Direction = CategoryDirection.Income },
        new Category { Id = 10, Name = "Lebensmittel", Direction = CategoryDirection.Expense },
        new Category { Id = 20, Name = "Wohnen", Direction = CategoryDirection.Expense, IsFixedCost = true },
        new Category { Id = 21, Name = "Strom", ParentId = 20, Direction = CategoryDirection.Expense },
    ]));

    private static int _nextId;

    private static ReportEntry Entry(int month, decimal amount, int? category, int? id = null) =>
        new(id ?? ++_nextId, 1, new DateOnly(2026, month, 10), amount, category, "Gegenseite");

    private static VariableSpendingEstimate? Estimate(IEnumerable<ReportEntry> entries, params int[] recurringIds) =>
        VariableSpendingForecast.Estimate(entries, Classifier, recurringIds.ToHashSet(), Today);

    [Fact]
    public void TypicalMonth_IsMedianOfLastThreeFullMonths_SpreadOverRemainingDays()
    {
        // Sep. 600, Okt. 1.500 (Laptop), Nov. 620 → Median 620; 5.–31.12. = 27 von 31 Tagen.
        var estimate = Estimate([Entry(9, -600m, 10), Entry(10, -1500m, 10), Entry(11, -620m, null), Entry(8, -9999m, 10), Entry(12, -300m, 10)])!;

        Assert.Equal([600m, 1500m, 620m], estimate.Months.Select(m => m.Amount));
        Assert.Equal(new DateOnly(2026, 9, 1), estimate.Months[0].Month);
        Assert.Equal((620m, 27), (estimate.TypicalMonth, estimate.RemainingDays));
        Assert.Equal(Math.Round(620m * 27 / 31, 2), estimate.ExpectedRest);
    }

    [Fact]
    public void FixedCosts_IncludingInherited_Income_AndRecurringPayments_AreLeftOut()
    {
        var estimate = Estimate(
        [
            Entry(9, -100m, 10), Entry(10, -100m, 10), Entry(11, -100m, 10),
            Entry(11, -900m, 20), Entry(11, -80m, 21), Entry(11, 3000m, 1), Entry(11, -13m, 10, id: 500),
        ], 500)!;

        Assert.Equal(100m, estimate.Months[2].Amount);
    }

    [Fact]
    public void Refund_ReducesVariableSpending()
    {
        var estimate = Estimate([Entry(9, -100m, 10), Entry(10, -100m, 10), Entry(11, -100m, 10), Entry(11, 40m, 10)])!;

        Assert.Equal(60m, estimate.Months[2].Amount);
    }

    [Fact]
    public void MonthWithoutAnyBooking_GivesNoEstimate()
    {
        Assert.Null(Estimate([Entry(10, -100m, 10), Entry(11, -100m, 10)]));
    }

    [Fact]
    public void LastDayOfMonth_CountsOneDay()
    {
        var estimate = VariableSpendingForecast.Estimate([Entry(9, -310m, 10), Entry(10, -310m, 10), Entry(11, -310m, 10)],
            Classifier, new HashSet<int>(), new DateOnly(2026, 12, 31))!;

        Assert.Equal((1, 10m), (estimate.RemainingDays, estimate.ExpectedRest));
    }

    [Fact]
    public void NegativeMedian_AfterLargeRefunds_CountsAsZero()
    {
        var estimate = Estimate([Entry(9, 100m, 10), Entry(10, 100m, 10), Entry(11, -50m, 10)])!;

        Assert.Equal((0m, 0m), (estimate.TypicalMonth, estimate.ExpectedRest));
    }
}
