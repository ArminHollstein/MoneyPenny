namespace MoneyPenny.Domain.Importing;

public enum DuplicateStatus
{
    New,

    /// <summary>Genau diese Buchung wurde schon importiert (gleicher Fingerabdruck).</summary>
    Duplicate,

    /// <summary>
    /// Eine Buchung mit gleichem Datum und Betrag existiert bereits: von Hand erfasst (mit gleichem Empfänger)
    /// oder aus einer anderen Datei importiert, deren Texte anders lauten (z. B. PDF- statt CSV-Auszug).
    /// </summary>
    PossibleDuplicate,
}

/// <summary>Bereits vorhandene Buchung eines Kontos, soweit für die Dublettenprüfung nötig.</summary>
public readonly record struct ExistingBooking(string? ImportHash, DateOnly BookingDate, decimal Amount, string Counterparty);

/// <summary>Eine Zeile der Datei für die Dublettenprüfung: Fingerabdruck (aktuell und früheres Verfahren) und Merkmale.</summary>
public readonly record struct DuplicateProbe(string Hash, string? LegacyHash, FingerprintSource Row);

public sealed class DuplicateDetector
{
    private readonly HashSet<string> _knownHashes;
    private readonly HashSet<(DateOnly, decimal, string)> _manualBookings;
    private readonly Dictionary<(DateOnly, decimal), int> _importedByDateAndAmount;

    public DuplicateDetector(IEnumerable<ExistingBooking> existing)
    {
        var list = existing.ToList();
        _knownHashes = list.Where(e => e.ImportHash is not null).Select(e => e.ImportHash!).ToHashSet();
        _manualBookings = list.Where(e => e.ImportHash is null)
            .Select(e => (e.BookingDate, e.Amount, ImportFingerprint.NormalizeText(e.Counterparty)))
            .ToHashSet();
        _importedByDateAndAmount = list.Where(e => e.ImportHash is not null)
            .CountBy(e => (e.BookingDate, e.Amount))
            .ToDictionary(g => g.Key, g => g.Value);
    }

    /// <summary>
    /// Ordnet alle Zeilen einer Datei ein. Importierte Buchungen gleichen Datums und Betrags werden gezählt:
    /// Jede kann nur eine Zeile der Datei abdecken, zuerst die mit gleichem Fingerabdruck – so bleiben zwei gleiche
    /// Einkäufe am selben Tag zwei Buchungen, auch wenn nur einer schon vorhanden ist.
    /// </summary>
    public IReadOnlyList<DuplicateStatus> ClassifyAll(IReadOnlyList<DuplicateProbe> probes)
    {
        var result = probes.Select(p => IsKnown(p) ? DuplicateStatus.Duplicate : DuplicateStatus.New).ToArray();
        var remaining = new Dictionary<(DateOnly, decimal), int>(_importedByDateAndAmount);
        foreach (var (probe, i) in probes.Select((p, i) => (p, i)).Where(x => result[x.i] == DuplicateStatus.Duplicate))
        {
            Consume(remaining, Key(probe));
        }
        for (var i = 0; i < probes.Count; i++)
        {
            if (result[i] == DuplicateStatus.New && (IsManual(probes[i].Row) || Consume(remaining, Key(probes[i]))))
            {
                result[i] = DuplicateStatus.PossibleDuplicate;
            }
        }
        return result;
    }

    private bool IsKnown(DuplicateProbe p) =>
        _knownHashes.Contains(p.Hash) || (p.LegacyHash is not null && _knownHashes.Contains(p.LegacyHash));

    private bool IsManual(FingerprintSource row) =>
        _manualBookings.Contains((row.BookingDate, row.Amount, ImportFingerprint.NormalizeText(row.Counterparty)));

    private static (DateOnly, decimal) Key(DuplicateProbe p) => (p.Row.BookingDate, p.Row.Amount);

    private static bool Consume(Dictionary<(DateOnly, decimal), int> remaining, (DateOnly, decimal) key)
    {
        if (remaining.GetValueOrDefault(key) <= 0)
        {
            return false;
        }
        remaining[key]--;
        return true;
    }
}
