namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Eine Buchung, wie sie an Claude geht. Tools geben nur diesen Typ zurück, nie die Rohdaten: Er hat bewusst keine Felder
/// für Notizen, ungekürzte IBAN oder Wertstellung – was hier fehlt, kann auch nicht versehentlich hinausgehen.
/// </summary>
internal sealed record MaskedTransaction(
    int Id,
    DateOnly Date,
    string Account,
    decimal Amount,
    string Category,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText,
    IReadOnlyList<string> Tags,
    string Kind,
    bool IsPending);
