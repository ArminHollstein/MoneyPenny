using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class RecurringTransferEntriesTests
{
    private const int Giro = 1;
    private const int Gemeinschaft = 2;
    private const int Tagesgeld = 3;

    private static readonly HashSet<int> CheckingAccounts = [Giro, Gemeinschaft];
    private static readonly Dictionary<int, string> Names = new() { [Giro] = "Giro", [Gemeinschaft] = "Gemeinschaft", [Tagesgeld] = "Tagesgeld" };

    private static ExcludedBooking Booking(int id, int account, decimal amount, int? partner, TransactionKind kind = TransactionKind.Transfer,
        string counterparty = "", DateOnly? date = null) =>
        new(id, account, date ?? new DateOnly(2026, 11, 1), amount, kind, partner, false, counterparty);

    private static List<ReportEntry> Entries(params ExcludedBooking[] bookings) =>
        RecurringTransferEntries.From(bookings, CheckingAccounts, Names).ToList();

    [Fact]
    public void TransferToSavingsAccount_GetsTargetAsCounterparty()
    {
        var entry = Assert.Single(Entries(Booking(7, Giro, -200m, Tagesgeld)));

        Assert.Equal((7, Giro, -200m, (int?)null, "→ Tagesgeld"), (entry.TransactionId, entry.AccountId, entry.Amount, entry.CategoryId, entry.Counterparty));
    }

    [Fact]
    public void SecurityPurchase_IsWertpapierkauf()
    {
        Assert.Equal(RecurringTransferEntries.SecurityPurchase,
            Assert.Single(Entries(Booking(1, Giro, -100m, null, TransactionKind.SecurityTrade, "Depotbank"))).Counterparty);
    }

    [Fact]
    public void UnlinkedTransfer_UsesBookingCounterparty_OrFallback()
    {
        var entries = Entries(Booking(1, Giro, -50m, null, counterparty: "Max Mustermann Sparkonto"), Booking(2, Giro, -60m, null));

        Assert.Equal(["Max Mustermann Sparkonto", RecurringTransferEntries.UnknownTransfer], entries.Select(e => e.Counterparty));
    }

    [Fact]
    public void LeavesOut_TransfersBetweenGroupAccounts_IncomingAndSales_AndOtherAccounts()
    {
        Assert.Empty(Entries(
            Booking(1, Giro, -200m, Gemeinschaft),
            Booking(2, Giro, 100m, Tagesgeld),
            Booking(3, Giro, 80m, null, TransactionKind.SecurityTrade),
            Booking(4, Tagesgeld, -500m, Giro)));
    }

    [Fact]
    public void MonthlySavingsRate_IsDetected_AndCountsAsSavingUntilMonthEnd()
    {
        var bookings = new[] { 9, 10, 11 }.Select(m => Booking(m, Giro, -200m, Tagesgeld, date: new DateOnly(2026, m, 15))).ToArray();
        var today = new DateOnly(2026, 12, 4);

        var recurring = RecurringDetector.Detect(Entries(bookings), today);
        var upcoming = UpcomingPayments.UntilMonthEnd(recurring, today, bookings.Select(b => b.TransactionId).ToHashSet());

        var payment = Assert.Single(upcoming.Payments);
        Assert.Equal((new DateOnly(2026, 12, 15), "→ Tagesgeld", 200m, UpcomingPaymentKind.Saving),
            (payment.Date, payment.Counterparty, payment.Amount, payment.Kind));
    }
}
