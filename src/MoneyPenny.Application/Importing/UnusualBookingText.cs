using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Importing;

/// <summary>Kurzer deutscher Text zu den auffälligen Buchungen eines Imports.</summary>
public static class UnusualBookingText
{
    /// <summary>z. B. „2 neue Lastschrift-Empfänger, 1 ungewöhnlich hohe Buchung“; <c>null</c>, wenn nichts auffällt.</summary>
    public static string? Describe(IReadOnlyCollection<UnusualBooking> unusual)
    {
        var parts = new List<string>();
        if (unusual.Count(u => u.Reason.HasFlag(UnusualReason.NewDirectDebit)) is > 0 and var newCount)
        {
            parts.Add(newCount == 1 ? "1 neuer Lastschrift-Empfänger" : $"{newCount} neue Lastschrift-Empfänger");
        }
        if (unusual.Count(u => u.Reason.HasFlag(UnusualReason.UnusuallyHigh)) is > 0 and var highCount)
        {
            parts.Add(highCount == 1 ? "1 ungewöhnlich hohe Buchung" : $"{highCount} ungewöhnlich hohe Buchungen");
        }
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}
