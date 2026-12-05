namespace MoneyPenny.Domain.Transactions;

/// <summary>Eine vorhandene, noch nicht verknüpfte Buchung auf einem anderen eigenen Konto.</summary>
public readonly record struct TransferCandidate(int TransactionId, int AccountId, DateOnly BookingDate, decimal Amount);

/// <summary>Neue Buchung, zu der eine Gegenbuchung gesucht wird.</summary>
public readonly record struct TransferProbe(int Key, int AccountId, DateOnly BookingDate, decimal Amount);

/// <summary>
/// Findet zu neuen Buchungen die Gegenbuchung einer Umbuchung: anderes eigenes Konto, Gegenbetrag,
/// höchstens <see cref="MaxDaysApart"/> Tage Abstand. Jede Gegenbuchung wird höchstens einmal vergeben,
/// bevorzugt an die zeitlich nächste Buchung.
/// </summary>
public static class TransferMatcher
{
    public const int MaxDaysApart = 3;

    public static IReadOnlyDictionary<int, TransferCandidate> Match(IEnumerable<TransferProbe> probes, IEnumerable<TransferCandidate> candidates)
    {
        var pool = candidates.ToList();
        var pairs = probes
            .Where(p => p.Amount != 0)
            .SelectMany(p => pool
                .Where(c => c.AccountId != p.AccountId && c.Amount == -p.Amount && DaysApart(p, c) <= MaxDaysApart)
                .Select(c => (Probe: p, Candidate: c, Distance: DaysApart(p, c))))
            .OrderBy(x => x.Distance).ThenBy(x => x.Probe.Key).ThenBy(x => x.Candidate.TransactionId);

        var result = new Dictionary<int, TransferCandidate>();
        var used = new HashSet<int>();
        foreach (var (probe, candidate, _) in pairs)
        {
            if (!result.ContainsKey(probe.Key) && used.Add(candidate.TransactionId))
            {
                result[probe.Key] = candidate;
            }
        }
        return result;
    }

    private static int DaysApart(TransferProbe p, TransferCandidate c) =>
        Math.Abs(p.BookingDate.DayNumber - c.BookingDate.DayNumber);
}
