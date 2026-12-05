namespace MoneyPenny.Domain.Categorization;

/// <summary>Woher ein Kategorie-Vorschlag stammt – in der Reihenfolge, in der die Stufen gefragt werden.</summary>
public enum SuggestionSource
{
    /// <summary>Kategorisierungsregel (Stufe 1, <see cref="Rules.CategoryRuleEngine"/>).</summary>
    Rule,

    /// <summary>Gleiche Gegen-IBAN im Verlauf (Stufe 2).</summary>
    Iban,

    /// <summary>Gleiche bereinigte Gegenseite im Verlauf (Stufe 3, <see cref="CounterpartyKey"/>).</summary>
    Counterparty,
}

/// <summary>
/// Vorgeschlagene Kategorie: <paramref name="Matching"/> von <paramref name="Total"/> Buchungen mit demselben
/// <paramref name="Key"/> (IBAN bzw. bereinigte Gegenseite) und demselben Vorzeichen hatten sie. Echte Zähler, keine
/// Gewichte – den Begründungstext baut die Oberfläche daraus. <paramref name="ViaIntermediary"/>: der Schlüssel ist der
/// Händler hinter einem Zwischenhändler (PayPal …), nicht die Gegenseite selbst.
/// </summary>
public sealed record CategorySuggestion(int CategoryId, SuggestionSource Source, int Matching, int Total, string? Key,
    bool ViaIntermediary = false);
