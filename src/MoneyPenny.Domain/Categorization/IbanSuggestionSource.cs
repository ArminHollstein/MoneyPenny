using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Categorization;

/// <summary>Stufe 2: gleiche Gegen-IBAN im Verlauf.</summary>
public sealed class IbanSuggestionSource(IEnumerable<CategorizedBooking> history, CategorySuggesterOptions options,
    IntermediaryRegister intermediaries) : HistoryKeySource(history, options, intermediaries)
{
    public override SuggestionSource Source => SuggestionSource.Iban;

    protected override string KeyOf(BookingFacts booking) => IbanKey(booking.CounterpartyIban);

    /// <summary>Geprüfte IBAN in Kurzform; eine ungültige (z. B. alte Kontonummer) zählt ohne Leer- und Sonderzeichen.</summary>
    public static string IbanKey(string? iban)
    {
        if (Iban.TryNormalize(iban, out var normalized))
        {
            return normalized;
        }
        return iban is null ? "" : new string(iban.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
    }
}
