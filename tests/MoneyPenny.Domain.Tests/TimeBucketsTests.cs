using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class TimeBucketsTests
{
    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    [Theory]
    [InlineData(TimeGranularity.Day, 2026, 12, 3)]
    [InlineData(TimeGranularity.Week, 2026, 11, 30)] // Donnerstag 03.12. → Montag 30.11.
    [InlineData(TimeGranularity.Month, 2026, 12, 1)]
    [InlineData(TimeGranularity.Quarter, 2026, 10, 1)]
    [InlineData(TimeGranularity.HalfYear, 2026, 7, 1)]
    [InlineData(TimeGranularity.Year, 2026, 1, 1)]
    public void StartOf_FindsBeginningOfBucket(TimeGranularity granularity, int year, int month, int day)
    {
        Assert.Equal(D(year, month, day), TimeBuckets.StartOf(D(2026, 12, 3), granularity));
    }

    [Fact]
    public void StartOf_Week_OnSunday_IsPreviousMonday()
    {
        Assert.Equal(D(2026, 11, 30), TimeBuckets.StartOf(D(2026, 12, 6), TimeGranularity.Week));
    }

    [Fact]
    public void Between_CutsFirstAndLastBucketToPeriod()
    {
        var weeks = TimeBuckets.Between(D(2026, 12, 3), D(2026, 12, 15), TimeGranularity.Week);

        Assert.Equal(
            [(D(2026, 12, 3), D(2026, 12, 6)), (D(2026, 12, 7), D(2026, 12, 13)), (D(2026, 12, 14), D(2026, 12, 15))],
            weeks.Select(w => (w.From!.Value, w.To!.Value)));
    }

    [Fact]
    public void Between_QuartersAcrossYearEnd()
    {
        var quarters = TimeBuckets.Between(D(2025, 11, 1), D(2026, 4, 30), TimeGranularity.Quarter);

        Assert.Equal([D(2025, 11, 1), D(2026, 1, 1), D(2026, 4, 1)], quarters.Select(q => q.From!.Value));
        Assert.Equal([D(2025, 12, 31), D(2026, 3, 31), D(2026, 4, 30)], quarters.Select(q => q.To!.Value));
    }

    [Fact]
    public void ByPeriod_SumsEntriesPerBucket_WithEmptyBucketsAsZero()
    {
        var classifier = new CategoryClassifier(new CategoryHierarchy(
        [
            new Category { Id = 1, Name = "Gehalt", Direction = CategoryDirection.Income },
            new Category { Id = 2, Name = "Miete", Direction = CategoryDirection.Expense, IsFixedCost = true },
            new Category { Id = 3, Name = "Lebensmittel", Direction = CategoryDirection.Expense },
        ]));
        ReportEntry Entry(DateOnly date, decimal amount, int category) => new(0, 1, date, amount, category, "Gegenseite");

        var halfYears = CashflowStatistics.ByPeriod(
            [Entry(D(2026, 2, 1), 3000m, 1), Entry(D(2026, 3, 1), -900m, 2), Entry(D(2026, 5, 9), -50m, 3), Entry(D(2026, 12, 1), -10m, 3)],
            classifier, D(2026, 1, 1), D(2027, 3, 31), TimeGranularity.HalfYear);

        Assert.Equal([D(2026, 1, 1), D(2026, 7, 1), D(2027, 1, 1)], halfYears.Select(h => h.Start));
        Assert.Equal((3000m, 950m, 900m, 50m), (halfYears[0].Summary.Income, halfYears[0].Summary.Expenses, halfYears[0].FixedExpenses,
            halfYears[0].VariableExpenses));
        Assert.Equal((10m, 0m), (halfYears[1].Summary.Expenses, halfYears[2].Summary.Expenses));
        Assert.Equal(D(2027, 3, 31), halfYears[2].End);
    }
}
