using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Begründungstexte und Regel-Vorbelegung zu Kategorie-Vorschlägen aus dem Verlauf (die Domain liefert nur Zähler).</summary>
public static class SuggestionTexts
{
    /// <summary>„7 von 8 Buchungen bei dieser Gegenseite“.</summary>
    public static string Reason(CategorySuggestion suggestion) =>
        $"{suggestion.Matching} von {suggestion.Total} Buchungen {Where(suggestion)}";

    /// <summary>„Vorschlag: Lebensmittel (7 von 8 Buchungen bei dieser Gegenseite)“.</summary>
    public static string Notice(CategorySuggestion suggestion, string categoryPath) =>
        $"Vorschlag: {categoryPath} ({Reason(suggestion)})";

    /// <summary>
    /// Vorbelegung des Regel-Editors: bei einem Treffer über die IBAN die Bedingung „IBAN gleich“, sonst „Gegenseite enthält“
    /// mit dem Namen bis vor die erste Filial- oder Belegnummer (die Nummern wechseln, der Name nicht). Der Vorschlag lernt
    /// getrennt nach Vorzeichen; deshalb kommt bei einem Betrag ungleich 0 die Bedingung „Betrag ≤ 0“ (Ausgabe) bzw. „≥ 0“ (Einnahme) dazu.
    /// </summary>
    /// <param name="amount">Vorzeichenbehafteter Betrag der Buchung (Ausgaben negativ); 0 oder unbekannt: keine Betrags-Bedingung.</param>
    public static RuleTemplate RuleTemplateFor(CategorySuggestion suggestion, string counterparty, string? iban, decimal amount = 0)
    {
        var name = string.IsNullOrWhiteSpace(counterparty) ? iban ?? "" : counterparty.Trim();
        var sign = Math.Sign(amount);
        return suggestion.Source == SuggestionSource.Iban && !string.IsNullOrWhiteSpace(iban)
            ? new RuleTemplate(name, suggestion.CategoryId, iban.Trim(), RuleField.CounterpartyIban, sign)
            : new RuleTemplate(name, suggestion.CategoryId, CounterpartyRuleText(RuleSourceText(suggestion, counterparty)), AmountSign: sign);
    }

    /// <summary>Bei einem Händler hinter einem Zwischenhändler nur der Händlerteil (<c>MUSTERSHOP</c>): so trifft die Regel auch Zahlungen mit und ohne VISA/PayPal-Vorsatz.</summary>
    private static string RuleSourceText(CategorySuggestion suggestion, string counterparty) =>
        suggestion.ViaIntermediary && IntermediaryRegister.Default.TryGetMerchant(counterparty, out var merchant)
            ? merchant
            : counterparty;

    public static string CounterpartyRuleText(string counterparty)
    {
        var words = counterparty.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var name = words.TakeWhile(word => !word.Any(char.IsDigit)).ToList();
        return name.Count == 0 ? counterparty.Trim() : string.Join(' ', name);
    }

    private static string Where(CategorySuggestion suggestion) => suggestion.ViaIntermediary
        ? "bei diesem Händler"
        : suggestion.Source switch
    {
        SuggestionSource.Iban => "an diese IBAN",
        SuggestionSource.Counterparty => "bei dieser Gegenseite",
        _ => "per Regel",
    };
}
