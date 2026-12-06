using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class CategoryTrendTests
{
    private static readonly DateOnly January = new(2026, 1, 1), March = new(2026, 3, 31);

    private static readonly ReportEntry[] Entries =
    [
        ReportFixture.Entry("2026-01-03", -900m, ReportFixture.Miete),
        ReportFixture.Entry("2026-01-06", -300m, ReportFixture.Lebensmittel),
        ReportFixture.Entry("2026-01-08", 3000m, ReportFixture.Gehalt),
        ReportFixture.Entry("2026-02-03", -900m, ReportFixture.Miete),
        ReportFixture.Entry("2026-02-04", -80m, ReportFixture.Strom),
        ReportFixture.Entry("2026-02-07", -50m, null),
        ReportFixture.Entry("2026-03-05", -20m, ReportFixture.Wohnen),
        ReportFixture.Entry("2026-03-06", -250m, ReportFixture.Lebensmittel),
    ];

    private static CategoryTrend Trend(IEnumerable<ReportEntry> entries, int? parentId = null, int topCount = CategoryTrend.DefaultTopCount,
        CategoryDirection direction = CategoryDirection.Expense, TimeGranularity granularity = TimeGranularity.Month) =>
        CategoryTrend.Of(entries, ReportFixture.Classifier, direction, parentId, January, March, granularity, topCount);

    [Fact]
    public void Of_ListsAmountPerCategoryAndMonth_SortedByTotal_WithEmptyMonthsAsZero()
    {
        var trend = Trend(Entries);

        Assert.Equal(3, trend.Periods.Count);
        Assert.Equal(["Wohnen", "Lebensmittel", CategoryBreakdown.UncategorizedName], trend.Segments.Select(s => s.Name));
        Assert.Equal([900m, 980m, 20m], trend.Segments[0].Amounts);
        Assert.Equal([300m, 0m, 250m], trend.Segments[1].Amounts);
        Assert.Equal("#111111", trend.Segments[0].Color);
    }

    [Fact]
    public void TotalOfPeriod_EqualsCategoryBreakdownOfThatPeriod()
    {
        var trend = Trend(Entries);

        for (var i = 0; i < trend.Periods.Count; i++)
        {
            var period = trend.Periods[i];
            var inPeriod = Entries.Where(e => e.Date >= period.From && e.Date <= period.To);
            var ring = CategoryBreakdown.Of(inPeriod, ReportFixture.Classifier, CategoryDirection.Expense, null).Sum(s => s.Amount);
            Assert.Equal(ring, trend.TotalOf(i));
        }
    }

    [Fact]
    public void DrillDown_ShowsChildren_AndDirectAmountOfParentAsOwnSegment()
    {
        var trend = Trend(Entries, ReportFixture.Wohnen);

        Assert.Equal(["Miete", "Strom", "Wohnen (direkt)"], trend.Segments.Select(s => s.Name));
        Assert.True(trend.Segments[2].IsDirect);
        Assert.Equal([0m, 0m, 20m], trend.Segments[2].Amounts);
    }

    [Fact]
    public void Income_IsSeparateFromExpenses()
    {
        var segment = Assert.Single(Trend(Entries, direction: CategoryDirection.Income).Segments);

        Assert.Equal(("Gehalt", 3000m), (segment.Name, segment.Total));
    }

    [Fact]
    public void Refund_InOneMonth_StaysNegative()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-10", -100m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-02-10", 40m, ReportFixture.Lebensmittel),
        };

        Assert.Equal([100m, -40m, 0m], Assert.Single(Trend(entries).Segments).Amounts);
    }

    [Fact]
    public void TopCount_IsChosenOverWholePeriod_RestGoesToOther()
    {
        var trend = Trend(Entries, topCount: 1);

        Assert.Equal(["Wohnen", CategoryTrend.OtherName], trend.Segments.Select(s => s.Name));
        var other = trend.Segments[1];
        Assert.True(other.IsOther);
        Assert.Null(other.CategoryId);
        Assert.Equal([300m, 50m, 250m], other.Amounts);
        Assert.Equal(["Lebensmittel", CategoryBreakdown.UncategorizedName], other.OtherNames);
    }

    [Fact]
    public void SingleCategoryWithoutChildren_IsOneSegmentNamedLikeTheCategory()
    {
        var trend = Trend(Entries, ReportFixture.Lebensmittel);

        var segment = Assert.Single(trend.Segments);
        Assert.Equal(("Lebensmittel", ReportFixture.Lebensmittel), (segment.Name, segment.CategoryId));
        Assert.Equal([300m, 0m, 250m], segment.Amounts);
    }

    [Fact]
    public void Other_IsNotUsedForASingleRemainingCategory()
    {
        var trend = Trend(Entries, topCount: 2);

        Assert.Equal(3, trend.Segments.Count);
        Assert.DoesNotContain(trend.Segments, s => s.IsOther);
    }

    [Fact]
    public void Weeks_AreCutAtTheEdges_AndEntriesOutsideTheRangeAreIgnored()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2025-12-31", -500m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-01-02", -10m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-01-05", -20m, ReportFixture.Lebensmittel),
            ReportFixture.Entry("2026-04-01", -700m, ReportFixture.Lebensmittel),
        };

        var trend = Trend(entries, granularity: TimeGranularity.Week);

        Assert.Equal(new DateRange(January, new DateOnly(2026, 1, 4)), trend.Periods[0]);
        Assert.Equal(new DateRange(new DateOnly(2026, 3, 30), March), trend.Periods[^1]);
        Assert.Equal(30m, Assert.Single(trend.Segments).Total);
        Assert.Equal([10m, 20m], trend.Segments[0].Amounts.Take(2));
    }

    [Fact]
    public void WithoutEntries_IsEmpty_ButKeepsPeriods()
    {
        var trend = Trend([]);

        Assert.True(trend.IsEmpty);
        Assert.Equal(3, trend.Periods.Count);
    }

    [Fact]
    public void WithoutLeadingEmptyPeriods_StartsAtFirstAmount_AndKeepsEmptyPeriodsAfterIt()
    {
        var trend = Trend(Entries, ReportFixture.Strom).WithoutLeadingEmptyPeriods();

        Assert.Equal([new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1)], trend.Periods.Select(p => p.From!.Value));
        Assert.Equal([80m, 0m], Assert.Single(trend.Segments).Amounts);
    }

    [Fact]
    public void WithoutLeadingEmptyPeriods_KeepsGapsInBetween()
    {
        var trend = Trend(Entries, ReportFixture.Lebensmittel).WithoutLeadingEmptyPeriods();

        Assert.Equal(3, trend.Periods.Count);
        Assert.Equal([300m, 0m, 250m], Assert.Single(trend.Segments).Amounts);
    }

    [Fact]
    public void AverageOf_CountsEmptyPeriodsAsZero()
    {
        var trend = Trend(Entries, ReportFixture.Lebensmittel);

        Assert.Equal(550m / 3, trend.AverageOf(trend.Segments, new DateOnly(2026, 4, 1)));
    }

    [Fact]
    public void AverageOf_LeavesOutTheRunningPeriod()
    {
        var trend = Trend(Entries, ReportFixture.Lebensmittel);

        Assert.Equal(150m, trend.AverageOf(trend.Segments, new DateOnly(2026, 3, 31)));
    }

    [Fact]
    public void AverageOf_UsesOnlyTheGivenSegments()
    {
        var trend = Trend(Entries);

        Assert.Equal((300m + 0m + 250m) / 3, trend.AverageOf([trend.Segments[1]], new DateOnly(2026, 4, 1)));
        Assert.Equal(0m, trend.AverageOf([], new DateOnly(2026, 4, 1)));
    }

    [Fact]
    public void AverageOf_IsNullWithoutCompletedPeriod()
    {
        Assert.Null(Trend(Entries).AverageOf(Trend(Entries).Segments, new DateOnly(2026, 1, 15)));
    }

    [Fact]
    public void WithoutLeadingEmptyPeriods_KeepsAllPeriodsOfAnEmptyTrend()
    {
        Assert.Equal(3, Trend([]).WithoutLeadingEmptyPeriods().Periods.Count);
    }
}
