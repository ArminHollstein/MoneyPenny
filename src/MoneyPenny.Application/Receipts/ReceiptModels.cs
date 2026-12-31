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
public sealed record ProposedItem(DraftItem Draft, int? ArticleId, string ArticleName, int? CategoryId, ArticleMatch Match)
{
    /// <summary>
    /// Bei einem neuen Artikel: vorhandener Artikel beim Händler mit ähnlichem Bontext (Lesefehler, Abkürzung) – nur ein Vorschlag,
    /// der Nutzer übernimmt ihn mit einem Klick.
    /// </summary>
    public SimilarArticleSuggestion? Similar { get; init; }
}

/// <summary>Ähnlicher vorhandener Artikel; <see cref="ReceiptText"/> ist sein Bontext, dem der neue ähnelt.</summary>
public sealed record SimilarArticleSuggestion(int ArticleId, string Name, int? CategoryId, string ReceiptText);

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

/// <summary>
/// Zu welcher Buchung der Bon gehört: eine vorhandene aufteilen oder eine Vormerkung anlegen. Einen Bon ohne Buchung gibt es
/// nicht; beim Ändern eines gespeicherten Bons bleibt mit <see cref="KeepLink"/> die bisherige Buchung.
/// </summary>
public abstract record ReceiptTarget
{
    private ReceiptTarget()
    {
    }

    public sealed record LinkTransaction(int TransactionId) : ReceiptTarget;

    /// <summary>Neue Vormerkung auf diesem Konto; der nächste Bankimport bucht sie.</summary>
    public sealed record CreatePending(int AccountId) : ReceiptTarget;

    /// <summary>Nur beim Ändern: Der Bon bleibt an seiner bisherigen Buchung.</summary>
    public sealed record KeepLink : ReceiptTarget;
}

public sealed record ReceiptInput(string Merchant, DateOnly PurchaseDate, decimal Total, IReadOnlyList<ReceiptItemInput> Items, ReceiptTarget Target);

/// <summary>Kurzinfo zum Bon einer Buchung – für den Buchungseditor.</summary>
/// <summary>Bon-Position einer Aufteilungszeile: Artikelname bzw. Text des Rabatts.</summary>
public sealed record ReceiptSplitPosition(string Name, bool IsDiscount);

public sealed record ReceiptSummary(int ReceiptId, string Merchant, DateOnly PurchaseDate, decimal Total, int ItemCount);

/// <summary>Gespeicherter Bon zum Bearbeiten: Positionen als Vorschlag (alle mit ihrem Artikel), Bild, verknüpfte Buchung.</summary>
public sealed record ReceiptEditData(ReceiptProposal Proposal, PreparedImage? Image, int? TransactionId);

/// <summary>
/// Gespeicherter Bon; <see cref="TransactionId"/> ist die verknüpfte oder neu vorgemerkte Buchung. <see cref="RemovedPending"/>:
/// Der Bon wurde mit einer anderen Buchung verknüpft und die Vormerkung, an der er hing, gelöscht. <see cref="RemovedArticles"/>:
/// Namen der Artikel, die durch die Änderung auf keinem Bon mehr standen und deshalb entfernt wurden.
/// </summary>
public sealed record ReceiptSaveResult(int ReceiptId, int? TransactionId, bool RemovedPending = false,
    IReadOnlyList<string>? RemovedArticles = null);

/// <summary>Bild oder PDF, wie es beim Bon abgelegt wird.</summary>
public sealed record PreparedImage(byte[] Data, string MediaType);

/// <summary>
/// Gespeicherter Bon zum Ansehen (ohne Bearbeiten): Kopf, Positionen in Bon-Reihenfolge, das abgelegte Bild und die verknüpfte
/// Buchung (<c>null</c>, wenn der Bon nur abgelegt ist).
/// </summary>
public sealed record ReceiptView(int ReceiptId, string Merchant, DateOnly PurchaseDate, decimal Total, IReadOnlyList<ReceiptViewLine> Lines,
    PreparedImage? Image, int? TransactionId = null);

/// <summary>
/// Eine Zeile des Bons zum Ansehen: Text wie gedruckt, Artikelname (leer bei Rabatt) und Betrag wie gedruckt.
/// </summary>
public sealed record ReceiptViewLine(string Text, int? ArticleId, string ArticleName, decimal? Quantity, decimal Amount, bool IsDiscount);

/// <summary>
/// Bereitet die Datei des Bons für die Ablage vor: Fotos nach EXIF gedreht und verkleinert als JPEG, PDFs unverändert.
/// Windows-spezifisch umgesetzt, deshalb als Schnittstelle.
/// </summary>
public interface IReceiptImagePreparer
{
    Task<PreparedImage> PrepareAsync(byte[] content, CancellationToken ct = default);
}
