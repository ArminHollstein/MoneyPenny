namespace MoneyPenny.Domain.Reporting;

[Flags]
public enum UnusualReason
{
    None = 0,

    /// <summary>Erste Lastschrift dieser Gegenpartei.</summary>
    NewDirectDebit = 1,

    /// <summary>Deutlich höher als sonst bei dieser Gegenpartei bzw. ohne Vergleich über der Schwelle.</summary>
    UnusuallyHigh = 2,
}

/// <summary>Eine Buchung als Ganzes (nicht je Split), wie sie für die Erkennung gebraucht wird.</summary>
public readonly record struct BookingFact(int TransactionId, int AccountId, DateOnly Date, decimal Amount, string Counterparty, bool IsDirectDebit);

/// <param name="TypicalAmount">Median der bisherigen Ausgaben bei dieser Gegenpartei (positiv); leer ohne ausreichende Historie.</param>
public sealed record UnusualBooking(BookingFact Booking, UnusualReason Reason, decimal? TypicalAmount);

/// <summary>
/// Findet unter neu importierten Ausgaben ungewöhnlich hohe Beträge und erste Lastschriften einer Gegenpartei.
/// Verglichen wird über alle Konten mit der bisherigen Historie; neue Buchungen zählen in Datumsreihenfolge selbst zur
/// Historie, damit z. B. drei Lastschriften desselben neuen Vertrags nur einmal als neu gelten. Konten ohne Historie
/// (erster Import) werden nicht geprüft – dort wäre jede Buchung „neu“.
/// </summary>
public static class UnusualBookingDetector
{
    /// <summary>So viele frühere Ausgaben braucht eine Gegenpartei für einen Vergleich mit ihrem Median.</summary>
    public const int MinHistory = 3;

    /// <summary>Ab diesem Vielfachen des Medians gilt eine Ausgabe als ungewöhnlich hoch.</summary>
    public const decimal OutlierFactor = 3m;

    /// <summary>Kleinere Beträge sind nie ungewöhnlich hoch (z. B. 3 € statt 1 € beim Bäcker).</summary>
    public const decimal MinOutlierAmount = 100m;

    public const decimal DefaultThresholdWithoutHistory = 500m;

    /// <param name="threshold">Ausgaben ohne ausreichende Historie gelten ab diesem Betrag als ungewöhnlich hoch.</param>
    public static IReadOnlyList<UnusualBooking> Detect(IEnumerable<BookingFact> newBookings, IEnumerable<BookingFact> history,
        decimal threshold = DefaultThresholdWithoutHistory)
    {
        var known = history.ToList();
        var accountsWithHistory = known.Select(b => b.AccountId).ToHashSet();
        var expenses = known.Where(b => b.Amount < 0 && Key(b).Length > 0)
            .GroupBy(Key)
            .ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<UnusualBooking>();
        foreach (var booking in newBookings.OrderBy(b => b.Date).ThenBy(b => b.TransactionId))
        {
            if (booking.Amount >= 0 || !accountsWithHistory.Contains(booking.AccountId))
            {
                continue;
            }

            var previous = HistoryOf(booking, expenses);
            if (Check(booking, previous, threshold) is { } unusual)
            {
                result.Add(unusual);
            }
            previous.Add(booking);
        }
        return result;
    }

    /// <summary>Buchungstexte wie „Lastschrift“, „FOLGELASTSCHRIFT“ oder „SEPA-Lastschrift“; Rücklastschriften sind Gutschriften und fallen über das Vorzeichen heraus.</summary>
    public static bool IsDirectDebit(string? bookingText) =>
        bookingText?.Contains("lastschrift", StringComparison.OrdinalIgnoreCase) == true;

    private static UnusualBooking? Check(BookingFact booking, List<BookingFact> previous, decimal threshold)
    {
        var reason = UnusualReason.None;
        if (booking.IsDirectDebit && Key(booking).Length > 0 && !previous.Any(p => p.IsDirectDebit))
        {
            reason |= UnusualReason.NewDirectDebit;
        }

        var amount = -booking.Amount;
        decimal? typical = previous.Count >= MinHistory ? Median(previous.Select(p => -p.Amount)) : null;
        var isHigh = typical is { } median
            ? amount >= MinOutlierAmount && amount > median * OutlierFactor
            : amount > threshold;
        if (isHigh)
        {
            reason |= UnusualReason.UnusuallyHigh;
        }

        return reason == UnusualReason.None ? null : new UnusualBooking(booking, reason, typical);
    }

    /// <summary>Bisherige Ausgaben derselben Gegenpartei; ohne Namen eine leere Liste, die nirgends mitgezählt wird.</summary>
    private static List<BookingFact> HistoryOf(BookingFact booking, Dictionary<string, List<BookingFact>> expenses)
    {
        var key = Key(booking);
        if (key.Length == 0)
        {
            return [];
        }
        if (!expenses.TryGetValue(key, out var list))
        {
            expenses[key] = list = [];
        }
        return list;
    }

    private static string Key(BookingFact booking) => CounterpartyRanking.Normalize(booking.Counterparty);

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
