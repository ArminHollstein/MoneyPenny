using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Tests;

public class CashBookingMatcherTests
{
    private static DateOnly D(string date) => DateOnly.Parse(date);

    [Fact]
    public void MatchesSameAmountWithinFewDays_PreferringClosestDate()
    {
        // Gleich hohe Sparplanraten zweier Monate: jede Abrechnung bekommt "ihre" Buchung.
        var matches = CashBookingMatcher.Match(
            [new CashBookingProbe(1, D("2026-10-16"), -100m), new CashBookingProbe(2, D("2026-11-16"), -100m)],
            [new CashBookingCandidate(10, D("2026-11-18"), -100m, true), new CashBookingCandidate(11, D("2026-10-20"), -100m, true)]);

        Assert.Equal((11, 10), (matches[1].TransactionId, matches[2].TransactionId));
    }

    [Fact]
    public void IgnoresOtherAmountsAndDistantDates()
    {
        var matches = CashBookingMatcher.Match(
            [new CashBookingProbe(1, D("2026-11-16"), -100m)],
            [new CashBookingCandidate(10, D("2026-11-17"), -100.01m, true), new CashBookingCandidate(11, D("2026-11-25"), -100m, true)]);

        Assert.Empty(matches);
    }

    [Fact]
    public void PrefersImportedBookingOnEqualDistance()
    {
        var matches = CashBookingMatcher.Match(
            [new CashBookingProbe(1, D("2026-11-16"), -100m)],
            [new CashBookingCandidate(10, D("2026-11-18"), -100m, false), new CashBookingCandidate(11, D("2026-11-14"), -100m, true)]);

        Assert.Equal(11, matches[1].TransactionId);
    }

    [Theory]
    [InlineData(2.36975, 42.2199, -100.05)]   // 100,0496… → 100,05
    [InlineData(12.5, 42.2199, -527.75)]      // 527,74875 → 527,75
    [InlineData(3, 10.125, -30.38)]           // 30,375 → kaufmännisch 30,38
    public void CashAmount_RoundsVolumeLikeTheBank(double quantity, double price, double expected)
    {
        var buy = new SecurityTransaction { Type = SecurityTransactionType.Buy, Quantity = (decimal)quantity, Price = (decimal)price };
        Assert.Equal((decimal)expected, buy.CashAmount);
    }
}
