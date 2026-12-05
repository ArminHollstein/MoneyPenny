namespace MoneyPenny.Domain.Categorization;

/// <summary>Was eine Stufe im Rückblick-Test vorgeschlagen hat und wie oft sie die echte Kategorie traf.</summary>
public sealed record SourceScore(SuggestionSource Source, int Suggested, int Correct, int ViaIntermediary = 0)
{
    public int Wrong => Suggested - Correct;

    /// <summary>Anteil richtiger Vorschläge (0…1); ohne Vorschlag <c>null</c>.</summary>
    public double? HitRate => Suggested == 0 ? null : (double)Correct / Suggested;
}

/// <summary>Ergebnis einer Schwellen-Kombination über alle geprüften Buchungen.</summary>
public sealed record ThresholdScore(SuggestionThreshold Threshold, int Checked, IReadOnlyList<SourceScore> Sources)
{
    public int Suggested => Sources.Sum(s => s.Suggested);
    public int Correct => Sources.Sum(s => s.Correct);
    public int Wrong => Suggested - Correct;

    /// <summary>Geprüfte Buchungen ohne Vorschlag.</summary>
    public int Open => Checked - Suggested;

    /// <summary>Anteil richtiger Vorschläge (0…1); ohne Vorschlag <c>null</c>.</summary>
    public double? HitRate => Suggested == 0 ? null : (double)Correct / Suggested;

    /// <summary>Anteil der geprüften Buchungen mit Vorschlag (0…1); ohne Buchungen <c>null</c>.</summary>
    public double? Coverage => Checked == 0 ? null : (double)Suggested / Checked;
}

/// <summary>
/// Ergebnis des Rückblick-Tests. <see cref="WithoutStatement"/> zählt die geprüften Buchungen, zu denen keine Stufe etwas
/// sagen kann (Zwischenhändler ohne Händler in der Gegenseite, Betrag 0) – sie stecken in <see cref="ThresholdScore.Open"/> jeder Kombination.
/// </summary>
public sealed record SuggestionEvaluation(TimeSpan HalfLife, int Checked, int WithoutStatement, IReadOnlyList<ThresholdScore> Scores);

/// <summary>
/// Rückblick-Test des <see cref="CategorySuggester"/>: Für jede kategorisierte Buchung der Lernbasis wird der Vorschlag nur
/// aus den Buchungen mit früherem Datum ermittelt und mit der echten Kategorie verglichen – je Schwellen-Kombination.
/// Ein Suggester für alle Kombinationen: Die gewichteten Stimmen je Buchung und Stufe entstehen einmal, nur die
/// Entscheidung läuft je Schwelle. Aufwand je Buchung: die früheren Buchungen mit gleichem Schlüssel.
/// </summary>
public static class CategorySuggestionEvaluator
{
    public static IReadOnlyList<int> DefaultMinCounts { get; } = [2, 3, 5];

    public static IReadOnlyList<double> DefaultMinShares { get; } = [0.6, 0.7, 0.8, 0.9];

    /// <summary>Alle Kombinationen aus <paramref name="minCounts"/> und <paramref name="minShares"/>, aufsteigend und ohne Doppelte.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Ein Wert ist als Schwelle ungültig.</exception>
    public static IReadOnlyList<SuggestionThreshold> Grid(IEnumerable<int> minCounts, IEnumerable<double> minShares)
    {
        var shares = minShares.Distinct().Order().ToList();
        return minCounts.Distinct().Order().SelectMany(count => shares.Select(share => new SuggestionThreshold(count, share))).ToList();
    }

    /// <summary>Standardraster aus <see cref="DefaultMinCounts"/> und <see cref="DefaultMinShares"/>.</summary>
    public static IReadOnlyList<SuggestionThreshold> DefaultGrid => Grid(DefaultMinCounts, DefaultMinShares);

    /// <exception cref="ArgumentOutOfRangeException">Die Halbwertszeit ist nicht positiv.</exception>
    public static SuggestionEvaluation Evaluate(IEnumerable<CategorizedBooking> learningBase,
        IEnumerable<SuggestionThreshold>? thresholds = null, TimeSpan? halfLife = null, IntermediaryRegister? intermediaries = null)
    {
        var bookings = learningBase.ToList();
        var grid = (thresholds ?? DefaultGrid).ToList();
        var options = new CategorySuggesterOptions { HalfLife = halfLife ?? CategorySuggesterOptions.Default.HalfLife };
        intermediaries ??= IntermediaryRegister.Default;

        var suggester = CategorySuggester.FromHistory(bookings, options, intermediaries);
        var tallies = grid.Select(_ => new StageTally(suggester.Sources)).ToList();
        foreach (var booking in bookings)
        {
            var suggestions = suggester.SuggestEach(booking.Facts, learnBefore: booking.Date, grid);
            for (var i = 0; i < grid.Count; i++)
            {
                tallies[i].Add(suggestions[i], booking.CategoryId);
            }
        }

        var scores = grid.Select((threshold, i) => new ThresholdScore(threshold, bookings.Count, tallies[i].Scores())).ToList();
        var withoutStatement = bookings.Count(b => b.Amount == 0 || HasNoMerchant(b.Facts, intermediaries));
        return new SuggestionEvaluation(options.HalfLife, bookings.Count, withoutStatement, scores);
    }

    private static bool HasNoMerchant(BookingFacts booking, IntermediaryRegister intermediaries) =>
        intermediaries.IsIntermediary(booking) && !intermediaries.TryGetMerchant(booking.Counterparty, out _);

    /// <summary>Zähler je Stufe für eine Schwellen-Kombination.</summary>
    private sealed class StageTally(IReadOnlyList<SuggestionSource> stages)
    {
        private readonly Dictionary<SuggestionSource, int> _suggested = stages.ToDictionary(s => s, _ => 0);
        private readonly Dictionary<SuggestionSource, int> _correct = stages.ToDictionary(s => s, _ => 0);
        private readonly Dictionary<SuggestionSource, int> _viaIntermediary = stages.ToDictionary(s => s, _ => 0);

        public void Add(CategorySuggestion? suggestion, int actualCategoryId)
        {
            if (suggestion is null)
            {
                return;
            }
            _suggested[suggestion.Source]++;
            if (suggestion.ViaIntermediary)
            {
                _viaIntermediary[suggestion.Source]++;
            }
            if (suggestion.CategoryId == actualCategoryId)
            {
                _correct[suggestion.Source]++;
            }
        }

        public IReadOnlyList<SourceScore> Scores() => stages.Select(s => new SourceScore(s, _suggested[s], _correct[s], _viaIntermediary[s])).ToList();
    }
}
