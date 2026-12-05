using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen, Nummern und Adressen sind erfunden.</summary>
public sealed class PurposeMaskerTests
{
    private const string Pseudonym = "Gegenseite #7";

    [Fact]
    public void LongDigitRuns_AreMasked_OneStarPerDigit() =>
        Assert.Equal("Kd-Nr. ****** vom Vertrag", PurposeMasker.Mask("Kd-Nr. 123456 vom Vertrag"));

    [Theory]
    [InlineData("Rechnung 2026")]
    [InlineData("Rechnung 4711 vom 23.11.2026")]
    [InlineData("Betrag 1.234,56 EUR")]
    [InlineData("Datum 2026-11-23")]
    [InlineData("Miete November 2026")]
    public void ShortNumbersDatesAndAmounts_StayReadable(string text) => Assert.Equal(text, PurposeMasker.Mask(text));

    [Fact]
    public void IbanInText_IsShortened_BeforeTheDigitRule()
    {
        var masked = PurposeMasker.Mask("Rueckzahlung auf DE89 3704 0044 0532 0130 00 erledigt");

        Assert.Equal("Rueckzahlung auf DE89 **** **** **** **30 00 erledigt", masked);
    }

    [Fact]
    public void EmailAddress_IsReplaced() =>
        Assert.Equal("Rechnung an [E-Mail] gesendet", PurposeMasker.Mask("Rechnung an max.mustermann+shop@example.org gesendet"));

    [Theory]
    [InlineData("Rueckruf +49 173 1234567 bitte", "Rueckruf [Telefon] bitte")]
    [InlineData("Tel 0173 1234567", "Tel [Telefon]")]
    [InlineData("Tel 040/12 34 56 78", "Tel [Telefon]")]
    [InlineData("Tel. (040) 123 456 78", "Tel. [Telefon]")]
    public void PhoneNumbers_AreReplaced(string text, string expected) => Assert.Equal(expected, PurposeMasker.Mask(text));

    [Fact]
    public void FullName_IsReplacedByPseudonym() =>
        Assert.Equal("Miete Gegenseite #7 November", PurposeMasker.Mask("Miete Max Mustermann November", "Max Mustermann", Pseudonym));

    [Theory]
    [InlineData("Miete MAX MUSTERMANN November")]
    [InlineData("Miete max  mustermann November")]
    [InlineData("Miete Mustermann, Max November")]
    [InlineData("Miete Mustermann Max November")]
    public void NameInOtherSpellingAndOrder_IsReplaced(string text)
    {
        var masked = PurposeMasker.Mask(text, "Max Mustermann", Pseudonym);

        Assert.DoesNotContain("ustermann", masked);
        Assert.DoesNotContain("max", masked, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Pseudonym, masked);
    }

    [Fact]
    public void SingleNamePart_IsReplaced_SoSurnameAloneDoesNotGiveItAway() =>
        Assert.Equal("Grüße von Gegenseite #7", PurposeMasker.Mask("Grüße von Mustermann", "Max Mustermann", Pseudonym));

    [Fact]
    public void NameBelongingToTheCounterpartyOnly_DoesNotTouchOtherWords() =>
        Assert.Equal("Maximum und Mustermannstraße", PurposeMasker.Mask("Maximum und Mustermannstraße", "Max Mustermann", Pseudonym));

    [Fact]
    public void NameParticles_AreNotReplaced() =>
        Assert.Equal("Zahlung von Gegenseite #7 und zur Miete", PurposeMasker.Mask("Zahlung von Anna und zur Miete", "Anna von der Beispiel", Pseudonym));

    [Fact]
    public void HyphenatedName_ReplacesBothParts()
    {
        var masked = PurposeMasker.Mask("Von Anna Müller-Beispiel", "Anna Müller-Beispiel", Pseudonym);

        Assert.DoesNotContain("Müller", masked);
        Assert.DoesNotContain("Beispiel", masked);
        Assert.DoesNotContain("Anna", masked);
    }

    [Fact]
    public void WithoutPersonName_TheTextKeepsItsWords() =>
        Assert.Equal("Stadtwerke Strom Abschlag Kd ******", PurposeMasker.Mask("Stadtwerke Strom Abschlag Kd 123456"));

    [Fact]
    public void BlankPersonName_IsIgnored() =>
        Assert.Equal("Miete November", PurposeMasker.Mask("Miete November", "  ", Pseudonym));

    [Fact]
    public void EmptyText_StaysEmpty() => Assert.Equal("", PurposeMasker.Mask("", "Max Mustermann", Pseudonym));

    /// <summary>Alles zusammen, wie es in einem echten Verwendungszweck stehen könnte.</summary>
    [Fact]
    public void RealisticPurpose_ContainsNoPersonalDataAfterwards()
    {
        var masked = PurposeMasker.Mask(
            "Max Mustermann Miete 11/2026 Kd-Nr 4711 Mandat 9876543210 IBAN DE89370400440532013000 max@example.org Tel 0173 1234567",
            "Max Mustermann", Pseudonym);

        Assert.Equal(
            "Gegenseite #7 Miete 11/2026 Kd-Nr 4711 Mandat ********** IBAN DE89 **** **** **** **30 00 [E-Mail] Tel [Telefon]",
            masked);
    }
}
