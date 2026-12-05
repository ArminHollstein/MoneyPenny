using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Counterparties;

/// <summary>Website eines Empfängers (z. B. Händlerkonto mit den letzten Bestellungen). Schlüssel ist der normalisierte Empfängername.</summary>
public class CounterpartyLink : Entity
{
    public string Key { get; set; } = "";
    public string Url { get; set; } = "";
}
