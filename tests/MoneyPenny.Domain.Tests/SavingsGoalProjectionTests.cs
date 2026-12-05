using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class SavingsGoalProjectionTests
{
    [Fact]
    public void MonthsToReach_WithoutReturn_IsSimpleDivision()
    {
        Assert.Equal(10, SavingsGoalProjection.MonthsToReach(start: 5000m, target: 10_000m, monthlySavings: 500m, annualReturn: 0m));
        Assert.Equal(12, SavingsGoalProjection.MonthsToReach(5000m, 10_000m, 450m, 0m)); // 11,1 Monate → aufgerundet
    }

    [Fact]
    public void MonthsToReach_AlreadyReached_IsZero()
    {
        Assert.Equal(0, SavingsGoalProjection.MonthsToReach(12_000m, 10_000m, 0m, 0m));
    }

    [Fact]
    public void MonthsToReach_NoSavingsAndNoReturn_IsNever()
    {
        Assert.Null(SavingsGoalProjection.MonthsToReach(5000m, 10_000m, 0m, 0m));
        Assert.Null(SavingsGoalProjection.MonthsToReach(5000m, 10_000m, -100m, 0m));
    }

    [Fact]
    public void MonthsToReach_ReturnShortensTheTime()
    {
        var without = SavingsGoalProjection.MonthsToReach(10_000m, 50_000m, 300m, 0m);
        var with = SavingsGoalProjection.MonthsToReach(10_000m, 50_000m, 300m, 0.05m);

        Assert.True(with < without);
    }

    [Fact]
    public void MonthsToReach_ReturnAloneCanReachTheGoal()
    {
        // 10.000 € bei 12 % p. a. ohne Sparrate: nach etwa 73 Monaten das Doppelte.
        var months = SavingsGoalProjection.MonthsToReach(10_000m, 20_000m, 0m, 0.12m);

        Assert.InRange(months!.Value, 72, 74);
    }

    [Fact]
    public void ValueAfter_WithoutReturn_AddsSavings()
    {
        Assert.Equal(8000m, SavingsGoalProjection.ValueAfter(5000m, 250m, 0m, 12));
    }

    [Fact]
    public void ValueAfter_CompoundsToTheAnnualReturn()
    {
        // Ohne Sparrate wächst der Stand nach einem Jahr genau um die Jahresrendite.
        Assert.Equal(10_500m, SavingsGoalProjection.ValueAfter(10_000m, 0m, 0.05m, 12));
    }

    [Fact]
    public void AverageMonthlySavings_IsMeanOfMonthlyBalances_AndZeroWithoutMonths()
    {
        var months = new[]
        {
            new MonthlyCashflow(new DateOnly(2026, 1, 1), new CashflowSummary(3000m, 2500m), 0m),
            new MonthlyCashflow(new DateOnly(2026, 2, 1), new CashflowSummary(3000m, 3100m), 0m),
            new MonthlyCashflow(new DateOnly(2026, 3, 1), new CashflowSummary(3200m, 2600m), 0m),
        };

        Assert.Equal(333.33m, SavingsGoalProjection.AverageMonthlySavings(months));
        Assert.Equal(0m, SavingsGoalProjection.AverageMonthlySavings([]));
    }
}
