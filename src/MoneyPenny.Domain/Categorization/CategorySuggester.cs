using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Categorization;

/// <summary>
/// Kategorie-Vorschlag aus dem Verlauf (Chain of Responsibility): Die Quellen werden der Reihe nach gefragt, der erste
/// Vorschlag gewinnt. Regeln (Stufe 1) wertet weiterhin <see cref="CategoryRuleEngine"/> aus – sie setzen automatisch,
/// dieser Vorschlag nicht.
/// </summary>
public sealed class CategorySuggester(IEnumerable<ICategorySuggestionSource> sources)
{
    private readonly IReadOnlyList<ICategorySuggestionSource> _sources = sources.ToList();

    /// <summary>Die Stufen in der Reihenfolge, in der sie gefragt werden.</summary>
    public IReadOnlyList<SuggestionSource> Sources => _sources.Select(s => s.Source).ToList();

    /// <summary>Standardkette: erst gleiche IBAN (Stufe 2), dann gleiche bereinigte Gegenseite (Stufe 3).</summary>
    public static CategorySuggester FromHistory(IEnumerable<CategorizedBooking> history,
        CategorySuggesterOptions? options = null, IntermediaryRegister? intermediaries = null)
    {
        var bookings = history.ToList();
        options ??= CategorySuggesterOptions.Default;
        intermediaries ??= IntermediaryRegister.Default;
        return new CategorySuggester(
        [
            new IbanSuggestionSource(bookings, options, intermediaries),
            new CounterpartySuggestionSource(bookings, options, intermediaries),
        ]);
    }

    /// <summary>Vorschlag nur für Buchungen, die auch Regeln kategorisieren dürften (<see cref="CategoryRuleEngine.CanBeCategorized"/>).</summary>
    public CategorySuggestion? Suggest(Transaction transaction, DateOnly? learnBefore = null) =>
        CategoryRuleEngine.CanBeCategorized(transaction) ? Suggest(BookingFacts.From(transaction), learnBefore) : null;

    /// <summary>
    /// Vorschlag aus den rohen Feldern, z. B. für eine Zeile der Import-Vorschau. Die Zeile gilt als regulär und
    /// unkategorisiert – erkannte Umbuchungen schließt der Aufrufer wie bei den Regeln selbst aus.
    /// </summary>
    public CategorySuggestion? Suggest(BookingFacts booking, DateOnly? learnBefore = null) =>
        _sources.Select(source => source.Suggest(booking, learnBefore)).FirstOrDefault(s => s is not null);

    /// <summary>
    /// Wie <see cref="Suggest(BookingFacts, DateOnly?)"/>, aber je Schwelle ein Ergebnis (gleiche Reihenfolge) – für den
    /// Rückblick-Test. Je Schwelle gewinnt wie dort die erste Stufe mit Vorschlag.
    /// </summary>
    public IReadOnlyList<CategorySuggestion?> SuggestEach(BookingFacts booking, DateOnly? learnBefore,
        IReadOnlyList<SuggestionThreshold> thresholds)
    {
        var results = new CategorySuggestion?[thresholds.Count];
        foreach (var source in _sources)
        {
            if (results.All(r => r is not null))
            {
                break;
            }
            var suggestions = source.SuggestEach(booking, learnBefore, thresholds);
            for (var i = 0; i < results.Length; i++)
            {
                results[i] ??= suggestions[i];
            }
        }
        return results;
    }
}
