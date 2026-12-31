using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

public enum ImportRowStatus
{
    New,
    Duplicate,
    PossibleDuplicate,
    Invalid,

    /// <summary>Gehört zu einer Depot-Transaktion, deren Buchung schon existiert – sie wird um die Bankdaten ergänzt.</summary>
    DepotBooking,

    /// <summary>
    /// Gehört zu einer schon erfassten Umbuchung ohne Bankdaten (von Hand angelegt oder als Gegenbuchung) – deren Buchung
    /// übernimmt Datum, Texte und Fingerabdruck der Bank, die Verknüpfung bleibt.
    /// </summary>
    TransferSide,
}

public sealed record TransferSuggestion(int TransactionId, int AccountId, string AccountName, DateOnly BookingDate);

/// <summary>
/// Die Zeile nennt per IBAN ein anderes eigenes Konto, dort fehlt aber die Gegenbuchung – sie wird beim Import angelegt
/// (z. B. Sparbrief oder Festgeld ohne eigenen Kontoauszug).
/// </summary>
public sealed record CounterpartSuggestion(int AccountId, string AccountName);

/// <summary>
/// Vormerkung, die diese Zeile bucht. <see cref="Deviation"/> = Bankbetrag minus vorgemerkter Betrag (0 bei genauem Betrag).
/// <see cref="IsLate"/>: Die Bank bucht erst nach dem üblichen Datumsfenster – nur vermutlich dieselbe Zahlung, der Nutzer bestätigt.
/// </summary>
public sealed record PendingSuggestion(int TransactionId, DateOnly BookingDate, decimal Amount, string Counterparty, decimal Deviation,
    bool IsLate = false);

public sealed record ImportPreviewRow(
    int Index,
    int LineNumber,
    ImportRowStatus Status,
    string? Error,
    DateOnly BookingDate,
    DateOnly? ValueDate,
    decimal Amount,
    string Counterparty,
    string Purpose,
    string? BookingText,
    string? CounterpartyIban,
    decimal? Balance,
    string Hash,
    int? SuggestedCategoryId,
    string? RuleName,
    TransferSuggestion? Transfer,
    string? Notes = null)
{
    /// <summary>Fingerabdruck nach dem früheren Verfahren, um ältere Importe als Dubletten zu erkennen.</summary>
    public string? LegacyHash { get; init; }

    /// <summary>Vorhandene Buchung einer Depot-Transaktion, die diese Zeile ergänzt (bei <see cref="ImportRowStatus.DepotBooking"/>).</summary>
    public int? DepotBookingId { get; init; }

    /// <summary>Vorhandene Umbuchungsseite ohne Bankdaten, die diese Zeile ergänzt (bei <see cref="ImportRowStatus.TransferSide"/>).</summary>
    public int? TransferSideId { get; init; }

    /// <summary>
    /// Vorschlag aus dem Verlauf (Quelle, Zähler), wenn <see cref="SuggestedCategoryId"/> nicht von einer Regel stammt.
    /// Bei einer Regel (<see cref="RuleName"/>) ist er <c>null</c>.
    /// </summary>
    public CategorySuggestion? HistorySuggestion { get; init; }

    /// <summary>Vorhandene Vormerkung, die diese Zeile bucht, statt eine neue Buchung anzulegen (abwählbar).</summary>
    public PendingSuggestion? Pending { get; init; }

    /// <summary>Gegenbuchung, die auf einem anderen eigenen Konto angelegt wird – nur ohne <see cref="Transfer"/>.</summary>
    public CounterpartSuggestion? Counterpart { get; init; }

    public bool CanImport => Status is ImportRowStatus.New or ImportRowStatus.PossibleDuplicate or ImportRowStatus.DepotBooking
        or ImportRowStatus.TransferSide;

    /// <summary>Standardauswahl in der Vorschau: eindeutig neue Buchungen und Ergänzungen von Depot-Buchungen.</summary>
    public bool SelectedByDefault => Status is ImportRowStatus.New or ImportRowStatus.DepotBooking or ImportRowStatus.TransferSide;
}

/// <summary>
/// Die für die Vorschau verwendete Spaltenzuordnung samt Kopfzeile und erster Datenzeile (als Beispielwerte).
/// <see cref="IsConfirmed"/>: genau diese Zuordnung wurde für diese Kopfzeile schon einmal bestätigt.
/// </summary>
public sealed record ImportMapping(
    IReadOnlyList<string> Header,
    IReadOnlyList<string> SampleValues,
    CsvColumns Columns,
    AmountMode AmountMode,
    bool IsConfirmed)
{
    /// <summary>
    /// Kopfzeile zur Anzeige, mit gemerkten Umlaut-Korrekturen. <see cref="Header"/> bleibt unverändert,
    /// damit bestätigte Zuordnungen auch nach neuen Korrekturen wiedererkannt werden.
    /// </summary>
    public IReadOnlyList<string> DisplayHeader { get; init; } = Header;
}

