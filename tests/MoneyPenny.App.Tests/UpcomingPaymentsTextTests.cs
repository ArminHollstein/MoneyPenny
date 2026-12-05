using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

public class UpcomingPaymentsTextTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private static UpcomingPayment Payment(int day, string counterparty, decimal amount, bool overdue = false) =>
        new(new DateOnly(2026, 12, day), 1, counterparty, amount, overdue);

    [Fact]
    public void Summary_NamesTotalCountAndWhatIsLeft()
    {
        var upcoming = new UpcomingPaymentList([Payment(1, "Vermieter", 900m, overdue: true), Payment(15, "Streaming", 12.99m)]);

        Assert.Equal($"noch fällig bis 31.12.: {MoneyFormat.Format(912.99m)} (2 Zahlungen) · frei {MoneyFormat.Format(1359.06m)}",
            UpcomingPaymentsText.Summary(upcoming, 2272.05m, Today));
    }

    [Fact]
    public void Summary_SingularForOnePayment_AndNegativeWhenNotEnough()
    {
        var summary = UpcomingPaymentsText.Summary(new UpcomingPaymentList([Payment(15, "Miete", 900m)]), 100m, Today);

        Assert.Equal($"noch fällig bis 31.12.: {MoneyFormat.Format(900m)} (1 Zahlung) · frei {MoneyFormat.Format(-800m)}", summary);
    }

    [Fact]
    public void NothingDue_GivesNoSummaryAndNoToolTip()
    {
        Assert.Null(UpcomingPaymentsText.Summary(UpcomingPaymentList.Empty, 100m, Today));
        Assert.Equal("", UpcomingPaymentsText.ToolTip(UpcomingPaymentList.Empty, Today));
    }

    [Fact]
    public void ToolTip_ListsLargestFirst_AndMarksOverdue()
    {
        var text = UpcomingPaymentsText.ToolTip(
            new UpcomingPaymentList([Payment(1, "Vermieter", 900m, overdue: true), Payment(15, "Streaming", 12.99m)]), Today);

        var lines = text.Split(Environment.NewLine);
        Assert.Equal($"Ausgaben (Abos, Verträge, Lastschriften): {MoneyFormat.Format(912.99m)}", lines[1]);
        Assert.Equal($"   01.12. Vermieter: {MoneyFormat.Format(900m)} (überfällig, noch nicht gebucht)", lines[2]);
        Assert.Equal($"   15.12. Streaming: {MoneyFormat.Format(12.99m)}", lines[3]);
        Assert.DoesNotContain("Sparraten", text);
    }

    [Fact]
    public void ToolTip_ListsSavingsAsOwnGroup_AfterExpenses()
    {
        var text = UpcomingPaymentsText.ToolTip(new UpcomingPaymentList(
        [
            Payment(15, "→ Tagesgeld", 200m) with { Kind = UpcomingPaymentKind.Saving },
            Payment(20, "Streaming", 12.99m),
            Payment(2, "→ Wertpapierkauf", 100m) with { Kind = UpcomingPaymentKind.Saving },
        ]), Today);

        var lines = text.Split(Environment.NewLine);
        Assert.Equal($"Ausgaben (Abos, Verträge, Lastschriften): {MoneyFormat.Format(12.99m)}", lines[1]);
        Assert.Equal($"Sparraten (Daueraufträge auf eigene Konten, Wertpapier-Sparpläne): {MoneyFormat.Format(300m)}", lines[3]);
        Assert.Equal([$"   15.12. → Tagesgeld: {MoneyFormat.Format(200m)}", $"   02.12. → Wertpapierkauf: {MoneyFormat.Format(100m)}"],
            lines[4..6]);
    }

    [Fact]
    public void ToolTip_OnlySavings_HasNoExpenseGroup()
    {
        var text = UpcomingPaymentsText.ToolTip(
            new UpcomingPaymentList([Payment(15, "→ Tagesgeld", 200m) with { Kind = UpcomingPaymentKind.Saving }]), Today);

        Assert.DoesNotContain("Ausgaben (", text);
        Assert.Contains("Sparraten", text);
    }

    [Fact]
    public void ToolTip_ShowsAtMostTen_AndCountsTheRest()
    {
        var payments = Enumerable.Range(1, 13).Select(i => Payment(i, $"Zahlung {i}", i)).ToList();

        var text = UpcomingPaymentsText.ToolTip(new UpcomingPaymentList(payments), Today);

        Assert.Contains("Zahlung 13", text);
        Assert.DoesNotContain("Zahlung 3:", text);
        Assert.Contains("… und 3 weitere", text);
    }
}
