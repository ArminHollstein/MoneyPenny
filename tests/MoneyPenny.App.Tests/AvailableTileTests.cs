using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

public class AvailableTileTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    private static AvailableMoney Money(decimal start = 5490.12m, decimal expenses = 179.39m, decimal setAside = 0, decimal? current = null) =>
        new([new(1, "Giro", start, 0), new(2, "Gemeinschaft", 0, 0)], start, 0m, expenses, setAside, 0m,
            current ?? start - expenses - setAside);

    private static UpcomingPayment Payment(int day, string name, decimal amount, bool overdue = false,
        UpcomingPaymentKind kind = UpcomingPaymentKind.Expense) => new(new DateOnly(2026, 12, day), 1, name, amount, overdue, kind);

    private static readonly UpcomingPaymentList Upcoming = new(
    [
        Payment(30, "Vermieter", 700m), Payment(3, "Hörbuch", 9.95m, overdue: true),
        Payment(13, "→ Extra-Konto", 1000m, kind: UpcomingPaymentKind.Saving),
    ]);

    private static readonly VariableSpendingEstimate Variable = new(
        [new(new DateOnly(2026, 9, 1), 665.40m), new(new DateOnly(2026, 10, 1), 439.63m), new(new DateOnly(2026, 11, 1), 989.92m)],
        TypicalMonth: 665.40m, RemainingDays: 27, ExpectedRest: 579.54m);

    private static string M(decimal amount) => MoneyFormat.Format(amount);

    private static IEnumerable<(BreakdownRowKind, string, string?)> Rows(IEnumerable<BreakdownRow> rows) =>
        rows.Select(r => (r.Kind, r.Label, r.Amount));

    [Fact]
    public void Tile_ShowsStartUpcomingFreeAndExpected_AsRows()
    {
        var tile = AvailableTile.Build(Money(), Upcoming, Variable, Today);

        Assert.Equal(
        [
            (BreakdownRowKind.Item, "Start", M(5490.12m)),
            (BreakdownRowKind.Item, "noch fällig", M(-1709.95m)),
            (BreakdownRowKind.Total, "frei", M(3600.78m)),
            (BreakdownRowKind.Item, "voraussichtlich", "≈ " + M(3021.24m)),
        ], Rows(tile.Rows));
        Assert.Equal($"{0.0327m.ToString("P0", MoneyFormat.Culture)} ausgegeben", tile.SpentText);
    }

    [Fact]
    public void Tile_WithoutUpcomingAndEstimate_ShowsOnlyStart()
    {
        var tile = AvailableTile.Build(Money(), UpcomingPaymentList.Empty, null, Today);

        Assert.Equal([(BreakdownRowKind.Item, "Start", M(5490.12m))], Rows(tile.Rows));
        Assert.DoesNotContain(tile.ToolTipRows, r => r.Label.StartsWith("Noch fällig", StringComparison.Ordinal));
        Assert.DoesNotContain(tile.ToolTipRows, r => r.Label == "Übliche variable Ausgaben");
    }

    [Fact]
    public void Tile_Overdrawn_HasNoSpentTextAndEmptyBar()
    {
        var tile = AvailableTile.Build(Money(start: -100m, expenses: 20m), UpcomingPaymentList.Empty, null, Today);

        Assert.Null(tile.SpentText);
        Assert.Equal(0, tile.SpentPercent);
    }

    [Fact]
    public void ToolTip_Balance_IsTableWithTotal_AndSetAsideOnlyWhenPresent()
    {
        var rows = AvailableTile.Build(Money(setAside: 200m), UpcomingPaymentList.Empty, null, Today).ToolTipRows;

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Seit Monatsbeginn (Giro, Gemeinschaft)", null),
            (BreakdownRowKind.Item, "Start (Ende November)", M(5490.12m)),
            (BreakdownRowKind.Item, "+ Einnahmen", M(0m)),
            (BreakdownRowKind.Item, "− Ausgaben", M(179.39m)),
            (BreakdownRowKind.Item, "− zurückgelegt (auf andere Konten)", M(200m)),
            (BreakdownRowKind.Total, "= jetzt", M(5110.73m)),
        ], Rows(rows.Take(6)));
        Assert.Equal((BreakdownRowKind.Note, "Klick: Auswertungen › Abos & Verträge"), (rows[^1].Kind, rows[^1].Label));
    }

    [Fact]
    public void ToolTip_Upcoming_GroupsExpensesAndSavings_LargestFirst_MarksOverdue()
    {
        var rows = AvailableTile.Build(Money(), Upcoming, null, Today).ToolTipRows;
        var start = rows.ToList().FindIndex(r => r.Label == "Noch fällig bis 31.12.");

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Noch fällig bis 31.12.", null),
            (BreakdownRowKind.Item, "Ausgaben", M(709.95m)),
            (BreakdownRowKind.SubItem, "30.12.  Vermieter", M(700m)),
            (BreakdownRowKind.SubItem, "03.12.  Hörbuch (überfällig)", M(9.95m)),
            (BreakdownRowKind.Item, "Sparraten", M(1000m)),
            (BreakdownRowKind.SubItem, "13.12.  → Extra-Konto", M(1000m)),
            (BreakdownRowKind.Total, "frei", M(3600.78m)),
        ], Rows(rows.Skip(start).Take(7)));
    }

    [Fact]
    public void ToolTip_Upcoming_ShowsAtMostTenPerGroup()
    {
        var many = new UpcomingPaymentList(Enumerable.Range(1, 13).Select(i => Payment(i, $"Zahlung {i}", i)).ToList());

        var rows = AvailableTile.Build(Money(), many, null, Today).ToolTipRows;

        Assert.Equal(AvailableTile.MaxListed, rows.Count(r => r.Kind == BreakdownRowKind.SubItem && r.Amount is not null));
        Assert.Contains(rows, r => r.Label == "… und 3 weitere");
    }

    [Fact]
    public void ToolTip_Variable_ShowsMonthsMedianRestAndExpectedLeft()
    {
        var rows = AvailableTile.Build(Money(), Upcoming, Variable, Today).ToolTipRows;
        var start = rows.ToList().FindIndex(r => r.Label == "Übliche variable Ausgaben");

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Übliche variable Ausgaben", null),
            (BreakdownRowKind.Item, "Sep / Okt / Nov", "665 / 440 / 990 €"),
            (BreakdownRowKind.Item, "typisch im Monat (Median)", M(665.40m)),
            (BreakdownRowKind.Item, "für 27 Resttage", "≈ " + M(579.54m)),
            (BreakdownRowKind.Total, "voraussichtlich übrig", "≈ " + M(3021.24m)),
        ], Rows(rows.Skip(start).Take(5)));
    }

    [Fact]
    public void ToolTip_Difference_AddsNote()
    {
        var rows = AvailableTile.Build(Money(current: 5000m), UpcomingPaymentList.Empty, null, Today).ToolTipRows;

        Assert.Contains(rows, r => r.Kind == BreakdownRowKind.Note && r.Label.StartsWith("Abweichung", StringComparison.Ordinal));
    }
}
