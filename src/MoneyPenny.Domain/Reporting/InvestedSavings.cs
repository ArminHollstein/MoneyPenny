using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Ziel angelegten Geldes (Anlagekonto oder Depot); negativ, wenn die Entnahmen überwiegen.</summary>
public sealed record SavingsTarget(string Name, decimal Amount);

/// <summary>Im Zeitraum angelegtes Geld, aufgeteilt nach Ziel, und ausgehende Umbuchungen mit unbekanntem Ziel.</summary>
public sealed record InvestedSavingsSummary(decimal Total, IReadOnlyList<SavingsTarget> Targets, BookingTotal UnlinkedTransfersOut)
{
    public static InvestedSavingsSummary Empty { get; } = new(0, [], default);

    /// <summary>Angelegt ÷ Einnahmen; ohne Einnahmen keine Quote.</summary>
    public decimal? RateOf(decimal income) => income > 0 ? Math.Round(Total / income, 4) : null;
}

/// <summary>
/// Wie viel von den ausgewerteten Konten tatsächlich angelegt wurde: verknüpfte Umbuchungen auf Anlagekonten abzüglich
/// Entnahmen, dazu Wertpapierkäufe abzüglich Verkäufe. Gezählt wird nur auf Nicht-Anlagekonten – Geld, das aufs Tagesgeld und
/// von dort ins Depot geht, zählt so nur einmal. Umschichtungen zwischen Anlagekonten zählen nicht (siehe
/// <c>docs/plans/anlagequote.md</c>).
/// </summary>
public static class InvestedSavings
{
    public const string SecuritiesName = "Wertpapiere";

    /// <param name="accountIds">Ausgewertete Konten; <c>null</c> = alle (nicht archivierten).</param>
    /// <param name="savingsAccounts">Anlagekonten mit Namen, auch archivierte.</param>
    /// <param name="depotOfBooking">Depotname je Verrechnungsbuchung eines Wertpapiergeschäfts (Schlüssel: Buchungs-Id).</param>
    public static InvestedSavingsSummary Calculate(IEnumerable<ExcludedBooking> bookings, IReadOnlySet<int>? accountIds,
        IReadOnlyDictionary<int, string> savingsAccounts, IReadOnlyDictionary<int, string> depotOfBooking)
    {
        var relevant = bookings
            .Where(b => (accountIds is null || accountIds.Contains(b.AccountId)) && !savingsAccounts.ContainsKey(b.AccountId))
            .ToList();

        var targets = relevant
            .Select(b => (Booking: b, Target: TargetOf(b, savingsAccounts, depotOfBooking)))
            .Where(x => x.Target is not null)
            .GroupBy(x => x.Target!)
            .Select(g => new SavingsTarget(g.Key, -g.Sum(x => x.Booking.Amount)))
            .Where(t => t.Amount != 0)
            .OrderByDescending(t => t.Amount)
            .ToList();

        var unlinked = relevant.Where(b => b is { Kind: TransactionKind.Transfer, PartnerAccountId: null, Amount: < 0 }).ToList();
        return new InvestedSavingsSummary(targets.Sum(t => t.Amount), targets,
            new BookingTotal(unlinked.Count, -unlinked.Sum(b => b.Amount)));
    }

    private static string? TargetOf(ExcludedBooking booking, IReadOnlyDictionary<int, string> savingsAccounts,
        IReadOnlyDictionary<int, string> depotOfBooking) => booking switch
    {
        { Kind: TransactionKind.Transfer, PartnerAccountId: { } partner } => savingsAccounts.GetValueOrDefault(partner),
        { Kind: TransactionKind.SecurityTrade } => depotOfBooking.GetValueOrDefault(booking.TransactionId, SecuritiesName),
        _ => null,
    };
}
