using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class PendingMatcherTests
{
    private static readonly DateOnly Day = new(2026, 11, 20);
    private static readonly PendingMatcher Matcher = new();

    private static PendingCandidate Pending(int id, decimal amount, string counterparty = "Musterladen", int dayOffset = 0) =>
        new(id, Day.AddDays(dayOffset), amount, counterparty);

    private static PendingProbe Row(int key, decimal amount, string counterparty = "MUSTERLADEN SAGT DANKE 4711", int dayOffset = 2) =>
        new(key, Day.AddDays(dayOffset), amount, counterparty);

    private static PendingMatch? MatchSingle(PendingProbe row, params PendingCandidate[] pending) =>
        Matcher.Match([row], pending).GetValueOrDefault(row.Key);

    [Fact]
    public void ExactAmountAndSameCounterparty_Matches()
    {
        var match = MatchSingle(Row(0, -23.47m), Pending(1, -23.47m));

        Assert.NotNull(match);
        Assert.Equal(1, match.Pending.TransactionId);
        Assert.Equal(PendingMatchKind.ExactAmount, match.Kind);
        Assert.Equal(0m, match.Deviation);
        Assert.True(match.SameCounterparty);
    }

    [Fact]
    public void ExactAmount_MatchesEvenWithOtherOrMissingCounterparty()
    {
        var other = MatchSingle(Row(0, -50m, "PAYPAL EUROPE"), Pending(1, -50m, "Geschenk Oma"));
        var missing = MatchSingle(Row(0, -50m, ""), Pending(1, -50m));

        Assert.NotNull(other);
        Assert.False(other.SameCounterparty);
        Assert.NotNull(missing);
    }

    [Theory]
    [InlineData(-40, -44, true)]     // 10 % von 40 = 4,00
    [InlineData(-40, -44.01, false)]
    [InlineData(-80, -85, true)]     // 10 % wären 8,00, gedeckelt auf 5,00
    [InlineData(-80, -85.01, false)]
    [InlineData(-40, -36, true)]     // auch weniger als vorgemerkt
    public void Tolerance_IsRelativeAndCapped(decimal pending, decimal booked, bool matches)
    {
        var match = MatchSingle(Row(0, booked), Pending(1, pending));

        Assert.Equal(matches, match is not null);
        if (match is not null)
        {
            Assert.Equal(PendingMatchKind.WithinTolerance, match.Kind);
            Assert.Equal(booked - pending, match.Deviation);
        }
    }

    [Fact]
    public void Tolerance_RequiresSameCounterparty()
    {
        Assert.Null(MatchSingle(Row(0, -41m, "MUSTERMARKT"), Pending(1, -40m)));
        Assert.Null(MatchSingle(Row(0, -41m, ""), Pending(1, -40m)));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(-2, false)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void DateWindow_IsOneDayBeforeToTenDaysAfter(int bankDayOffset, bool matches) =>
        Assert.Equal(matches, MatchSingle(Row(0, -20m, dayOffset: bankDayOffset), Pending(1, -20m)) is { Kind: not PendingMatchKind.Late });

    [Theory]
    [InlineData(11, true)]
    [InlineData(45, true)]
    [InlineData(46, false)]
    public void AfterTheWindow_SameAmountAndCounterparty_IsLateMatch(int bankDayOffset, bool matches)
    {
        var match = MatchSingle(Row(0, -1200m, "MUSTERVERSICHERUNG AG", bankDayOffset), Pending(1, -1200m, "Musterversicherung"));

        Assert.Equal(matches, match is not null);
        if (match is not null)
        {
            Assert.Equal(PendingMatchKind.Late, match.Kind);
        }
    }

    [Fact]
    public void LateMatch_NeedsExactAmountAndSameCounterparty()
    {
        Assert.Null(MatchSingle(Row(0, -20m, "MUSTERMARKT", 20), Pending(1, -20m)));
        Assert.Null(MatchSingle(Row(0, -20.50m, dayOffset: 20), Pending(1, -20m)));
        Assert.Null(MatchSingle(Row(0, -20m, dayOffset: -5), Pending(1, -20m)));
    }

    [Fact]
    public void PunctualMatch_BeatsLateMatch()
    {
        var result = Matcher.Match([Row(0, -20m, dayOffset: 30), Row(1, -20m, dayOffset: 2)], [Pending(1, -20m)]);

        Assert.Equal([1], result.Keys);
        Assert.Equal(PendingMatchKind.ExactAmount, result[1].Kind);
    }

    [Fact]
    public void Options_ChangeWindowAndTolerance()
    {
        var strict = new PendingMatcher(new PendingMatcherOptions { DaysAfter = 3, LateDaysAfter = 3, MaxTolerance = 1m });

        Assert.Empty(strict.Match([Row(0, -20m, dayOffset: 4)], [Pending(1, -20m)]));
        Assert.Empty(strict.Match([Row(0, -42m)], [Pending(1, -40m)]));
        Assert.Single(strict.Match([Row(0, -41m)], [Pending(1, -40m)]));
    }

    [Fact]
    public void OppositeSignOrZero_NeverMatches()
    {
        Assert.Null(MatchSingle(Row(0, 20m), Pending(1, -20m)));
        Assert.Empty(Matcher.Match([Row(0, 0m)], [Pending(1, 0m)]));
    }

    [Fact]
    public void SameCounterpartyWithinTolerance_BeatsExactAmountOfOtherCounterparty()
    {
        var match = MatchSingle(Row(0, -20m, "MUSTERLADEN"), Pending(1, -20m, "Bäckerei Beispiel"), Pending(2, -19.50m));

        Assert.Equal(2, match!.Pending.TransactionId);
    }

    [Fact]
    public void ExactAmount_BeatsToleranceOfSameCounterparty()
    {
        var match = MatchSingle(Row(0, -20m), Pending(1, -19.50m), Pending(2, -20m, dayOffset: -5));

        Assert.Equal(2, match!.Pending.TransactionId);
    }

    [Fact]
    public void TwoEqualPurchases_EachPendingIsUsedOnce_NearestDateFirst()
    {
        var result = Matcher.Match(
            [Row(0, -3.20m, dayOffset: 1), Row(1, -3.20m, dayOffset: 5)],
            [Pending(1, -3.20m, dayOffset: 0), Pending(2, -3.20m, dayOffset: 4)]);

        Assert.Equal(1, result[0].Pending.TransactionId);
        Assert.Equal(2, result[1].Pending.TransactionId);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(11, true)]
    [InlineData(-3, false)]
    public void IsOverdue_WhenImportReachesBeyondTheDateWindow(int importedUntilOffset, bool overdue) =>
        Assert.Equal(overdue, Matcher.IsOverdue(Day, Day.AddDays(importedUntilOffset)));

    [Fact]
    public void MoreRowsThanPending_LeavesExtraRowsUnmatched()
    {
        var result = Matcher.Match([Row(0, -3.20m), Row(1, -3.20m)], [Pending(1, -3.20m)]);

        Assert.Single(result);
    }
}
