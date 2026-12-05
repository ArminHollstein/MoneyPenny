using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

public class VariableSpendingTextTests
{
    private static readonly VariableSpendingEstimate Estimate = new(
        [new(new DateOnly(2026, 9, 1), 600m), new(new DateOnly(2026, 10, 1), 1500m), new(new DateOnly(2026, 11, 1), 620m)],
        TypicalMonth: 620m, RemainingDays: 27, ExpectedRest: 540m);

    private static readonly UpcomingPaymentList Upcoming = new([new(new DateOnly(2026, 12, 15), 1, "Miete", 900m, false)]);

    [Fact]
    public void Summary_IsBalanceMinusUpcomingMinusExpectedRest()
    {
        Assert.Equal($"nach üblichen Ausgaben voraussichtlich ~ {MoneyFormat.Format(760m)}", VariableSpendingText.Summary(2200m, Upcoming, Estimate));
    }

    [Fact]
    public void ToolTip_NamesBasisMonths_TypicalMonth_AndRemainingDays()
    {
        var text = VariableSpendingText.ToolTip(2200m, Upcoming, Estimate);

        Assert.Contains($"(Sep–Nov: {MoneyFormat.Format(600m)} / {MoneyFormat.Format(1500m)} / {MoneyFormat.Format(620m)})", text);
        Assert.Contains($"typisch {MoneyFormat.Format(620m)} im Monat (Median)", text);
        Assert.Contains($"für die restlichen 27 Tage ≈ {MoneyFormat.Format(540m)}", text);
        Assert.Contains($"Voraussichtlich übrig: {MoneyFormat.Format(760m)}", text);
    }

    [Fact]
    public void ToolTip_LastDay_IsSingular()
    {
        Assert.Contains("für den letzten Tag", VariableSpendingText.ToolTip(100m, UpcomingPaymentList.Empty, Estimate with { RemainingDays = 1 }));
    }
}
