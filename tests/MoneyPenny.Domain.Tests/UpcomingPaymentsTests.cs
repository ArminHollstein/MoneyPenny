using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class UpcomingPaymentsTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private static RecurringPayment Recurring(string counterparty, decimal amount, DateOnly next,
        RecurrenceInterval interval = RecurrenceInterval.Monthly, int account = 1) =>
        new(account, counterparty, interval, amount, next.AddMonths(-1), next, 5, null, []);

    private static DateOnly Dec(int day) => new(2026, 12, day);

    [Fact]
    public void PaymentsDueUntilMonthEnd_AreListedByDate_WithTotal()
    {
        var list = UpcomingPayments.UntilMonthEnd(
            [Recurring("Versicherung", -120m, Dec(31)), Recurring("Streaming", -12.99m, Dec(15)), Recurring("Miete", -900m, Dec(10))],
            Today);

        Assert.Equal(["Miete", "Streaming", "Versicherung"], list.Payments.Select(p => p.Counterparty));
        Assert.Equal(1032.99m, list.Total);
        Assert.All(list.Payments, p => Assert.False(p.IsOverdue));
    }

    [Fact]
    public void PaymentDueEarlierThisMonth_ButNotBooked_CountsAsOverdue()
    {
        var payment = Assert.Single(UpcomingPayments.UntilMonthEnd([Recurring("Miete", -900m, Dec(1))], Today).Payments);

        Assert.Equal((Dec(1), 900m, true), (payment.Date, payment.Amount, payment.IsOverdue));
    }

    [Fact]
    public void AlreadyBookedThisMonth_NextDateInJanuary_IsNotCounted()
    {
        Assert.Empty(UpcomingPayments.UntilMonthEnd([Recurring("Miete", -900m, new DateOnly(2027, 1, 1))], Today).Payments);
    }

    [Fact]
    public void DueBeforeMonthStart_IsNotCounted()
    {
        Assert.Empty(UpcomingPayments.UntilMonthEnd([Recurring("Alt", -50m, new DateOnly(2026, 11, 28))], Today).Payments);
    }

    [Fact]
    public void Weekly_CountsEveryDateUntilMonthEnd_FromMonthStart()
    {
        // Termin 28.11. → im Dezember 5., 12., 19., 26.; der 5. ist überfällig.
        var list = UpcomingPayments.UntilMonthEnd(
            [Recurring("Wochenmarkt", -20m, new DateOnly(2026, 11, 28), RecurrenceInterval.Weekly)], Today);

        Assert.Equal([Dec(5), Dec(12), Dec(19), Dec(26)], list.Payments.Select(p => p.Date));
        Assert.Equal([true, false, false, false], list.Payments.Select(p => p.IsOverdue));
        Assert.Equal(80m, list.Total);
    }

    [Fact]
    public void Quarterly_CountsFullAmount_OnlyWhenDueThisMonth()
    {
        var list = UpcomingPayments.UntilMonthEnd(
        [
            Recurring("Kfz-Steuer", -60m, Dec(20), RecurrenceInterval.Quarterly),
            Recurring("Haftpflicht", -80m, new DateOnly(2027, 2, 1), RecurrenceInterval.Yearly),
        ], Today);

        var payment = Assert.Single(list.Payments);
        Assert.Equal(("Kfz-Steuer", 60m), (payment.Counterparty, payment.Amount));
    }

    [Fact]
    public void Income_IsLeftOut()
    {
        Assert.Empty(UpcomingPayments.UntilMonthEnd([Recurring("Arbeitgeber", 3000m, Dec(28))], Today).Payments);
    }

    [Fact]
    public void DueToday_IsNotOverdue()
    {
        Assert.False(Assert.Single(UpcomingPayments.UntilMonthEnd([Recurring("Miete", -900m, Today)], Today).Payments).IsOverdue);
    }

    [Fact]
    public void Kind_IsSaving_WhenDetectedFromTransferBookings()
    {
        var rate = Recurring("→ Tagesgeld", -200m, Dec(15)) with { TransactionIds = [41, 42, 43] };
        var rent = Recurring("Vermieter", -900m, Dec(20)) with { TransactionIds = [1, 2, 3] };

        var list = UpcomingPayments.UntilMonthEnd([rate, rent], Today, new HashSet<int> { 41, 42, 43 });

        Assert.Equal([UpcomingPaymentKind.Saving, UpcomingPaymentKind.Expense], list.Payments.Select(p => p.Kind));
    }

    [Fact]
    public void SameDate_LargerAmountFirst()
    {
        var list = UpcomingPayments.UntilMonthEnd([Recurring("Klein", -5m, Dec(15)), Recurring("Groß", -500m, Dec(15), account: 2)], Today);

        Assert.Equal(["Groß", "Klein"], list.Payments.Select(p => p.Counterparty));
        Assert.Equal([2, 1], list.Payments.Select(p => p.AccountId));
    }
}
