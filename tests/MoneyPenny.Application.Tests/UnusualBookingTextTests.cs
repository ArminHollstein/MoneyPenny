using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Tests;

public class UnusualBookingTextTests
{
    private static UnusualBooking Unusual(UnusualReason reason) =>
        new(new BookingFact(1, 1, new DateOnly(2026, 11, 1), -10m, "Händler", true), reason, null);

    [Fact]
    public void Describe_IsNull_WhenNothingIsUnusual()
    {
        Assert.Null(UnusualBookingText.Describe([]));
    }

    [Fact]
    public void Describe_UsesSingularForOne()
    {
        var text = UnusualBookingText.Describe([Unusual(UnusualReason.NewDirectDebit), Unusual(UnusualReason.UnusuallyHigh)]);

        Assert.Equal("1 neuer Lastschrift-Empfänger, 1 ungewöhnlich hohe Buchung", text);
    }

    [Fact]
    public void Describe_CountsBookingWithBothReasonsInBothParts()
    {
        var text = UnusualBookingText.Describe(
            [Unusual(UnusualReason.NewDirectDebit | UnusualReason.UnusuallyHigh), Unusual(UnusualReason.NewDirectDebit), Unusual(UnusualReason.UnusuallyHigh)]);

        Assert.Equal("2 neue Lastschrift-Empfänger, 2 ungewöhnlich hohe Buchungen", text);
    }
}
