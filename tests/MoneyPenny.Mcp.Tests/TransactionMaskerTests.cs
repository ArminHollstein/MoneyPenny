using System.Text.Json;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen, IBANs und Nummern sind erfunden.</summary>
public sealed class TransactionMaskerTests
{
    private const string FakeIban = "DE89370400440532013000";
    private const string SecretNote = "Geheime Notiz zur Scheidung";

    private readonly PseudonymRegistry _pseudonyms = new();
    private readonly TransactionMasker _masker;

    public TransactionMaskerTests() => _masker = new TransactionMasker(CounterpartyClassifier.CreateDefault(), _pseudonyms);

    private static TransactionListItem Item(
        string counterparty, string purpose = "", string? bookingText = "Überweisung", string? iban = FakeIban,
        TransactionKind kind = TransactionKind.Regular, int id = 1, string? notes = SecretNote) =>
        new(id, 10, "Girokonto", new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 4), counterparty, purpose, notes,
            -89.90m, kind, "Wohnen › Strom", "#336699", true, false, ["Fix"], 1234.56m, iban, bookingText);

    private static TransactionMasker MaskerWithContract(string contractNumber)
    {
        var contracts = new KnownContractNumbers(null!);
        contracts.Set([contractNumber]);
        return new TransactionMasker(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry(), contracts);
    }

    [Theory]
    [InlineData("Riester-Beitrag Vertrag RV-2019-4471 12/2026", "Riester-Beitrag Vertrag [Vertrag] 12/2026")]
    [InlineData("Beitrag RV 2019 4471", "Beitrag [Vertrag]")]
    [InlineData("rv20194471 Dezember", "[Vertrag] Dezember")]
    public void ContractNumber_IsReplaced_InAnySpelling(string purpose, string expected)
    {
        var masked = MaskerWithContract("RV-2019-4471").Mask(Item("Beispiel Lebensversicherung AG", purpose, kind: TransactionKind.Transfer));

        Assert.Equal(expected, masked.Purpose);
    }

    [Fact]
    public void ContractNumber_InsideALongerNumber_IsNoContract()
    {
        var masked = MaskerWithContract("RV-2019-4471").Mask(Item("Beispiel AG", "Ref XRV20194471"));

        Assert.DoesNotContain(KnownContractNumbers.Placeholder, masked.Purpose);
    }

    [Fact]
    public void ContractNumber_InTheCounterparty_IsReplaced()
    {
        var masked = MaskerWithContract("LV-88-1234").Mask(Item("Lebensversicherung LV-88-1234", kind: TransactionKind.Transfer));

        Assert.Equal("Lebensversicherung [Vertrag]", masked.Counterparty);
    }

    [Fact]
    public void Company_KeepsItsName_AndAmountDateCategoryAccountStayUnchanged()
    {
        var masked = _masker.Mask(Item("Stadtwerke Musterstadt GmbH", "Abschlag November"));

        Assert.Equal("Stadtwerke Musterstadt GmbH", masked.Counterparty);
        Assert.Equal("Abschlag November", masked.Purpose);
        Assert.Equal(new DateOnly(2026, 11, 3), masked.Date);
        Assert.Equal(-89.90m, masked.Amount);
        Assert.Equal("Wohnen › Strom", masked.Category);
        Assert.Equal("Girokonto", masked.Account);
        Assert.Equal(["Fix"], masked.Tags);
    }

    [Fact]
    public void Person_BecomesPseudonym_AlsoInThePurpose()
    {
        var masked = _masker.Mask(Item("Max Mustermann", "Miete von Max Mustermann November"));

        Assert.Equal("Gegenseite #1", masked.Counterparty);
        Assert.Equal("Miete von Gegenseite #1 November", masked.Purpose);
    }

    [Fact]
    public void SamePersonInSeveralBookings_GetsTheSamePseudonym_OthersGetOtherOnes()
    {
        var first = _masker.Mask(Item("Max Mustermann", id: 1));
        var other = _masker.Mask(Item("Erika Musterfrau", id: 2));
        var again = _masker.Mask(Item("MAX MUSTERMANN", id: 3));

        Assert.Equal("Gegenseite #1", first.Counterparty);
        Assert.Equal("Gegenseite #2", other.Counterparty);
        Assert.Equal(first.Counterparty, again.Counterparty);
    }

    [Fact]
    public void CardPaymentWithoutLegalForm_IsACompany_ByBookingText()
    {
        var masked = _masker.Mask(Item("Netflix", bookingText: "Kartenzahlung"));

        Assert.Equal("Netflix", masked.Counterparty);
    }

    [Fact]
    public void Iban_IsShortened_AndMissingIbanStaysNull()
    {
        Assert.Equal("DE89 **** **** **** **30 00", _masker.Mask(Item("Stadtwerke Musterstadt GmbH")).CounterpartyIban);
        Assert.Null(_masker.Mask(Item("Stadtwerke Musterstadt GmbH", iban: null)).CounterpartyIban);
    }

    [Fact]
    public void PurposeDetails_AreMasked_EvenForCompanies()
    {
        var masked = _masker.Mask(Item("Stadtwerke Musterstadt GmbH", "Kd-Nr 123456 an max@example.org"));

        Assert.Equal("Kd-Nr ****** an [E-Mail]", masked.Purpose);
    }

    [Fact]
    public void CardReferenceNumberInACompanyName_IsMasked()
    {
        var masked = _masker.Mask(Item("NETFLIX.COM 4029357733", bookingText: "Kartenzahlung"));

        Assert.Equal("NETFLIX.COM **********", masked.Counterparty);
    }

    [Theory]
    [InlineData(TransactionKind.Transfer)]
    [InlineData(TransactionKind.SecurityTrade)]
    public void TransfersAndSecurityTrades_KeepTheirOwnAccountNames_AndUseNoPseudonym(TransactionKind kind)
    {
        var masked = _masker.Mask(Item("Tagesgeld", "Sparen", kind: kind));

        Assert.Equal("Tagesgeld", masked.Counterparty);
        Assert.Equal(kind.ToString(), masked.Kind);
        Assert.Equal("Gegenseite #1", _masker.Mask(Item("Max Mustermann")).Counterparty);
    }

    [Fact]
    public void EmptyCounterparty_IsMarkedAsUnnamed_AndConsumesNoPseudonym()
    {
        Assert.Equal("(ohne Namen)", _masker.Mask(Item("")).Counterparty);
        Assert.Equal("Gegenseite #1", _masker.Mask(Item("Max Mustermann")).Counterparty);
    }

    /// <summary>Der Kern des Datenschutzes: Was die Maskierung ausschließen soll, steht nirgends im Ergebnis.</summary>
    [Fact]
    public void SerializedResult_ContainsNoRawPersonalData()
    {
        var item = Item("Max Mustermann", "Miete Max Mustermann Mandat 9876543210 max@example.org Tel 0173 1234567");

        var json = JsonSerializer.Serialize(_masker.Mask(item));

        Assert.DoesNotContain("Mustermann", json);
        Assert.DoesNotContain("Max ", json);
        Assert.DoesNotContain(SecretNote, json);
        Assert.DoesNotContain("Geheime", json);
        Assert.DoesNotContain(FakeIban, json);
        Assert.DoesNotContain("0532", json);
        Assert.DoesNotContain("9876543210", json);
        Assert.DoesNotContain("max@example.org", json);
        Assert.DoesNotContain("1234567", json);
    }

    /// <summary>Hält die Form des Ergebnisses fest: Ein neues Feld muss bewusst hinzugefügt und hier angepasst werden.</summary>
    [Fact]
    public void MaskedTransaction_HasExactlyTheIntendedFields()
    {
        var fields = typeof(MaskedTransaction).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(
            ["Account", "Amount", "BookingText", "Category", "Counterparty", "CounterpartyIban", "Date", "Id", "IsPending", "Kind", "Purpose",
                "Tags"],
            fields);
    }
}
