namespace MoneyPenny.Domain.Categorization;

/// <summary>Eine Stufe des Kategorie-Vorschlags (Strategy); eine neue Stufe ist eine neue Quelle.</summary>
public interface ICategorySuggestionSource
{
    SuggestionSource Source { get; }

    /// <summary>
    /// Vorschlag für eine reguläre, unkategorisierte Buchung oder <c>null</c>. Mit <paramref name="learnBefore"/> lernen nur
    /// Buchungen mit früherem Datum mit (Rückblick-Test); ohne zählt der ganze Verlauf.
    /// </summary>
    CategorySuggestion? Suggest(BookingFacts booking, DateOnly? learnBefore = null);

    /// <summary>
    /// Wie <see cref="Suggest"/>, aber je Schwelle ein Ergebnis (gleiche Reihenfolge) aus einem einzigen Durchgang – für den
    /// Rückblick-Test mit mehreren Kombinationen. Die Halbwertszeit kommt aus den Optionen der Quelle.
    /// </summary>
    IReadOnlyList<CategorySuggestion?> SuggestEach(BookingFacts booking, DateOnly? learnBefore,
        IReadOnlyList<SuggestionThreshold> thresholds);
}
