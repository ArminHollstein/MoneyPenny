using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen sind erfunden.</summary>
public sealed class CounterpartyClassifierTests
{
    private static readonly CounterpartyClassifier Classifier = CounterpartyClassifier.CreateDefault();

    [Theory]
    [InlineData("Stadtwerke Musterstadt GmbH")]
    [InlineData("STADTWERKE MUSTERSTADT")]
    [InlineData("Muster & Söhne GmbH & Co. KG")]
    [InlineData("Musterbau AG")]
    [InlineData("Beispiel SE")]
    [InlineData("Beispiel UG (haftungsbeschränkt)")]
    [InlineData("Musterverein e.V.")]
    [InlineData("Muster Verein e.V")]
    [InlineData("Muster eG")]
    [InlineData("Kreissparkasse Musterstadt")]
    [InlineData("Postbank")]
    [InlineData("Musterer Volksbank")]
    [InlineData("Bankhaus Beispiel")]
    [InlineData("Muster Versicherung")]
    [InlineData("Finanzamt Musterstadt")]
    [InlineData("Musterkrankenkasse")]
    [InlineData("Beispiel Holding")]
    [InlineData("Example Ltd.")]
    [InlineData("musterbau gmbh.")]
    public void LegalFormOrCompanyWord_IsCompany(string name) => Assert.True(Classifier.IsCompany(name, null));

    [Theory]
    [InlineData("Max Mustermann")]
    [InlineData("Erika Musterfrau")]
    [InlineData("Mustermann, Max")]
    [InlineData("Agnes Beispiel")]
    [InlineData("Sebastian Seidel")]
    [InlineData("Uwe Ugurlu")]
    [InlineData("Anna Bankier")]
    [InlineData("Hans Bank")]
    [InlineData("Deutsche Bank")]
    [InlineData("Jörg Egger")]
    [InlineData("")]
    [InlineData("   ")]
    public void NameWithoutStrongHint_IsTreatedAsPerson(string name) => Assert.False(Classifier.IsCompany(name, "Überweisung"));

    [Theory]
    [InlineData("Lastschrift")]
    [InlineData("Basislastschrift")]
    [InlineData("Firmenlastschrift")]
    [InlineData("Kartenzahlung")]
    [InlineData("Kartenzahlung; Filiale 12")]
    [InlineData("KARTENZAHLUNG")]
    public void DirectDebitOrCardPayment_MakesAnyCounterpartyACompany(string bookingText) =>
        Assert.True(Classifier.IsCompany("Netflix", bookingText));

    [Theory]
    [InlineData("Überweisung")]
    [InlineData("Dauerauftrag")]
    [InlineData("Gutschrift")]
    [InlineData(null)]
    public void OtherBookingTexts_DoNotMakeACompany(string? bookingText) =>
        Assert.False(Classifier.IsCompany("Max Mustermann", bookingText));

    /// <summary>Das einzelne Wort „Bank“ kann ein Nachname sein; die Lastschrift zeigt, dass es eine Bank ist.</summary>
    [Fact]
    public void SingleWordBank_IsCompanyOnlyWithDirectDebit()
    {
        Assert.False(Classifier.IsCompany("Deutsche Bank", "Überweisung"));
        Assert.True(Classifier.IsCompany("Deutsche Bank", "Lastschrift"));
    }

    [Fact]
    public void EmptyCounterparty_IsNeverACompany_EvenWithDirectDebit() => Assert.False(Classifier.IsCompany("", "Lastschrift"));

    [Fact]
    public void AdditionalRules_ExtendTheClassifier()
    {
        var classifier = new CounterpartyClassifier([new LegalFormRule(), new KnownNameRule("netflix")]);

        Assert.True(classifier.IsCompany("Netflix International", "Überweisung"));
        Assert.False(classifier.IsCompany("Max Mustermann", "Überweisung"));
    }

    private sealed class KnownNameRule(string fragment) : ICompanyRule
    {
        public bool Matches(string counterparty, string? bookingText) =>
            counterparty.Contains(fragment, StringComparison.OrdinalIgnoreCase);
    }
}
