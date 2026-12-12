using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.Tests;

public class DashboardToolTipsTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly DateRange PreviousMonth = new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 5));

    private static AccountBalance Account(int id, AccountType type, decimal balance) => new(id, $"Konto {id}", null, type, null, balance);

    private static string M(decimal amount, bool signed = false) => MoneyFormat.Format(amount, signed);

    private static IEnumerable<(BreakdownRowKind, string, string?)> Rows(IEnumerable<BreakdownRow> rows) =>
        rows.Where(r => r.Kind != BreakdownRowKind.Note).Select(r => (r.Kind, r.Label, r.Amount));

    [Fact]
    public void NetWorth_GroupsAccountsByType_AddsDepots_AndSubtractsLoans()
    {
        var accounts = new[]
        {
            Account(1, AccountType.Checking, 1200m), Account(2, AccountType.Checking, 300m),
            Account(3, AccountType.Savings, 5000m), Account(4, AccountType.Loan, -8000m),
        };
        DepotBalance[] depots = [new(1, "Depot", null, 10000m, 500m)];

        var rows = DashboardToolTips.NetWorth(accounts, depots);

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Vermögen", null),
            (BreakdownRowKind.Item, "Girokonten (2)", M(1500m)),
            (BreakdownRowKind.Item, "Tagesgeld (1)", M(5000m)),
            (BreakdownRowKind.Item, "Depots (1)", M(10000m)),
            (BreakdownRowKind.Total, "= Vermögen", M(16500m)),
            (BreakdownRowKind.Item, "− Kredite & Darlehen (1)", M(8000m)),
            (BreakdownRowKind.Total, "= Nettovermögen", M(8500m)),
        ], Rows(rows));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NetWorth_ShowsPensionAsPartOrExcludesIt(bool includePension)
    {
        var accounts = new[] { Account(1, AccountType.Checking, 1200m), Account(2, AccountType.Riester, 9650m) };

        var rows = DashboardToolTips.NetWorth(accounts, [], includePension);

        Assert.Equal(includePension
            ?
            [
                (BreakdownRowKind.Header, "Vermögen", null),
                (BreakdownRowKind.Item, "Girokonten (1)", M(1200m)),
                (BreakdownRowKind.Item, "Riester-Verträge (1)", M(9650m)),
                (BreakdownRowKind.Total, "= Nettovermögen", M(10850m)),
                (BreakdownRowKind.Item, "davon Altersvorsorge", M(9650m)),
            ]
            :
            [
                (BreakdownRowKind.Header, "Vermögen", null),
                (BreakdownRowKind.Item, "Girokonten (1)", M(1200m)),
                (BreakdownRowKind.Total, "= Nettovermögen", M(1200m)),
                (BreakdownRowKind.Item, "Altersvorsorge, nicht enthalten", M(9650m)),
            ], Rows(rows));
    }

    [Fact]
    public void NetWorth_WithoutLoansAndDepots_GoesStraightToNetWorth()
    {
        var rows = DashboardToolTips.NetWorth([Account(1, AccountType.Checking, 1200m)], []);

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Vermögen", null),
            (BreakdownRowKind.Item, "Girokonten (1)", M(1200m)),
            (BreakdownRowKind.Total, "= Nettovermögen", M(1200m)),
        ], Rows(rows));
        Assert.Equal(BreakdownRowKind.Note, rows[^1].Kind);
    }

    [Fact]
    public void SavingsRate_ShowsBalanceAndRate_OfLastFullMonth()
    {
        var rows = DashboardToolTips.SavingsRate(new CashflowSummary(3000m, 2400m), "November 2026");

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Letzter vollständiger Monat (November 2026)", null),
            (BreakdownRowKind.Item, "Einnahmen", M(3000m)),
            (BreakdownRowKind.Item, "− Ausgaben", M(2400m)),
            (BreakdownRowKind.Total, "= Bilanz", M(600m, signed: true)),
            (BreakdownRowKind.Item, "Sparquote (Bilanz ÷ Einnahmen)", MoneyFormat.Percent(0.2m)),
        ], Rows(rows));
    }

    [Fact]
    public void SavingsRate_WithoutIncome_ShowsDashAndExplains()
    {
        var rows = DashboardToolTips.SavingsRate(new CashflowSummary(0m, 150m), "November 2026");

        Assert.Contains(rows, r => r.Label == "Sparquote (Bilanz ÷ Einnahmen)" && r.Amount == "–");
        Assert.StartsWith("Ohne Einnahmen", rows[^1].Label, StringComparison.Ordinal);
    }

    [Fact]
    public void MonthComparison_ComparesToDateWithSameDaysOfPreviousMonth()
    {
        var rows = DashboardToolTips.MonthComparison("Ausgaben", new(550m, 550m, 500m), PreviousMonth, Today, higherIsGood: false);

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Ausgaben", null),
            (BreakdownRowKind.Item, "1.–5. Dezember", M(550m)),
            (BreakdownRowKind.Item, "1.–5. November", M(500m)),
            (BreakdownRowKind.Total, $"Veränderung (+{0.1m.ToString("P0", MoneyFormat.Culture)})", M(50m, signed: true)),
        ], Rows(rows));
        Assert.Contains("weniger ist grün", rows[^1].Label, StringComparison.Ordinal);
    }

    [Fact]
    public void MonthComparison_WithPostdatedBookings_ShowsWholeMonthSeparately()
    {
        var rows = DashboardToolTips.MonthComparison("Ausgaben", new(1250m, 550m, 500m), PreviousMonth, Today, higherIsGood: false);

        Assert.Equal((BreakdownRowKind.Item, "Dezember gesamt (mit vorausdatierten)", M(1250m)), (rows[1].Kind, rows[1].Label, rows[1].Amount));
        Assert.Contains(rows, r => r.Kind == BreakdownRowKind.Total && r.Amount == M(50m, signed: true));
    }

    [Fact]
    public void MonthComparison_WithoutPreviousValue_OmitsPercent()
    {
        var rows = DashboardToolTips.MonthComparison("Einnahmen", new(100m, 100m, 0m), PreviousMonth, Today, higherIsGood: true);

        Assert.Contains(rows, r => r.Kind == BreakdownRowKind.Total && r.Label == "Veränderung" && r.Amount == M(100m, signed: true));
    }
}
