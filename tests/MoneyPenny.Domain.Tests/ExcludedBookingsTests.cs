using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class ExcludedBookingsTests
{
    private static readonly DateOnly Day = new(2026, 6, 1);

    private static ExcludedBooking Transfer(int id, int accountId, decimal amount, int? partner = null, bool partnerArchived = false) =>
        new(id, accountId, Day, amount, TransactionKind.Transfer, partner, partnerArchived);

    private static ExcludedBooking Trade(int id, int accountId, decimal amount) =>
        new(id, accountId, Day, amount, TransactionKind.SecurityTrade, null, false);

    [Fact]
    public void Summarize_SingleAccount_CountsTransfersToOtherAccounts()
    {
        var summary = ExcludedBookings.Summarize(
        [
            Transfer(1, accountId: 1, 1000m, partner: 2),
            Transfer(2, accountId: 1, 4000m),
            Transfer(3, accountId: 1, -2000m, partner: 2),
        ], new HashSet<int> { 1 });

        Assert.Equal(new BookingTotal(2, 5000m), summary.TransfersIn);
        Assert.Equal(new BookingTotal(1, 2000m), summary.TransfersOut);
        Assert.Equal([1, 2, 3], summary.TransactionIds);
    }

    [Fact]
    public void Summarize_TransferBetweenSelectedAccounts_IsLeftOut()
    {
        var summary = ExcludedBookings.Summarize(
        [
            Transfer(1, accountId: 1, -500m, partner: 2),
            Transfer(2, accountId: 2, 500m, partner: 1),
        ], new HashSet<int> { 1, 2 });

        Assert.True(summary.IsEmpty);
    }

    [Fact]
    public void Summarize_AllAccounts_KeepsTransfersToArchivedAccountsAndUnlinkedOnes()
    {
        var summary = ExcludedBookings.Summarize(
        [
            Transfer(1, accountId: 1, -500m, partner: 2),
            Transfer(2, accountId: 1, -300m, partner: 9, partnerArchived: true),
            Transfer(3, accountId: 1, 200m),
        ], accountIds: null);

        Assert.Equal(new BookingTotal(1, 300m), summary.TransfersOut);
        Assert.Equal(new BookingTotal(1, 200m), summary.TransfersIn);
        Assert.Equal([2, 3], summary.TransactionIds);
    }

    [Fact]
    public void Summarize_SeparatesPurchasesFromSales()
    {
        var summary = ExcludedBookings.Summarize(
        [
            Trade(1, accountId: 1, -1000m),
            Trade(2, accountId: 1, -1402.18m),
            Trade(3, accountId: 1, 250m),
        ], accountIds: null);

        Assert.Equal(new BookingTotal(2, 2402.18m), summary.Purchases);
        Assert.Equal(new BookingTotal(1, 250m), summary.Sales);
    }

    [Fact]
    public void Summarize_IgnoresOtherAccounts()
    {
        var summary = ExcludedBookings.Summarize([Trade(1, accountId: 5, -100m)], new HashSet<int> { 1 });

        Assert.True(summary.IsEmpty);
    }
}
