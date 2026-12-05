using MoneyPenny.Domain.Categorization;

namespace MoneyPenny.Domain.Tests;

public class CounterpartyKeyTests
{
    [Theory]
    [InlineData("Musterladen GmbH", "MUSTERLADEN")]
    [InlineData("  musterladen   gmbh ", "MUSTERLADEN")]
    [InlineData("Stadtwerke Beispielstadt GmbH & Co. KG", "STADTWERKE BEISPIELSTADT")]
    [InlineData("Beispiel Handels AG", "BEISPIEL HANDELS")]
    [InlineData("Muster Energie SE", "MUSTER ENERGIE")]
    [InlineData("Probe UG (haftungsbeschränkt)", "PROBE")]
    [InlineData("Bäckerei Müßig e.K.", "BAECKEREI MUESSIG")]
    [InlineData("Turnverein Musterdorf e. V.", "TURNVEREIN MUSTERDORF")]
    [InlineData("Testpay Europe S.à r.l. et Cie S.C.A.", "TESTPAY EUROPE ET CIE")]
    [InlineData("Café Élan", "CAFE ELAN")]
    public void RemovesLegalFormsAndFoldsSpelling(string counterparty, string expected) =>
        Assert.Equal(expected, CounterpartyKey.Normalize(counterparty));

    [Theory]
    [InlineData("TANKSTELLE BEISPIEL 12345678", "TANKSTELLE BEISPIEL")]
    [InlineData("Musterladen Fil. 0815", "MUSTERLADEN")]
    [InlineData("Musterladen Filiale Nr. 42", "MUSTERLADEN")]
    [InlineData("MUSTERMARKT R4711", "MUSTERMARKT")]
    [InlineData("MUSTERMARKT SAGT DANKE. 98765", "MUSTERMARKT")]
    [InlineData("Beispieltank dankt", "BEISPIELTANK")]
    [InlineData("Muster*Shop//Online-Kauf", "MUSTER SHOP ONLINE KAUF")]
    public void RemovesNumbersAdditionsAndPunctuation(string counterparty, string expected) =>
        Assert.Equal(expected, CounterpartyKey.Normalize(counterparty));

    [Theory]
    [InlineData("Mustermarkt Beispielstadt", "MUSTERMARKT BEISPIELSTADT")]
    [InlineData("O2 Muster", "O2 MUSTER")]
    public void KeepsPlaceAndShortAlphanumericNames(string counterparty, string expected) =>
        Assert.Equal(expected, CounterpartyKey.Normalize(counterparty));

    [Fact]
    public void DifferentSpellingsShareOneKey()
    {
        var keys = new[] { "Mustermarkt GmbH", "MUSTERMARKT GMBH 1234", "mustermarkt  sagt danke", "Mustermarkt-GmbH, Fil. 0815" }
            .Select(CounterpartyKey.Normalize)
            .Distinct();

        Assert.Equal(["MUSTERMARKT"], keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("GmbH")]
    [InlineData("12345 / 678")]
    [InlineData("*** --- ***")]
    public void EmptyKeyWhenNothingMeaningfulRemains(string? counterparty) =>
        Assert.Equal("", CounterpartyKey.Normalize(counterparty));

    [Theory]
    [InlineData("Musterladen", "MUSTERLADEN SAGT DANKE 4711")]
    [InlineData("MUSTERLADEN BEISPIELSTADT", "Musterladen")]
    [InlineData("VISA Musterladen GmbH", "musterladen")]
    [InlineData("Bäckerei Muster", "BAECKEREI MUSTER FIL. 12")]
    public void Matches_SameOrContainedCounterparty(string a, string b) =>
        Assert.True(CounterpartyKey.Matches(a, b));

    [Theory]
    [InlineData("Musterladen", "Mustermarkt")]
    [InlineData("Muster", "MUSTERLADEN")]
    [InlineData("Musterladen Nord", "Musterladen Süd")]
    [InlineData("", "Musterladen")]
    [InlineData("12345", "12345")]
    [InlineData(null, null)]
    public void Matches_IsFalseForOtherOrMissingCounterparty(string? a, string? b) =>
        Assert.False(CounterpartyKey.Matches(a, b));
}
