using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments.Documents;

public sealed record DocumentFile(string FileName, byte[] Content);

public enum DocumentEntryStatus
{
    New,

    /// <summary>Diese Transaktion ist im Depot schon erfasst (gleiche Art, Wertpapier, Tag und Stückzahl bzw. Betrag).</summary>
    Duplicate,
}

/// <summary>
/// Transaktion aus einem Beleg in der Vorschau. <see cref="SecurityId"/> fehlt, wenn das Wertpapier beim Import
/// angelegt wird; <see cref="CashMatch"/> ist eine schon vorhandene Bankbuchung, die verknüpft statt neu angelegt wird.
/// </summary>
public sealed record TransactionPreview(
    int Key,
    string FileName,
    DocumentTransaction Data,
    DocumentEntryStatus Status,
    int? SecurityId,
    SecurityClassification? NewSecurity,
    CashBookingCandidate? CashMatch,
    decimal? CashAmount)
{
    public bool CanImport => Status == DocumentEntryStatus.New;
}

/// <summary>Position laut Depotauszug im Vergleich mit dem Bestand in MoneyPenny zum selben Stichtag.</summary>
public sealed record HoldingPreview(string FileName, DateOnly Date, DocumentHolding Data, int? SecurityId, decimal BookedQuantity)
{
    private const decimal Tolerance = 0.000001m;

    public decimal Difference => Data.Quantity - BookedQuantity;
    public bool Matches => Math.Abs(Difference) < Tolerance;
    public bool CanImportPrice => SecurityId is not null && Data.Price is > 0;
}

public sealed record DocumentSummary(string FileName, SecurityDocumentKind Kind, string Title, DateOnly? Date, IReadOnlyList<string> Warnings);

public sealed record DocumentImportPreview(
    int DepotId,
    IReadOnlyList<DocumentSummary> Documents,
    IReadOnlyList<TransactionPreview> Transactions,
    IReadOnlyList<HoldingPreview> Holdings);

public sealed record DocumentImportResult(int Imported, int Linked, int SecuritiesCreated, int PricesSaved, IReadOnlyList<string> Errors);
