using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class AvailableMoneyCalculatorTests
{
    private static readonly DateOnly Day = new(2026, 12, 2);

    private static readonly CategoryClassifier Classifier = new(new CategoryHierarchy(
    [
        new Category { Id = 1, Name = "Gehalt", Direction = CategoryDirection.Income },
        new Category { Id = 10, Name = "Lebensmittel", Direction = CategoryDirection.Expense },
    ]));

    private static ReportEntry Entry(int account, decimal amount, int? category) => new(0, account, Day, amount, category, "Gegenseite");

    private static ExcludedBooking Booking(int account, decimal amount, int? partner, TransactionKind kind = TransactionKind.Transfer,
        bool partnerIsArchived = false) => new(0, account, Day, amount, kind, partner, partnerIsArchived);

    [Fact]
    public void StartPlusIncomeMinusExpenses_EqualsCurrentBalance()
    {
        // 2.340 am Monatsende, 67,95 ausgegeben, 500 Gehalt-Nachzahlung → 2.772,05.
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 2340m, 2772.05m)],
            [Entry(1, -67.95m, 10), Entry(1, 500m, 1)], [], Classifier);

        Assert.Equal((2340m, 500m, 67.95m, 2772.05m), (money.Start, money.Income, money.Expenses, money.Current));
        Assert.Equal((0m, 0m, 0m), (money.SetAside, money.Securities, money.Difference));
    }

    [Fact]
    public void Refund_ReducesExpenses_InsteadOfCountingAsIncome()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 930m)],
            [Entry(1, -100m, 10), Entry(1, 30m, 10)], [], Classifier);

        Assert.Equal((0m, 70m, 0m), (money.Income, money.Expenses, money.Difference));
    }

    [Fact]
    public void TransferBetweenCheckingAccounts_CancelsOut()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 800m), new(2, "Gemeinschaftskonto", 100m, 300m)],
            [], [Booking(1, -200m, 2), Booking(2, 200m, 1)], Classifier);

        Assert.Equal((1100m, 1100m), (money.Start, money.Current));
        Assert.Equal((0m, 0m), (money.SetAside, money.Difference));
    }

    [Fact]
    public void TransferToSavingsAccount_CountsAsSetAside_MinusWhatCameBack()
    {
        // Tagesgeld (3) ist kein Girokonto: 500 hin, 100 zurück. Unverknüpfte Umbuchung (ohne Gegenkonto) zählt ebenso.
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 550m)],
            [], [Booking(1, -500m, 3), Booking(1, 100m, 3), Booking(1, -50m, null), Booking(3, 500m, 1)], Classifier);

        Assert.Equal((450m, 0m), (money.SetAside, money.Difference));
    }

    [Fact]
    public void TransferToArchivedCheckingAccount_CountsAsSetAside()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 800m)],
            [], [Booking(1, -200m, 2, partnerIsArchived: true)], Classifier);

        Assert.Equal(200m, money.SetAside);
    }

    [Fact]
    public void SecurityTrades_PurchasesMinusSales()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 750m)],
            [], [Booking(1, -300m, null, TransactionKind.SecurityTrade), Booking(1, 50m, null, TransactionKind.SecurityTrade)], Classifier);

        Assert.Equal((0m, 250m, 0m), (money.SetAside, money.Securities, money.Difference));
    }

    [Fact]
    public void BookingsOfOtherAccounts_AreIgnored()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 1000m)],
            [Entry(9, -80m, 10), Entry(9, 2000m, 1)], [Booking(9, -100m, 3)], Classifier);

        Assert.Equal((0m, 0m, 0m, 0m), (money.Income, money.Expenses, money.SetAside, money.Difference));
    }

    [Fact]
    public void MissingMovement_ShowsAsDifference()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1000m, 900m)], [], [], Classifier);

        Assert.Equal(100m, money.Difference);
    }

    [Fact]
    public void SpentShare_IsExpensesOfStartPlusIncome()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", 1500m, 1250m)],
            [Entry(1, 500m, 1), Entry(1, -750m, 10)], [], Classifier);

        Assert.Equal(0.375m, money.SpentShare);
    }

    [Fact]
    public void SpentShare_IsNull_WhenOverdrawn()
    {
        var money = AvailableMoneyCalculator.Calculate([new(1, "Giro", -200m, -250m)], [Entry(1, -50m, 10)], [], Classifier);

        Assert.Null(money.SpentShare);
    }

    [Fact]
    public void NoAccounts_GiveZeroEverywhere()
    {
        var money = AvailableMoneyCalculator.Calculate([], [Entry(1, -50m, 10)], [], Classifier);

        Assert.Equal((0m, 0m, 0m), (money.Start, money.Expenses, money.Current));
        Assert.Null(money.SpentShare);
    }
}
