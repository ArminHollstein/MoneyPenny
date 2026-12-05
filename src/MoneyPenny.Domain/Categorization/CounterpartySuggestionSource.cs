namespace MoneyPenny.Domain.Categorization;

/// <summary>Stufe 3: gleiche bereinigte Gegenseite (<see cref="CounterpartyKey"/>) im Verlauf.</summary>
public sealed class CounterpartySuggestionSource(IEnumerable<CategorizedBooking> history, CategorySuggesterOptions options,
    IntermediaryRegister intermediaries) : HistoryKeySource(history, options, intermediaries)
{
    public override SuggestionSource Source => SuggestionSource.Counterparty;

    protected override string KeyOf(BookingFacts booking) => CounterpartyKey.Normalize(booking.Counterparty);

    protected override string MerchantKeyOf(string merchant) => CounterpartyKey.Normalize(merchant);
}
