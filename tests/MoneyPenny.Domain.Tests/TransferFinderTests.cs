using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class TransferFinderTests
{
    private static readonly DateOnly Day = new(2020, 5, 4);

    private static TransferCandidate C(int id, int account, int dayOffset, decimal amount) => new(id, account, Day.AddDays(dayOffset), amount);

    [Fact]
    public void PairsOppositeAmountsOnDifferentAccounts_WithinThreeDays()
    {
        var pairs = TransferFinder.FindPairs(
        [
            C(1, account: 1, 0, -500m),
            C(2, account: 2, 1, 500m),   // Gegenbuchung
            C(3, account: 1, 0, -20m),
            C(4, account: 1, 0, 20m),    // gleiches Konto – keine Umbuchung
            C(5, account: 1, 0, -70m),
            C(6, account: 2, 10, 70m),   // zu weit auseinander
        ]);

        var pair = Assert.Single(pairs);
        Assert.Equal((1, 2), (pair.Outgoing.TransactionId, pair.Incoming.TransactionId));
    }

    [Fact]
    public void EachBookingIsUsedOnce_ClosestDatesFirst()
    {
        var pairs = TransferFinder.FindPairs(
        [
            C(1, account: 1, 0, -100m),
            C(2, account: 1, 2, -100m),
            C(3, account: 2, 2, 100m),
        ]);

        var pair = Assert.Single(pairs);
        Assert.Equal((2, 3), (pair.Outgoing.TransactionId, pair.Incoming.TransactionId));
    }
}
