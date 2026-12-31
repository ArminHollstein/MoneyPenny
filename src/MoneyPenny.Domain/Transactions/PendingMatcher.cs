using MoneyPenny.Domain.Categorization;

namespace MoneyPenny.Domain.Transactions;

/// <summary>Eine Vormerkung des Kontos, in die eine Bankbuchung aufgehen kann.</summary>
public readonly record struct PendingCandidate(int TransactionId, DateOnly BookingDate, decimal Amount, string Counterparty);

/// <summary>Eine Zeile der Importdatei, zu der eine Vormerkung gesucht wird.</summary>
public readonly record struct PendingProbe(int Key, DateOnly BookingDate, decimal Amount, string Counterparty);

public enum PendingMatchKind
{
    /// <summary>Betrag auf den Cent gleich.</summary>
    ExactAmount,

    /// <summary>Betrag weicht innerhalb der Toleranz ab (Trinkgeld, Tankstelle, Fremdwährung); nur bei passender Gegenseite.</summary>
    WithinTolerance,

    /// <summary>
    /// Betrag gleich und Gegenseite passt, die Bank bucht aber erst nach dem Datumsfenster (bis <see cref="PendingMatcherOptions.LateDaysAfter"/>) –
    /// etwa eine Zusatzzahlung, die erst zum Monatsende abgebucht wird. Nur ein Vorschlag: Der Nutzer bestätigt ihn.
    /// </summary>
    Late,
}

/// <summary>Treffer: Die Zeile bucht diese Vormerkung. <see cref="Deviation"/> = Bankbetrag minus vorgemerkter Betrag.</summary>
public sealed record PendingMatch(PendingCandidate Pending, PendingMatchKind Kind, decimal Deviation, bool SameCounterparty);

/// <summary>Toleranzen des <see cref="PendingMatcher"/>; erste Werte, nach echten Fällen zu prüfen.</summary>
public sealed record PendingMatcherOptions
{
    public static PendingMatcherOptions Default { get; } = new();

    /// <summary>Erlaubte Abweichung des Betrags relativ zur Vormerkung …</summary>
    public decimal RelativeTolerance { get; init; } = 0.10m;

    /// <summary>… höchstens jedoch so viel.</summary>
    public decimal MaxTolerance { get; init; } = 5m;

    /// <summary>So viele Tage darf die Bank vor dem vorgemerkten Datum buchen (Vormerkung erst am Abend erfasst).</summary>
    public int DaysBefore { get; init; } = 1;

    /// <summary>So viele Tage darf die Bank nach dem vorgemerkten Datum buchen (Wochenende, Feiertage, Kreditkarte).</summary>
    public int DaysAfter { get; init; } = 10;

    /// <summary>Bis so viele Tage nach dem vorgemerkten Datum gilt eine Buchung mit gleichem Betrag und gleicher Gegenseite als später Treffer.</summary>
    public int LateDaysAfter { get; init; } = 45;
}

/// <summary>
/// Findet beim Import zu jeder Zeile die Vormerkung desselben Kontos, die sie bucht. Bedingungen: gleiches Vorzeichen,
/// Datum im Fenster, Betrag gleich – oder innerhalb der Toleranz, dann aber mit passender Gegenseite. Später als das Fenster
/// zählt nur gleicher Betrag mit passender Gegenseite (<see cref="PendingMatchKind.Late"/>), und nur nach allen pünktlichen Treffern.
/// Jede Vormerkung wird höchstens einmal vergeben, zuerst an das beste Paar (<see cref="Rank"/>), dann an das mit dem
/// kleinsten Datumsabstand und der kleinsten Abweichung.
/// </summary>
public sealed class PendingMatcher(PendingMatcherOptions? options = null)
{
    private readonly PendingMatcherOptions _options = options ?? PendingMatcherOptions.Default;

