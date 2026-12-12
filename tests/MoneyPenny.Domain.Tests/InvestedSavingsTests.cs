using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class InvestedSavingsTests
{
    private const int Giro = 1, Verrechnung = 2, Tagesgeld = 3, Bauspar = 4, Gemeinschaft = 5;
    private static readonly DateOnly Day = new(2026, 11, 5);

    private static readonly Dictionary<int, string> SavingsAccounts = new() { [Tagesgeld] = "Tagesgeld", [Bauspar] = "Bausparvertrag" };

    private int _id;

    private ExcludedBooking Transfer(int account, decimal amount, int? partner) =>
        new(++_id, account, Day, amount, TransactionKind.Transfer, partner, false);

    private ExcludedBooking Trade(int account, decimal amount) => new(++_id, account, Day, amount, TransactionKind.SecurityTrade, null, false);

    [Fact]
    public void Example_FromThePlan()
    {
        var sparplan = Trade(Verrechnung, -250m);
        var bookings = new[]
        {
            Transfer(Giro, -300m, Tagesgeld), Transfer(Tagesgeld, 300m, Giro),
            Transfer(Tagesgeld, -50m, Giro), Transfer(Giro, 50m, Tagesgeld),
            sparplan,
        };

        var result = InvestedSavings.Calculate(bookings, null, SavingsAccounts, new Dictionary<int, string> { [sparplan.TransactionId] = "ETF-Depot" });

        Assert.Equal(500m, result.Total);
        Assert.Equal([new SavingsTarget("Tagesgeld", 250m), new SavingsTarget("ETF-Depot", 250m)], result.Targets);
        Assert.Equal(0.1667m, result.RateOf(3000m));
        Assert.Null(result.RateOf(0m));
    }

    [Fact]
    public void ShiftsBetweenSavingsAccounts_AndBetweenCheckingAccounts_DoNotCount_TradesFromSavingsAccountsNeither()
    {
        var bookings = new[]
        {
            Transfer(Tagesgeld, -1000m, Bauspar), Transfer(Bauspar, 1000m, Tagesgeld),
            Transfer(Giro, -200m, Verrechnung), Transfer(Verrechnung, 200m, Giro),
            Trade(Tagesgeld, -500m),
        };

        var result = InvestedSavings.Calculate(bookings, null, SavingsAccounts, new Dictionary<int, string>());

        Assert.Equal(0m, result.Total);
        Assert.Empty(result.Targets);
    }

    [Fact]
    public void OnlySelectedAccountsCount_SalesReduce_AndUnlinkedTransfersAreReported()
    {
        var bookings = new[]
        {
            Transfer(Giro, -300m, Tagesgeld), Transfer(Tagesgeld, 300m, Giro),
            Transfer(Gemeinschaft, -400m, Tagesgeld), Transfer(Tagesgeld, 400m, Gemeinschaft),
            Trade(Giro, -100m), Trade(Giro, 160m),
            Transfer(Giro, -70m, null), Transfer(Giro, 20m, null),
        };

        var result = InvestedSavings.Calculate(bookings, new HashSet<int> { Giro, Tagesgeld }, SavingsAccounts, new Dictionary<int, string>());

        Assert.Equal([new SavingsTarget("Tagesgeld", 300m), new SavingsTarget(InvestedSavings.SecuritiesName, -60m)], result.Targets);
        Assert.Equal(240m, result.Total);
        Assert.Equal(new BookingTotal(1, 70m), result.UnlinkedTransfersOut);
    }

    [Fact]
    public void SavingsAccountTypes()
    {
        Assert.Equal([AccountType.Savings, AccountType.FixedDeposit, AccountType.SavingsBook, AccountType.BuildingSavings,
            AccountType.CapitalFormingSavings, AccountType.DirectInsurance, AccountType.Riester, AccountType.EndowmentInsurance], Enum.GetValues<AccountType>().Where(t => t.IsSavings()));
    }
}
