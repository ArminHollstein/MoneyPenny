using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Reporting;

/// <summary>
/// Eine erkannte regelmäßige Zahlung (Abo, Vertrag, Gehalt …); <see cref="Amount"/> mit Vorzeichen,
/// <see cref="TransactionIds"/> sind die Buchungen, aus denen sie erkannt wurde.
/// </summary>
public sealed record RecurringPayment(
    int AccountId,
    string Counterparty,
    RecurrenceInterval Interval,
    decimal Amount,
    DateOnly LastDate,
    DateOnly NextDate,
    int Occurrences,
    int? CategoryId,
    IReadOnlyList<int> TransactionIds)
{
    /// <summary>Auf einen Monat umgerechneter Betrag, z. B. Jahresbeitrag / 12.</summary>
    public decimal MonthlyAmount => Interval switch
    {
        RecurrenceInterval.Weekly => Math.Round(Amount * 52 / 12, 2),
        RecurrenceInterval.Monthly => Amount,
        RecurrenceInterval.Quarterly => Math.Round(Amount / 3, 2),
        RecurrenceInterval.HalfYearly => Math.Round(Amount / 6, 2),
        RecurrenceInterval.Yearly => Math.Round(Amount / 12, 2),
        _ => Amount,
    };
}

/// <summary>
/// Erkennt regelmäßige Zahlungen: gleiche Gegenpartei auf demselben Konto, ähnlicher Betrag
/// und überwiegend gleiche Abstände. Zahlungen, deren nächster Termin deutlich überfällig ist, gelten als beendet –
/// gemessen am Datenstand des Kontos (letzte Buchung), damit ein länger zurückliegender Import nicht alles beendet.
/// </summary>
public static class RecurringDetector
{
    private const int MinOccurrences = 3;

    /// <summary>Anteil der Abstände, die zum Rhythmus passen müssen (einzelne Ausreißer, z. B. verschobene Abbuchungen, sind erlaubt).</summary>
    private const double RequiredRegularity = 0.7;

    /// <summary>Beträge gelten als gleich, wenn sie höchstens so weit voneinander abweichen (z. B. schwankende Stromabschläge).</summary>
    private const decimal AmountTolerance = 0.15m;

    private static readonly (RecurrenceInterval Interval, int MinDays, int MaxDays, int GraceDays)[] Rhythms =
    [
        (RecurrenceInterval.Weekly, 5, 9, 4),
        (RecurrenceInterval.Monthly, 25, 36, 10),
        (RecurrenceInterval.Quarterly, 80, 100, 20),
        (RecurrenceInterval.HalfYearly, 170, 195, 30),
        (RecurrenceInterval.Yearly, 345, 385, 45),
    ];

    private readonly record struct Payment(int TransactionId, DateOnly Date, decimal Amount, string Counterparty, int? CategoryId);

    public static IReadOnlyList<RecurringPayment> Detect(IEnumerable<ReportEntry> entries, DateOnly asOf)
    {
        var payments = ToPayments(entries).ToList();
        var dataHorizon = payments.GroupBy(p => p.AccountId)
            .ToDictionary(g => g.Key, g => Min(g.Max(p => p.Payment.Date), asOf));

        return payments
            .GroupBy(p => (p.AccountId, Counterparty: CounterpartyRanking.Normalize(p.Payment.Counterparty), Sign: Math.Sign(p.Payment.Amount)))
            .Where(g => g.Key.Counterparty.Length > 0 && g.Key.Sign != 0)
            .SelectMany(g => ClusterByAmount(g.Select(p => p.Payment))
                .Select(cluster => Analyze(g.Key.AccountId, cluster, dataHorizon[g.Key.AccountId])))
            .OfType<RecurringPayment>()
            .OrderBy(r => r.MonthlyAmount)
            .ToList();
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>Fasst die Splits einer Buchung zu einer Zahlung zusammen; Kategorie ist die des größten Anteils.</summary>
    private static IEnumerable<(int AccountId, Payment Payment)> ToPayments(IEnumerable<ReportEntry> entries) =>
        entries.GroupBy(e => e.TransactionId).Select(g =>
        {
            var first = g.First();
            var category = g.OrderByDescending(e => Math.Abs(e.Amount)).First().CategoryId;
            return (first.AccountId, new Payment(g.Key, first.Date, g.Sum(e => e.Amount), first.Counterparty, category));
        });

    private static IEnumerable<List<Payment>> ClusterByAmount(IEnumerable<Payment> payments)
    {
        List<Payment>? cluster = null;
        foreach (var payment in payments.OrderBy(p => Math.Abs(p.Amount)))
        {
            if (cluster is null || Math.Abs(payment.Amount) > Math.Abs(cluster[0].Amount) * (1 + AmountTolerance) + 1)
            {
                if (cluster is not null)
                {
                    yield return cluster;
                }
                cluster = [];
            }
            cluster.Add(payment);
        }
        if (cluster is not null)
        {
            yield return cluster;
        }
    }

    private static RecurringPayment? Analyze(int accountId, List<Payment> cluster, DateOnly dataHorizon)
    {
        if (cluster.Count < MinOccurrences)
        {
            return null;
        }

        var ordered = cluster.OrderBy(p => p.Date).ToList();
        var gaps = ordered.Zip(ordered.Skip(1), (a, b) => b.Date.DayNumber - a.Date.DayNumber).ToList();
        var median = gaps.Order().ElementAt(gaps.Count / 2);
        if (Rhythms.FirstOrDefault(r => median >= r.MinDays && median <= r.MaxDays) is not { MaxDays: > 0 } rhythm)
        {
            return null;
        }

        var regular = gaps.Count(g => g >= rhythm.MinDays && g <= rhythm.MaxDays);
        if (regular < gaps.Count * RequiredRegularity)
        {
            return null;
        }

        var last = ordered[^1];
        var next = rhythm.Interval.AddTo(last.Date);
        if (dataHorizon > next.AddDays(rhythm.GraceDays))
        {
            return null;
        }

        return new RecurringPayment(accountId, last.Counterparty.Trim(), rhythm.Interval, last.Amount, last.Date, next,
            ordered.Count, last.CategoryId ?? ordered.LastOrDefault(p => p.CategoryId is not null).CategoryId,
            ordered.Select(p => p.TransactionId).ToList());
    }
}
