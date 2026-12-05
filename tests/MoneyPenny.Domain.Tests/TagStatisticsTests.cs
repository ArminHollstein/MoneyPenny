using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class TagStatisticsTests
{
    private static IReadOnlyDictionary<int, IReadOnlyList<string>> Tags(params (int Id, string[] Names)[] items) =>
        items.ToDictionary(i => i.Id, i => (IReadOnlyList<string>)i.Names);

    private static IReadOnlyList<TagTotal> Run(ReportEntry[] entries, IReadOnlyDictionary<int, IReadOnlyList<string>> tags) =>
        TagStatistics.ByTag(entries, tags, ReportFixture.Classifier);

    [Fact]
    public void ByTag_SumsExpensesAndIncomePerTag_LargestExpensesFirst()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -100m, ReportFixture.Lebensmittel, transactionId: 1),
            ReportFixture.Entry("2026-01-04", -250m, ReportFixture.Lebensmittel, transactionId: 2),
            ReportFixture.Entry("2026-01-05", 40m, ReportFixture.Lebensmittel, transactionId: 3),
            ReportFixture.Entry("2026-01-06", 3000m, ReportFixture.Gehalt, transactionId: 4),
        };

        var totals = Run(entries, Tags((1, ["Haushalt"]), (2, ["Urlaub"]), (3, ["Urlaub"]), (4, ["Haushalt"])));

        Assert.Equal(["Urlaub", "Haushalt"], totals.Select(t => t.Name));
        Assert.Equal((210m, 0m, 2), (totals[0].Expenses, totals[0].Income, totals[0].Count));
        Assert.Equal((100m, 3000m, 2900m, 2), (totals[1].Expenses, totals[1].Income, totals[1].Balance, totals[1].Count));
    }

    [Fact]
    public void ByTag_BookingWithSeveralTags_CountsFullyForEach()
    {
        var entries = new[] { ReportFixture.Entry("2026-01-03", -80m, ReportFixture.Lebensmittel, transactionId: 1) };

        var totals = Run(entries, Tags((1, ["Urlaub", "Familie"])));

        Assert.Equal(2, totals.Count);
        Assert.All(totals, t => Assert.Equal((80m, 1), (t.Expenses, t.Count)));
    }

    [Fact]
    public void ByTag_SplitBooking_CountsOnceButSumsAllParts()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -60m, ReportFixture.Lebensmittel, transactionId: 1),
            ReportFixture.Entry("2026-01-03", -40m, ReportFixture.Strom, transactionId: 1),
        };

        var total = Assert.Single(Run(entries, Tags((1, ["Umzug"]))));

        Assert.Equal((100m, 1), (total.Expenses, total.Count));
    }

    [Fact]
    public void ByTag_IgnoresCaseAndDuplicateTagsOnOneBooking()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -10m, ReportFixture.Lebensmittel, transactionId: 1),
            ReportFixture.Entry("2026-01-04", -20m, ReportFixture.Lebensmittel, transactionId: 2),
        };

        var total = Assert.Single(Run(entries, Tags((1, ["Urlaub", "urlaub"]), (2, ["URLAUB"]))));

        Assert.Equal((30m, 2), (total.Expenses, total.Count));
    }

    [Fact]
    public void ByTag_UntaggedBookings_AreIgnored()
    {
        var entries = new[] { ReportFixture.Entry("2026-01-03", -10m, ReportFixture.Lebensmittel, transactionId: 1) };

        Assert.Empty(Run(entries, Tags()));
    }

    [Fact]
    public void ByTag_RefundReducesExpenses()
    {
        var entries = new[]
        {
            ReportFixture.Entry("2026-01-03", -100m, ReportFixture.Strom, transactionId: 1),
            ReportFixture.Entry("2026-01-10", 30m, ReportFixture.Strom, transactionId: 2),
        };

        var total = Assert.Single(Run(entries, Tags((1, ["Nebenkosten"]), (2, ["Nebenkosten"]))));

        Assert.Equal((70m, 0m), (total.Expenses, total.Income));
    }
}
