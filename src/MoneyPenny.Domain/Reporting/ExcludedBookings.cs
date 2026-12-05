using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Buchung, die in Einnahmen und Ausgaben nicht zählt: Umbuchung oder Wertpapierhandel.</summary>
/// <param name="PartnerAccountId">Gegenkonto einer verknüpften Umbuchung; <c>null</c> bei unverknüpften Umbuchungen und Wertpapierhandel.</param>
/// <param name="PartnerIsArchived">Das Gegenkonto ist archiviert und damit nie Teil einer Auswertung.</param>
/// <param name="Counterparty">Gegenseite laut Buchung – bei unverknüpften Umbuchungen der einzige Hinweis aufs Ziel.</param>
public readonly record struct ExcludedBooking(
    int TransactionId, int AccountId, DateOnly Date, decimal Amount, TransactionKind Kind, int? PartnerAccountId, bool PartnerIsArchived,
    string Counterparty = "");

public readonly record struct BookingTotal(int Count, decimal Amount);

/// <summary>Was die Auswertung „Einnahmen und Ausgaben“ bewusst auslässt, getrennt nach Richtung.</summary>
public sealed record ExcludedBookingsSummary(
    BookingTotal TransfersIn,
    BookingTotal TransfersOut,
    BookingTotal Purchases,
    BookingTotal Sales,
    IReadOnlyList<int> TransactionIds)
{
    public static ExcludedBookingsSummary Empty { get; } = new(default, default, default, default, []);

    public bool IsEmpty => TransactionIds.Count == 0;
}

public static class ExcludedBookings
{
    /// <summary>
    /// Fasst die Buchungen der gewählten Konten zusammen. Umbuchungen zwischen zwei gewählten Konten heben sich auf und
    /// fehlen deshalb; <paramref name="accountIds"/> = <c>null</c> bedeutet alle (nicht archivierten) Konten.
    /// </summary>
    public static ExcludedBookingsSummary Summarize(IEnumerable<ExcludedBooking> bookings, IReadOnlySet<int>? accountIds)
    {
        var relevant = bookings
            .Where(b => accountIds is null || accountIds.Contains(b.AccountId))
            .Where(b => !IsBetweenSelectedAccounts(b, accountIds))
            .ToList();

        return new ExcludedBookingsSummary(
            Total(relevant, TransactionKind.Transfer, incoming: true),
            Total(relevant, TransactionKind.Transfer, incoming: false),
            Total(relevant, TransactionKind.SecurityTrade, incoming: false),
            Total(relevant, TransactionKind.SecurityTrade, incoming: true),
            relevant.Select(b => b.TransactionId).ToList());
    }

    private static bool IsBetweenSelectedAccounts(ExcludedBooking booking, IReadOnlySet<int>? accountIds) =>
        booking is { Kind: TransactionKind.Transfer, PartnerAccountId: { } partner, PartnerIsArchived: false }
        && (accountIds is null || accountIds.Contains(partner));

    /// <summary>Beträge als positive Summe; bei Wertpapierhandel ist ein Kauf der Abgang, ein Verkauf der Zugang.</summary>
    private static BookingTotal Total(IEnumerable<ExcludedBooking> bookings, TransactionKind kind, bool incoming)
    {
        var matching = bookings.Where(b => b.Kind == kind && (b.Amount > 0) == incoming).ToList();
        return new BookingTotal(matching.Count, Math.Abs(matching.Sum(b => b.Amount)));
    }
}
