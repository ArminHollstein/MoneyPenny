using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Macht abgehende Umbuchungen und Wertpapierkäufe einer Kontogruppe (z. B. der Girokonten) für den
/// <see cref="RecurringDetector"/> sichtbar: als <see cref="ReportEntry"/> ohne Kategorie, die Gegenseite ist das Ziel.
/// So wird eine monatliche Sparrate aufs Tagesgeld oder ein ETF-Sparplan wie ein Abo erkannt.
/// </summary>
public static class RecurringTransferEntries
{
    public const string SecurityPurchase = "→ Wertpapierkauf";
    public const string UnknownTransfer = "Umbuchung";

    /// <param name="groupAccountIds">Konten der Gruppe; Umbuchungen zwischen ihnen heben sich auf und bleiben außen vor.</param>
    /// <param name="accountNames">Namen der Zielkonten verknüpfter Umbuchungen.</param>
    public static IEnumerable<ReportEntry> From(IEnumerable<ExcludedBooking> excluded, IReadOnlySet<int> groupAccountIds,
        IReadOnlyDictionary<int, string> accountNames) =>
        excluded
            .Where(b => b.Amount < 0 && groupAccountIds.Contains(b.AccountId))
            .Where(b => b is not { Kind: TransactionKind.Transfer, PartnerAccountId: { } partner } || !groupAccountIds.Contains(partner))
            .Select(b => new ReportEntry(b.TransactionId, b.AccountId, b.Date, b.Amount, null, TargetOf(b, accountNames)));

    private static string TargetOf(ExcludedBooking booking, IReadOnlyDictionary<int, string> accountNames)
    {
        if (booking.Kind == TransactionKind.SecurityTrade)
        {
            return SecurityPurchase;
        }
        if (booking.PartnerAccountId is { } partner && accountNames.TryGetValue(partner, out var name))
        {
            return "→ " + name;
        }
        return string.IsNullOrWhiteSpace(booking.Counterparty) ? UnknownTransfer : booking.Counterparty;
    }
}
