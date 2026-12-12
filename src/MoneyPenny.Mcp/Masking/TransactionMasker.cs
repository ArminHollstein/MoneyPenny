using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Gegenseite einer Buchung, wie sie hinausgeht. <see cref="PersonName"/> und <see cref="Pseudonym"/> sind nur bei einer
/// Privatperson gesetzt; sie dienen dazu, den Namen auch im Verwendungszweck zu ersetzen.
/// </summary>
internal sealed record MaskedName(string Text, string? PersonName = null, string? Pseudonym = null);

/// <summary>
/// Die einzige Stelle, die entscheidet, was von einer Buchung hinausgeht. Firmen bleiben mit Namen sichtbar, andere
/// Gegenseiten werden pseudonymisiert; der Name erscheint dann auch im Verwendungszweck nicht mehr. Notizen gehen nie hinaus.
/// Vertragsnummern eigener Vorsorgeverträge (<see cref="KnownContractNumbers"/>) werden in Name und Verwendungszweck ersetzt.
/// </summary>
internal sealed class TransactionMasker(
    ICounterpartyClassifier classifier, PseudonymRegistry pseudonyms, KnownContractNumbers? contracts = null)
{
    public MaskedTransaction Mask(TransactionListItem item)
    {
        var counterparty = MaskName(item.Counterparty, item.BookingText, item.Kind);
        return new MaskedTransaction(
            item.Id,
            item.BookingDate,
            item.AccountName,
            item.Amount,
            item.CategoryText,
            counterparty.Text,
            IbanMasker.Mask(item.CounterpartyIban),
            PurposeMasker.Mask(MaskContracts(item.Purpose), counterparty.PersonName, counterparty.Pseudonym),
            item.BookingText,
            item.Tags,
            item.Kind.ToString(),
            item.IsPending);
    }

    /// <summary>
    /// Umbuchungen und Wertpapierhandel laufen zwischen eigenen Konten und Depots; ihre „Gegenseite“ ist kein fremder
    /// Mensch. Auch Firmennamen gehen durch die technische Maskierung (lange Nummern, E-Mail), weil Kartenzahlungen oft eine
    /// Referenznummer im Namen tragen.
    /// </summary>
    public MaskedName MaskName(string counterparty, string? bookingText, TransactionKind kind = TransactionKind.Regular)
    {
        var name = MaskContracts(counterparty.Trim());
        var isOwnAccount = kind is TransactionKind.Transfer or TransactionKind.SecurityTrade or TransactionKind.Valuation;
        if (isOwnAccount || classifier.IsCompany(name, bookingText))
        {
            return new MaskedName(PurposeMasker.Mask(name));
        }

        var pseudonym = pseudonyms.For(name);
        return new MaskedName(pseudonym, name, pseudonym);
    }

    // Vor den übrigen Regeln: Die Ziffernregel würde eine Nummer sonst nur teilweise ersetzen und unauffindbar machen.
    private string MaskContracts(string text) => contracts?.Mask(text) ?? text;
}
