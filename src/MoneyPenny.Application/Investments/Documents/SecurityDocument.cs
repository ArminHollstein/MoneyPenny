using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments.Documents;

public enum SecurityDocumentKind
{
    Buy,
    Sell,
    Dividend,
    AdvanceLumpSum,
    DeliveryIn,
    DeliveryOut,
    DepotStatement,

    /// <summary>Erkannt, enthält aber nichts zu buchen (z. B. Kostenaufstellung).</summary>
    Informational,
    Unknown,
}

/// <param name="Details">Zusatzzeile der Bezeichnung ("Registered Shares USD (Acc) oN") – für die Einordnung neuer Wertpapiere.</param>
public sealed record DocumentSecurity(string Isin, string? Wkn, string Name, string? Details = null);

/// <summary>
/// Eine Transaktion laut Beleg. <see cref="CashAmount"/> ist der Endbetrag mit Vorzeichen (negativ = zu Lasten),
/// soweit der Beleg ihn nennt – er dient zur Plausibilitätsprüfung und zum Abgleich mit dem Kontoauszug.
/// </summary>
public sealed record DocumentTransaction(
    SecurityTransactionType Type,
    DocumentSecurity Security,
    DateOnly Date,
    decimal Quantity,
    decimal Price,
    decimal Amount,
    decimal Fees,
    decimal Taxes,
    decimal? ExemptionUsed,
    decimal? CashAmount,
    DateOnly? ValueDate,
    string? OrderNumber,
    bool IsSavingsPlan);

/// <summary>Bestand laut Depotauszug; <see cref="Price"/> in Euro.</summary>
public sealed record DocumentHolding(DocumentSecurity Security, decimal Quantity, decimal? Price, decimal? MarketValue);

/// <summary>Ausgelesener Beleg. <see cref="Warnings"/> nennt alles, was nicht eindeutig oder nicht vollständig lesbar war.</summary>
public sealed record SecurityDocument(
    SecurityDocumentKind Kind,
    string Title,
    DateOnly? Date,
    string? DepotNumber,
    IReadOnlyList<DocumentTransaction> Transactions,
    IReadOnlyList<DocumentHolding> Holdings,
    IReadOnlyList<string> Warnings)
{
    public static SecurityDocument Unrecognized(string reason) =>
        new(SecurityDocumentKind.Unknown, "Nicht erkannt", null, null, [], [], [reason]);
}

/// <summary>Liest einen Bankbeleg (z. B. PDF-Abrechnung) aus.</summary>
public interface ISecurityDocumentReader
{
    SecurityDocument Read(byte[] content);
}
