namespace MoneyPenny.Domain.Investments;

/// <summary>Buchung auf dem Verrechnungskonto, die zu einer Depot-Transaktion gehören könnte.</summary>
public readonly record struct CashBookingCandidate(int TransactionId, DateOnly BookingDate, decimal Amount, bool IsImported);

/// <summary>Gesuchter Geldfluss einer Depot-Transaktion bzw. einer Zeile aus dem Kontoauszug.</summary>
public readonly record struct CashBookingProbe(int Key, DateOnly Date, decimal Amount);

/// <summary>
/// Ordnet Depot-Transaktionen und Buchungen auf dem Verrechnungskonto einander zu: gleicher Betrag, höchstens
/// <see cref="MaxDaysApart"/> Tage Abstand (Handelstag gegenüber Valuta). Jede Buchung wird höchstens einmal
/// vergeben, bevorzugt an den zeitlich nächsten Partner – so bleiben gleich hohe Sparplanraten verschiedener
/// Monate auseinander. Bei gleichem Abstand gewinnen Buchungen aus einem Kontoauszug-Import.
/// </summary>
public static class CashBookingMatcher
{
    public const int MaxDaysApart = 5;

    public static IReadOnlyDictionary<int, CashBookingCandidate> Match(IEnumerable<CashBookingProbe> probes, IEnumerable<CashBookingCandidate> candidates)
    {
        var pool = candidates.ToList();
        var pairs = probes
            .Where(p => p.Amount != 0)
            .SelectMany(p => pool
                .Where(c => c.Amount == p.Amount && Distance(p, c) <= MaxDaysApart)
                .Select(c => (Probe: p, Candidate: c, Distance: Distance(p, c))))
            .OrderBy(x => x.Distance).ThenByDescending(x => x.Candidate.IsImported)
            .ThenBy(x => x.Probe.Key).ThenBy(x => x.Candidate.TransactionId);

        var result = new Dictionary<int, CashBookingCandidate>();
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

    private static int Distance(CashBookingProbe p, CashBookingCandidate c) => Math.Abs(p.Date.DayNumber - c.BookingDate.DayNumber);
}
