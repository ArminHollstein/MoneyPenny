namespace MoneyPenny.Domain.Categorization;

/// <summary>
/// Abstimmung der Buchungen mit gleichem Schlüssel: Die Kategorie mit dem größten gewichteten Anteil gewinnt, wenn sie
/// <see cref="SuggestionThreshold.MinShare"/> erreicht und mindestens <see cref="SuggestionThreshold.MinCount"/>
/// echte Buchungen hat.
/// </summary>
internal readonly record struct CategoryVote(int CategoryId, int Matching, int Total)
{
    /// <summary>Rundungsspielraum, damit z. B. 4 von 5 genau 0,8 erreicht.</summary>
    private const double ShareTolerance = 1e-9;

    /// <summary>Stimmen einer Kategorie; hängt nur von der Halbwertszeit ab, nicht von den Schwellen.</summary>
    internal readonly record struct Tally(int CategoryId, int Count, double Weight, DateOnly LastDate);

    /// <param name="tallies">Absteigend nach Gewicht, wie von <see cref="Tallies"/> geliefert.</param>
    public static CategoryVote? Decide(IReadOnlyList<Tally> tallies, int total, SuggestionThreshold threshold)
    {
        if (tallies.Count == 0)
        {
            return null;
        }

        var best = tallies[0];
        var share = best.Weight / tallies.Sum(t => t.Weight);
        return best.Count >= threshold.MinCount && share + ShareTolerance >= threshold.MinShare
            ? new CategoryVote(best.CategoryId, best.Count, total)
            : null;
    }

    /// <summary>
    /// Gewicht nach Halbwertszeit, gemessen am Datum der zu prüfenden Buchung. Spätere Buchungen (z. B. beim Import eines
    /// älteren Auszugs) zählen voll – sie zeigen, wie der Nutzer heute sortiert.
    /// </summary>
    internal static double WeightOf(DateOnly date, DateOnly referenceDate, TimeSpan halfLife)
    {
        var ageInDays = Math.Max(0, referenceDate.DayNumber - date.DayNumber);
        return Math.Pow(0.5, ageInDays / halfLife.TotalDays);
    }

    public static List<Tally> Tallies(IEnumerable<CategorizedBooking> bookings, DateOnly referenceDate, TimeSpan halfLife) =>
        bookings.GroupBy(b => b.CategoryId)
            .Select(g => new Tally(g.Key, g.Count(), g.Sum(b => WeightOf(b.Date, referenceDate, halfLife)), g.Max(b => b.Date)))
            .OrderByDescending(t => t.Weight)
            .ThenByDescending(t => t.Count)
            .ThenByDescending(t => t.LastDate)
            .ThenBy(t => t.CategoryId)
            .ToList();
}
