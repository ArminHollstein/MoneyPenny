using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Tests;

public class BalanceCalculatorTests
{
    private static readonly Account Giro = new() { Id = 1, OpeningBalance = 1000m, OpeningDate = new DateOnly(2026, 1, 1) };

    private static readonly BalanceEntry[] Entries =
    [
        new(3, new DateOnly(2026, 1, 15), -200m),
        new(1, new DateOnly(2026, 1, 1), 2500m),
        new(2, new DateOnly(2026, 1, 15), -300m),
        new(9, new DateOnly(2025, 12, 31), -999m), // vor dem Anfangsdatum: schon im Anfangssaldo enthalten
    ];

    [Fact]
    public void BalanceAt_IgnoresBookingsBeforeOpeningDate()
    {
        Assert.Equal(3000m, BalanceCalculator.BalanceAt(Giro, Entries));
    }

    [Fact]
    public void BalanceAt_RespectsCutoffDateInclusive()
    {
        Assert.Equal(3500m, BalanceCalculator.BalanceAt(Giro, Entries, new DateOnly(2026, 1, 14)));
        Assert.Equal(3000m, BalanceCalculator.BalanceAt(Giro, Entries, new DateOnly(2026, 1, 15)));
    }

    [Fact]
    public void RunningBalances_AreOrderedByDateThenId()
    {
        var running = BalanceCalculator.RunningBalances(Giro, Entries);

        Assert.Equal(
            [new RunningBalance(1, 3500m), new RunningBalance(2, 3200m), new RunningBalance(3, 3000m)],
            running);
    }

    [Fact]
    public void Reconcile_ReportsDifferenceToStatement()
    {
        var checkpoint = new BalanceCheckpoint { Date = new DateOnly(2026, 1, 15), StatementBalance = 3010m };

        var result = BalanceCalculator.Reconcile(Giro, Entries, checkpoint);

        Assert.Equal(3000m, result.CalculatedBalance);
        Assert.Equal(-10m, result.Difference);
        Assert.False(result.IsBalanced);
    }
}