    public IReadOnlyDictionary<int, PendingMatch> Match(IEnumerable<PendingProbe> probes, IEnumerable<PendingCandidate> candidates)
    {
        var pool = candidates.ToList();
        var pairs = probes
            .Where(p => p.Amount != 0)
            .SelectMany(p => pool.Select(c => (Probe: p, Match: TryMatch(p, c))))
            .Where(x => x.Match is not null)
            .Select(x => (x.Probe, Match: x.Match!))
            .OrderBy(x => Rank(x.Match))
            .ThenBy(x => DaysApart(x.Probe, x.Match.Pending))
            .ThenBy(x => Math.Abs(x.Match.Deviation))
            .ThenBy(x => x.Probe.Key)
            .ThenBy(x => x.Match.Pending.TransactionId);

        var result = new Dictionary<int, PendingMatch>();
        var used = new HashSet<int>();
        foreach (var (probe, match) in pairs)
        {
            if (!result.ContainsKey(probe.Key) && used.Add(match.Pending.TransactionId))
            {
                result[probe.Key] = match;
            }
        }
        return result;
    }

    /// <summary>
    /// Die Gegenseite wiegt schwerer als der genaue Betrag: „LIDL −20,00“ bucht eher die Vormerkung „Lidl −19,50“
    /// als „Bäcker −20,00“. Ohne passende Gegenseite zählt nur der genaue Betrag.
    /// </summary>
    private static int Rank(PendingMatch match) => (match.SameCounterparty, match.Kind) switch
    {
        (true, PendingMatchKind.ExactAmount) => 0,
        (true, PendingMatchKind.WithinTolerance) => 1,
        (_, PendingMatchKind.Late) => 3,
        _ => 2,
    };

    private PendingMatch? TryMatch(PendingProbe probe, PendingCandidate pending)
    {
        if (Math.Sign(probe.Amount) != Math.Sign(pending.Amount))
        {
            return null;
        }

        var deviation = probe.Amount - pending.Amount;
        var sameCounterparty = CounterpartyKey.Matches(probe.Counterparty, pending.Counterparty);
        if (!IsInDateWindow(probe, pending))
        {
            return IsLate(probe, pending) && deviation == 0 && sameCounterparty
                ? new PendingMatch(pending, PendingMatchKind.Late, 0, sameCounterparty)
                : null;
        }
        if (deviation == 0)
        {
            return new PendingMatch(pending, PendingMatchKind.ExactAmount, 0, sameCounterparty);
        }
        return sameCounterparty && Math.Abs(deviation) <= ToleranceFor(pending.Amount)
            ? new PendingMatch(pending, PendingMatchKind.WithinTolerance, deviation, sameCounterparty)
            : null;
    }

    /// <summary>
    /// Die Vormerkung hätte längst gebucht sein müssen: Ein Import reicht schon über ihr Datumsfenster hinaus, hat sie aber nicht
    /// gebucht – bezahlt, storniert oder nie abgebucht?
    /// </summary>
    public bool IsOverdue(DateOnly pendingDate, DateOnly importedUntil) =>
        importedUntil.DayNumber - pendingDate.DayNumber > _options.DaysAfter;

    private bool IsInDateWindow(PendingProbe probe, PendingCandidate pending)
    {
        var offset = probe.BookingDate.DayNumber - pending.BookingDate.DayNumber;
        return offset >= -_options.DaysBefore && offset <= _options.DaysAfter;
    }

    private bool IsLate(PendingProbe probe, PendingCandidate pending)
    {
        var offset = probe.BookingDate.DayNumber - pending.BookingDate.DayNumber;
        return offset > _options.DaysAfter && offset <= _options.LateDaysAfter;
    }

    private decimal ToleranceFor(decimal pendingAmount) =>
        Math.Min(Math.Abs(pendingAmount) * _options.RelativeTolerance, _options.MaxTolerance);

    private static int DaysApart(PendingProbe probe, PendingCandidate pending) =>
        Math.Abs(probe.BookingDate.DayNumber - pending.BookingDate.DayNumber);
}
