namespace MoneyPenny.Domain.Transactions;

/// <summary>Abgang und passender Zugang auf einem anderen eigenen Konto.</summary>
public readonly record struct TransferPair(TransferCandidate Outgoing, TransferCandidate Incoming);

/// <summary>
/// Findet unter allen noch nicht verknüpften Buchungen Paare, die wie eine Umbuchung zwischen eigenen Konten aussehen:
/// gleicher Betrag mit umgekehrtem Vorzeichen, verschiedene Konten, höchstens <see cref="TransferMatcher.MaxDaysApart"/>
/// Tage Abstand – nach denselben Regeln wie beim Import. Jede Buchung gehört höchstens zu einem Paar, die zeitlich
/// nächsten zuerst. Gedacht für Buchungen, die importiert wurden, bevor das Gegenkonto existierte.
/// </summary>
public static class TransferFinder
{
    public static IReadOnlyList<TransferPair> FindPairs(IEnumerable<TransferCandidate> unlinked)
    {
        var all = unlinked.ToList();
        var incomingByAmount = all.Where(c => c.Amount > 0).ToLookup(c => c.Amount);
        var options = all.Where(c => c.Amount < 0)
            .SelectMany(o => incomingByAmount[-o.Amount]
                .Where(i => i.AccountId != o.AccountId && DaysApart(o, i) <= TransferMatcher.MaxDaysApart)
                .Select(i => (Outgoing: o, Incoming: i, Distance: DaysApart(o, i))))
            .OrderBy(x => x.Distance).ThenBy(x => x.Outgoing.TransactionId).ThenBy(x => x.Incoming.TransactionId);

        var used = new HashSet<int>();
        var pairs = new List<TransferPair>();
        foreach (var (outgoing, incoming, _) in options)
        {
            if (!used.Contains(outgoing.TransactionId) && !used.Contains(incoming.TransactionId))
            {
                used.Add(outgoing.TransactionId);
                used.Add(incoming.TransactionId);
                pairs.Add(new TransferPair(outgoing, incoming));
            }
        }
        return pairs.OrderBy(p => p.Outgoing.BookingDate).ThenBy(p => p.Outgoing.TransactionId).ToList();
    }

    private static int DaysApart(TransferCandidate a, TransferCandidate b) => Math.Abs(a.BookingDate.DayNumber - b.BookingDate.DayNumber);
}
