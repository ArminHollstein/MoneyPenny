using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.Tests;

public class DepotToolTipsTests
{
    private static IEnumerable<(string, string?)> Values(IEnumerable<BreakdownRow> rows) =>
        rows.Where(r => r.Kind == BreakdownRowKind.Item).Select(r => (r.Label, r.Amount));

    [Fact]
    public void Return_ShowsEachMeasureWithValue_AndItsMeaningBelow()
    {
        var rows = DepotToolTips.Return(0.068m, 0.215m, new TimeWeightedReturnResult(0.31m, 0.072m, 1200));

        Assert.Equal(
        [
            ("IRR p. a. (geldgewichtet)", MoneyFormat.Percent(0.068m)),
            ("Einfach (gesamt)", MoneyFormat.Percent(0.215m)),
            ("Zeitgewichtet (TWR) p. a.", "+" + MoneyFormat.Percent(0.072m)),
        ], Values(rows));
        Assert.All(rows.Where((_, i) => i % 2 == 1), r => Assert.Equal(BreakdownRowKind.Detail, r.Kind));
    }

    [Fact]
    public void Return_UnderOneYear_ShowsTotalTimeWeightedReturn()
    {
        var rows = DepotToolTips.Return(null, -0.02m, new TimeWeightedReturnResult(-0.015m, null, 200));

        Assert.Equal(
        [
            ("IRR p. a. (geldgewichtet)", "–"),
            ("Einfach (gesamt)", MoneyFormat.Percent(-0.02m)),
            ("Zeitgewichtet (TWR)", MoneyFormat.Percent(-0.015m)),
        ], Values(rows));
    }

    [Fact]
    public void Return_WithoutTimeWeighted_ExplainsTheGap()
    {
        var rows = DepotToolTips.Return(0.05m, 0.1m, null);

        Assert.Contains(("Zeitgewichtet (TWR)", "–"), Values(rows));
        Assert.Contains("Lücken", rows[^1].Label, StringComparison.Ordinal);
    }

    [Fact]
    public void Realized_ListsGainFeesAndTer_AndWarnsAboutMissingTer()
    {
        var rows = DepotToolTips.Realized(250m, 37.5m, 42m, positionsWithoutTer: 2);

        Assert.Equal(
        [
            ("Realisiert (Verkäufe)", MoneyFormat.Format(250m, signed: true)),
            ("Gebühren gesamt", MoneyFormat.Format(37.5m)),
            ("Laufende Kosten (TER) / Jahr", "≈ " + MoneyFormat.Format(42m)),
        ], Values(rows));
        Assert.Equal(BreakdownRowKind.Note, rows[^1].Kind);
        Assert.StartsWith("Bei 2 Position(en) fehlt die TER", rows[^1].Label, StringComparison.Ordinal);
    }

    [Fact]
    public void Realized_WithoutTer_LeavesOutTerRows()
    {
        var rows = DepotToolTips.Realized(-80m, 10m, null, positionsWithoutTer: 3);

        Assert.Equal(
        [
            ("Realisiert (Verkäufe)", MoneyFormat.Format(-80m)),
            ("Gebühren gesamt", MoneyFormat.Format(10m)),
        ], Values(rows));
        Assert.DoesNotContain(rows, r => r.Kind == BreakdownRowKind.Note);
    }
}