public sealed record ImportPreview(
    string FileName,
    int AccountId,
    int? ProfileId,
    string EncodingName,
    IReadOnlyList<ImportPreviewRow> Rows,
    DatedBalance? ClosingBalance,
    DatedBalance? OpeningBalance,
    bool AccountIsEmpty,
    ImportMapping? Mapping,
    bool HasDamagedCharacters = false)
{
    /// <summary>Weitere Konten im selben PDF-Auszug (Sparkonten), die mit dieser Vorschau nicht importiert werden.</summary>
    public IReadOnlyList<string> OtherIbansInFile { get; init; } = [];

    /// <summary>Nach Anwendung der gemerkten Korrekturen noch beschädigte Wörter, mit Vorschlägen.</summary>
    public IReadOnlyList<DamagedWord> DamagedWords { get; init; } = [];

    /// <summary>Bisheriger Anfang des Kontos (Saldo zu Beginn des Anfangsdatums).</summary>
    public DatedBalance AccountOpening { get; init; }

    /// <summary>Saldo laut Datei am Tag vor dem bisherigen Anfangsdatum – zum Prüfen, ob die Datei nahtlos anschließt.</summary>
    public decimal? FileBalanceBeforeAccountOpening { get; init; }

    /// <summary>Die Datei reicht vor den bisherigen Anfang eines Kontos mit Buchungen zurück – der Anfang kann vorgezogen werden.</summary>
    public bool StartsBeforeAccountOpening => !AccountIsEmpty && OpeningBalance is { } o && o.Date < AccountOpening.Date;

    /// <summary>Anfangssaldo und -datum der Datei übernehmen: bei leerem Konto oder wenn die Datei weiter zurückreicht.</summary>
    public bool CanApplyOpening => OpeningBalance is not null && (AccountIsEmpty || StartsBeforeAccountOpening);

    public int Count(ImportRowStatus status) => Rows.Count(r => r.Status == status);
}

/// <summary>
/// Entscheidung des Nutzers zu einer Zeile der Vorschau. <paramref name="BookPending"/>: eine vorgeschlagene Vormerkung
/// buchen (dann gilt deren Kategorie, <paramref name="CategoryId"/> wird nicht verwendet) – sonst wird die Zeile eine neue Buchung.
/// </summary>
public sealed record ImportDecision(int RowIndex, int? CategoryId, bool LinkTransfer, bool BookPending = true);

/// <param name="UnusualAmountThreshold">Ausgaben ohne ausreichende Historie gelten ab diesem Betrag als ungewöhnlich hoch.</param>
public sealed record ImportOptions(bool CreateCheckpoint, bool ApplyOpeningBalance,
    decimal UnusualAmountThreshold = Domain.Reporting.UnusualBookingDetector.DefaultThresholdWithoutHistory);

public sealed record ImportResult(int BatchId, int Imported, int TransfersLinked, Domain.Banking.ReconciliationResult? Reconciliation)
{
    /// <summary>Angelegte bzw. um Bankdaten ergänzte Buchungen – für „Anzeigen“ in der Meldung.</summary>
    public IReadOnlyList<int> TransactionIds { get; init; } = [];

    /// <summary>Davon Vormerkungen, die mit den Bankdaten gebucht wurden (in <see cref="Imported"/> enthalten).</summary>
    public int PendingBooked { get; init; }

    /// <summary>Mögliche Ursachen, falls der Saldo nach dem Import nicht mit der Datei übereinstimmt.</summary>
    public IReadOnlyList<ReconciliationHint> Hints { get; init; } = [];

    /// <summary>Neu importierte Buchungen, die auffallen: erste Lastschrift einer Gegenpartei oder ungewöhnlich hoher Betrag.</summary>
    public IReadOnlyList<Domain.Reporting.UnusualBooking> Unusual { get; init; } = [];

    /// <summary>Auf anderen eigenen Konten angelegte Gegenbuchungen (Umbuchung per IBAN erkannt), in <see cref="TransfersLinked"/> enthalten.</summary>
    public int CounterpartsCreated { get; init; }

    /// <summary>Namen der Konten, auf denen Gegenbuchungen angelegt wurden.</summary>
    public IReadOnlyList<string> CounterpartAccounts { get; init; } = [];

    /// <summary>Vorhandene Umbuchungsseiten, die die Bankdaten übernommen haben (in <see cref="Imported"/> enthalten).</summary>
    public int TransferSidesCompleted { get; init; }
}

/// <summary>Ergebnis von „Import rückgängig“: entfernte Buchungen und wieder zu Vormerkungen gewordene.</summary>
/// <summary>
/// Ergebnis von „Import rückgängig“: entfernte Buchungen, wiederhergestellte Vormerkungen und Buchungen mit Kassenbon, die zur
/// Vormerkung wurden (<see cref="ReceiptsKept"/>), damit der Bon nicht ohne Buchung zurückbleibt.
/// </summary>
public sealed record ImportUndoResult(int Removed, int PendingRestored, int ReceiptsKept = 0);

/// <summary>Automatisch erkanntes Profil und Konto zu einer Datei.</summary>
public sealed record ImportDetection(ImportProfile? Profile, int? AccountId, string? Iban)
{
    /// <summary>Die Datei ist ein PDF-Kontoauszug – sie braucht kein Importprofil.</summary>
    public bool IsPdfStatement { get; init; }
}
