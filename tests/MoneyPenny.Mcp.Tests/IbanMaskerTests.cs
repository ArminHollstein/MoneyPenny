using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle IBANs sind Beispiel-IBANs aus Dokumentationen.</summary>
public sealed class IbanMaskerTests
{
    [Theory]
    [InlineData("DE89370400440532013000", "DE89 **** **** **** **30 00")]
    [InlineData("DE89 3704 0044 0532 0130 00", "DE89 **** **** **** **30 00")]
    [InlineData("de89 3704 0044 0532 0130 00", "DE89 **** **** **** **30 00")]
    [InlineData("GB29NWBK60161331926819", "GB29 **** **** **** **68 19")]
    [InlineData("AT611904300234573201", "AT61 **** **** **** 3201")]
    public void KeepsCountryCheckDigitsAndLastFour(string iban, string expected) =>
        Assert.Equal(expected, IbanMasker.Mask(iban));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyInput_GivesNull(string? iban) => Assert.Null(IbanMasker.Mask(iban));

    [Fact]
    public void TooShortToKeepAnything_IsMaskedCompletely() => Assert.Equal("********", IbanMasker.Mask("DE893704"));

    [Fact]
    public void MaskedResult_NeverContainsTheMiddleOfTheOriginal()
    {
        var masked = IbanMasker.Mask("DE89370400440532013000")!;

        Assert.DoesNotContain("3704", masked);
        Assert.DoesNotContain("0532", masked);
    }

    [Fact]
    public void MaskAllIn_ReplacesEveryIbanInAText()
    {
        var text = "Von DE89370400440532013000 an GB29 NWBK 6016 1331 9268 19 bitte";

        Assert.Equal("Von DE89 **** **** **** **30 00 an GB29 **** **** **** **68 19 bitte", IbanMasker.MaskAllIn(text));
    }

    [Fact]
    public void MaskAllIn_LeavesTextWithoutIbanUntouched() =>
        Assert.Equal("Miete November 2026, Rechnung RE-2026-11", IbanMasker.MaskAllIn("Miete November 2026, Rechnung RE-2026-11"));
}
