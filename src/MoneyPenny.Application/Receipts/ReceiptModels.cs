namespace MoneyPenny.Application.Receipts;

/// <summary>Woher die vorgeschlagene Kategorie einer Position stammt – für den Hinweis im Bon-Dialog.</summary>
public enum ArticleMatch
{
    /// <summary>Artikel schon bekannt (bei diesem Händler oder händlerübergreifend) – seine Kategorie gilt.</summary>
    Existing,

    /// <summary>Neuer Artikel; derselbe Text ist bei einem anderen Händler schon zugeordnet.</summary>
    SameTextOtherMerchant,

    /// <summary>Neuer Artikel; Kategorie aus den bisherigen Buchungen bei diesem Händler.</summary>
    MerchantHistory,

    /// <summary>Neuer Artikel ohne Vorschlag.</summary>
    None,
}

/// <summary>Eine erkannte Position mit Artikelzuordnung. <see cref="ArticleId"/> ist <c>null</c> für einen neuen Artikel.</summary>
public sealed record ProposedItem(DraftItem Draft, int? ArticleId, string ArticleName, int? CategoryId, ArticleMatch Match);

/// <summary>Bankbuchung, zu der der Bon passt; <see cref="SameMerchant"/>-Treffer stehen vorn.</summary>
public sealed record ReceiptTransactionCandidate(
    int TransactionId, int AccountId, string AccountName, DateOnly BookingDate, decimal Amount, string Counterparty,
    bool IsPending, bool SameMerchant)
{
    /// <summary>
    /// Deutlich vor dem Kaufdatum gebucht, aber gleicher Betrag beim selben Händler: wahrscheinlich derselbe Einkauf mit falsch
    /// erkanntem oder eingetragenem Datum. Eine Vormerkung würde ihn doppelt zählen.
    /// </summary>
    public bool IsEarlier { get; init; }
}

/// <summary>Vorschlag für den Bon-Dialog: erkannter Bon, Artikel und Kategorien je Position, passende Buchungen.</summary>
public sealed record ReceiptProposal(
    ReceiptDraft Draft,
    string MerchantKey,
    IReadOnlyList<ProposedItem> Items,
    IReadOnlyList<ReceiptTransactionCandidate> Candidates)
{
    /// <summary>Genau diese Datei wurde schon als Bon übernommen – Hinweis gegen doppelte Erfassung.</summary>
    public bool IsAlreadyImported { get; init; }
}

/// <summary>
/// Eine Position, wie der Nutzer sie bestätigt. Mit <see cref="ArticleId"/> ein vorhandener Artikel (seine Kategorie wird
/// auf <see cref="CategoryId"/> gesetzt), sonst ein neuer namens <see cref="ArticleName"/>. Ein Rabatt
/// (<see cref="IsDiscount"/>) hat keinen Artikel; Artikel, Kategorie und Menge werden dann nicht beachtet.
/// </summary>
public sealed record ReceiptItemInput(
    string Text, decimal Amount, int? ArticleId, string ArticleName, int? CategoryId, decimal? Quantity = null, decimal? UnitPrice = null,
    bool IsDiscount = false);

/// <summary>Was mit dem Bon geschieht: Buchung aufteilen, Vormerkung anlegen oder nur ablegen.</summary>
public abstract record ReceiptTarget
{
    private ReceiptTarget()
    {
    }

    public sealed record LinkTransaction(int TransactionId) : ReceiptTarget;

    /// <summary>Neue Vormerkung auf diesem Konto; der nächste Bankimport bucht sie.</summary>
    public sealed record CreatePending(int AccountId) : ReceiptTarget;

    public sealed record KeepOnly : ReceiptTarget;
}

public sealed record ReceiptInput(string Merchant, DateOnly PurchaseDate, decimal Total, IReadOnlyList<ReceiptItemInput> Items, ReceiptTarget Target);

/// <summary>Kurzinfo zum Bon einer Buchung – für den Buchungseditor.</summary>
public sealed record ReceiptSummary(int ReceiptId, string Merchant, DateOnly PurchaseDate, decimal Total, int ItemCount);

/// <summary>Gespeicherter Bon zum Bearbeiten: Positionen als Vorschlag (alle mit ihrem Artikel), Bild, verknüpfte Buchung.</summary>
public sealed record ReceiptEditData(ReceiptProposal Proposal, PreparedImage? Image, int? TransactionId);

/// <summary>
/// Gespeicherter Bon; <see cref="TransactionId"/> ist die verknüpfte oder neu vorgemerkte Buchung. <see cref="RemovedPending"/>:
/// Der Bon wurde mit einer anderen Buchung verknüpft und die Vormerkung, an der er hing, gelöscht.
/// </summary>
public sealed record ReceiptSaveResult(int ReceiptId, int? TransactionId, bool RemovedPending = false);

/// <summary>Bild oder PDF, wie es beim Bon abgelegt wird.</summary>
public sealed record PreparedImage(byte[] Data, string MediaType);

/// <summary>
/// Bereitet die Datei des Bons für die Ablage vor: Fotos nach EXIF gedreht und verkleinert als JPEG, PDFs unverändert.
/// Windows-spezifisch umgesetzt, deshalb als Schnittstelle.
/// </summary>
public interface IReceiptImagePreparer
{
    Task<PreparedImage> PrepareAsync(byte[] content, CancellationToken ct = default);
}
