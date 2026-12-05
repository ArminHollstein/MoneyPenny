namespace MoneyPenny.Domain.Categorization;

/// <summary>
/// Vorschlag aus den Buchungen im Verlauf mit gleichem Schlüssel und gleichem Vorzeichen (Template Method): Unterklassen
/// bestimmen nur den Schlüssel. Zwischenhändler zählen über den Händler in der Gegenseite, sofern die Stufe ihn nutzt (<see cref="MerchantKeyOf"/>); Buchungen ohne Schlüssel oder Betrag sagen nichts aus.
/// </summary>
public abstract class HistoryKeySource : ICategorySuggestionSource
{
    private readonly IReadOnlyList<CategorizedBooking> _history;
    private readonly CategorySuggesterOptions _options;
    private readonly IntermediaryRegister _intermediaries;
    private Dictionary<(string Key, int Sign), List<CategorizedBooking>>? _index;

    protected HistoryKeySource(IEnumerable<CategorizedBooking> history, CategorySuggesterOptions options,
        IntermediaryRegister intermediaries)
    {
        _history = history.ToList();
        _options = options;
        _intermediaries = intermediaries;
    }

    public abstract SuggestionSource Source { get; }

    /// <summary>Vergleichsschlüssel der Buchung; leer = keine Aussage.</summary>
    protected abstract string KeyOf(BookingFacts booking);

    /// <summary>
    /// Schlüssel aus dem Händler hinter einem Zwischenhändler; leer (Standard) = die Stufe nutzt Händler nicht, Buchungen
    /// über Zwischenhändler sagen dann nichts aus (z. B. die IBAN gehört dem Zwischenhändler).
    /// </summary>
    protected virtual string MerchantKeyOf(string merchant) => "";

    public CategorySuggestion? Suggest(BookingFacts booking, DateOnly? learnBefore = null) =>
        SuggestEach(booking, learnBefore, [_options.Threshold])[0];

    public IReadOnlyList<CategorySuggestion?> SuggestEach(BookingFacts booking, DateOnly? learnBefore,
        IReadOnlyList<SuggestionThreshold> thresholds)
    {
        if (SameKeyBefore(booking, learnBefore) is not { } found)
        {
            return new CategorySuggestion?[thresholds.Count];
        }

        var (key, candidates) = found;
        var viaIntermediary = _intermediaries.IsIntermediary(booking);
        var tallies = CategoryVote.Tallies(candidates, booking.Date, _options.HalfLife);
        return thresholds
            .Select(threshold => CategoryVote.Decide(tallies, candidates.Count, threshold) is { } vote
                ? new CategorySuggestion(vote.CategoryId, Source, vote.Matching, vote.Total, key, viaIntermediary)
                : null)
            .ToList();
    }

    /// <summary>Schlüssel der Buchung und die lernbaren Buchungen mit gleichem Schlüssel und Vorzeichen; <c>null</c> = keine Aussage.</summary>
    private (string Key, IReadOnlyCollection<CategorizedBooking> Candidates)? SameKeyBefore(BookingFacts booking, DateOnly? learnBefore)
    {
        var key = LearnKeyOf(booking);
        return key.Length > 0 && Index.TryGetValue((key, booking.Sign), out var sameKey)
            ? (key, LearnableBefore(sameKey, learnBefore))
            : null;
    }

    /// <summary>Schlüssel zum Lernen und Vergleichen; leer = keine Aussage (Betrag 0, Zwischenhändler ohne nutzbaren Händler).</summary>
    private string LearnKeyOf(BookingFacts booking)
    {
        if (booking.Sign == 0)
        {
            return "";
        }
        if (!_intermediaries.IsIntermediary(booking))
        {
            return KeyOf(booking);
        }
        return _intermediaries.TryGetMerchant(booking.Counterparty, out var merchant) ? MerchantKeyOf(merchant) : "";
    }

    private Dictionary<(string Key, int Sign), List<CategorizedBooking>> Index => _index ??= BuildIndex();

    private Dictionary<(string Key, int Sign), List<CategorizedBooking>> BuildIndex() =>
        _history.Select(b => (Booking: b, Key: LearnKeyOf(b.Facts), Sign: b.Facts.Sign))
            .GroupBy(x => (x.Key, x.Sign), x => x.Booking)
            .Where(g => g.Key.Key.Length > 0)
            .ToDictionary(g => g.Key, g => g.OrderBy(b => b.Date).ToList());

    private static IReadOnlyCollection<CategorizedBooking> LearnableBefore(List<CategorizedBooking> byDate, DateOnly? learnBefore) =>
        learnBefore is { } cutoff ? byDate.TakeWhile(b => b.Date < cutoff).ToList() : byDate;
}
