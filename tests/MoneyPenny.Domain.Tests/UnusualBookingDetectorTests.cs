using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Domain.Tests;

public class UnusualBookingDetectorTests
{
    private static int _id;

    private static BookingFact Booking(string date, decimal amount, string counterparty, bool directDebit = false, int account = 1) =>
        new(++_id, account, DateOnly.Parse(date), amount, counterparty, directDebit);

    private static readonly BookingFact[] History =
    [
        Booking("2026-07-03", -60m, "Stadtwerke", directDebit: true),
        Booking("2026-08-03", -60m, "Stadtwerke", directDebit: true),
        Booking("2026-09-03", -65m, "Stadtwerke", directDebit: true),
        Booking("2026-09-10", -40m, "REWE Markt"),
        Booking("2026-09-20", 3000m, "Arbeitgeber"),
    ];

    [Fact]
    public void FirstDirectDebitOfCounterparty_IsNew_FollowingOnesAreNot()
    {
        var first = Booking("2026-10-01", -12.99m, "Streamingdienst", directDebit: true);
        var second = Booking("2026-11-01", -12.99m, "streamingdienst ", directDebit: true);

        var unusual = UnusualBookingDetector.Detect([second, first], History);

        var hit = Assert.Single(unusual);
        Assert.Equal((first.TransactionId, UnusualReason.NewDirectDebit), (hit.Booking.TransactionId, hit.Reason));
    }

    [Fact]
    public void DirectDebitOfKnownCounterparty_IsNotNew()
    {
        Assert.Empty(UnusualBookingDetector.Detect([Booking("2026-10-03", -62m, "Stadtwerke", directDebit: true)], History));
    }

    [Fact]
    public void FirstTransferToCounterparty_IsNotReportedAsNewDirectDebit()
    {
        Assert.Empty(UnusualBookingDetector.Detect([Booking("2026-10-05", -80m, "Handwerker Meier")], History));
    }

    [Fact]
    public void AmountFarAboveMedianOfCounterparty_IsUnusuallyHigh()
    {
        var unusual = UnusualBookingDetector.Detect([Booking("2026-10-03", -480m, "Stadtwerke", directDebit: true)], History);

        var hit = Assert.Single(unusual);
        Assert.Equal((UnusualReason.UnusuallyHigh, 60m), (hit.Reason, hit.TypicalAmount));
    }

    [Fact]
    public void SmallAmounts_AreNeverUnusuallyHigh()
    {
        var history = new[] { Booking("2026-09-01", -1m, "Bäcker"), Booking("2026-09-02", -1.2m, "Bäcker"), Booking("2026-09-03", -1m, "Bäcker") };

        Assert.Empty(UnusualBookingDetector.Detect([Booking("2026-10-01", -9m, "Bäcker")], history));
    }

    [Fact]
    public void WithoutEnoughHistory_ThresholdApplies()
    {
        var below = Booking("2026-10-01", -450m, "REWE Markt");
        var above = Booking("2026-10-02", -800m, "Möbelhaus");

        var unusual = UnusualBookingDetector.Detect([below, above], History, threshold: 500m);

        var hit = Assert.Single(unusual);
        Assert.Equal((above.TransactionId, UnusualReason.UnusuallyHigh, (decimal?)null), (hit.Booking.TransactionId, hit.Reason, hit.TypicalAmount));
    }

    [Fact]
    public void NewAndHigh_ReportsBothReasons()
    {
        var hit = Assert.Single(UnusualBookingDetector.Detect([Booking("2026-10-01", -900m, "Versicherung AG", directDebit: true)], History));

        Assert.Equal(UnusualReason.NewDirectDebit | UnusualReason.UnusuallyHigh, hit.Reason);
    }

    [Fact]
    public void IncomeAndAccountsWithoutHistory_AreIgnored()
    {
        var income = Booking("2026-10-01", 5000m, "Erbschaft");
        var firstImport = Booking("2026-10-01", -900m, "Vermieter", directDebit: true, account: 2);

        Assert.Empty(UnusualBookingDetector.Detect([income, firstImport], History));
    }

    [Fact]
    public void HistoryFromOtherAccounts_Counts()
    {
        var history = History.Append(Booking("2026-09-01", -10m, "Bank", account: 2));

        Assert.Empty(UnusualBookingDetector.Detect([Booking("2026-10-03", -60m, "Stadtwerke", directDebit: true, account: 2)], history));
    }

    [Theory]
    [InlineData("Lastschrift", true)]
    [InlineData("FOLGELASTSCHRIFT", true)]
    [InlineData("SEPA-Lastschrift", true)]
    [InlineData("Überweisung", false)]
    [InlineData(null, false)]
    public void IsDirectDebit_RecognizesBookingTexts(string? bookingText, bool expected)
    {
        Assert.Equal(expected, UnusualBookingDetector.IsDirectDebit(bookingText));
    }
}
