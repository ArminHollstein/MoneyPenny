using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Importing;

namespace MoneyPenny.App.ViewModels;

public sealed record ImportedUntilRow(string AccountName, DateOnly Date)
{
    public string DateText => Date.ToString("dd.MM.yyyy");
}

/// <summary>Eine Zeile der Importvorschau mit den Entscheidungen des Nutzers (übernehmen, Kategorie, Umbuchung).</summary>
public sealed partial class ImportRowViewModel : ObservableObject
{
    private readonly Action _selectionChanged;

    public ImportRowViewModel(ImportPreviewRow row, CategoryOption category, Action selectionChanged)
    {
        Row = row;
        _selectionChanged = selectionChanged;
        IsSelected = row.SelectedByDefault;
        SelectedCategory = category;
        LinkTransfer = row.Transfer is not null || row.Counterpart is not null;
        BookPending = row.Pending is { IsLate: false };
    }

    public ImportPreviewRow Row { get; }
    public bool CanImport => Row.CanImport;
    public bool HasTransfer => Row.Transfer is not null || Row.Counterpart is not null;
    public bool HasPending => Row.Pending is not null;

    public string StatusText => Row.Status switch
    {
        ImportRowStatus.New when BookPending => "Bucht Vormerkung",
        ImportRowStatus.New => "Neu",
        ImportRowStatus.Duplicate => "Schon importiert",
        ImportRowStatus.PossibleDuplicate => "Mögliche Dublette",
        ImportRowStatus.DepotBooking => "Ergänzt Depot-Buchung",
        ImportRowStatus.TransferSide => "Ergänzt Umbuchung",
        _ => $"Fehler (Zeile {Row.LineNumber})",
    };

    public string? Hint => Row.Status switch
    {
        ImportRowStatus.Invalid => Row.Error,
        ImportRowStatus.PossibleDuplicate => "Eine Buchung mit gleichem Datum und Betrag existiert bereits – von Hand erfasst oder aus einer anderen Datei (z. B. CSV statt PDF). Nur auswählen, wenn sie wirklich fehlt.",
        ImportRowStatus.DepotBooking => "Gehört zu einer schon erfassten Depot-Transaktion – deren Buchung übernimmt Datum und Texte der Bank, statt doppelt angelegt zu werden.",
        ImportRowStatus.TransferSide => "Gehört zu einer schon erfassten Umbuchung (von Hand angelegt oder als Gegenbuchung) – sie übernimmt Datum und Texte der Bank, statt doppelt angelegt zu werden. Die Verknüpfung bleibt.",
        ImportRowStatus.New when BookPending => PendingHint,
        ImportRowStatus.New when Row.Pending is { IsLate: true } => LatePendingHint,
        _ => Row.RuleName is { } rule ? $"Kategorie per Regel „{rule}“" : HistoryHint,
    };

    private string PendingHint => (Row.Pending, LinkTransfer) switch
    {
        (_, true) => "Die Vormerkung wird gebucht und zur Umbuchung – ihre Kategorie entfällt, Notiz und Tags bleiben.",
        ({ Deviation: not 0 } p, _) => $"Betrag weicht um {MoneyFormat.Format(p.Deviation, signed: true)} von der Vormerkung ab – bei einer Aufteilung kommt die Differenz in eine eigene Zeile ohne Kategorie.",
        _ => "Kategorie, Aufteilung, Notiz und Tags der Vormerkung bleiben erhalten.",
    };

    private string LatePendingHint =>
        $"Gleicher Betrag und gleiche Gegenseite, aber {DaysAfterPending} Tage nach der Vormerkung – Haken setzen, wenn es dieselbe Zahlung ist.";

    private int DaysAfterPending => Row.Pending is { } p ? Row.BookingDate.DayNumber - p.BookingDate.DayNumber : 0;

    /// <summary>Kategorie ist nur ein Vorschlag aus dem Verlauf (keine Regel) – der Nutzer prüft sie vor dem Übernehmen.</summary>
    public bool IsHistorySuggestion => Row.HistorySuggestion is not null;

    private string? HistoryHint => Row.HistorySuggestion is { } suggestion ? $"Vorschlag aus Verlauf: {SuggestionTexts.Reason(suggestion)}" : null;

    public bool HasAmount => Row.Status != ImportRowStatus.Invalid;

    public string DateText => Row.Status == ImportRowStatus.Invalid ? "–" : Row.BookingDate.ToString("dd.MM.yyyy");

    public string? TransferText => (Row.Transfer, Row.Counterpart) switch
    {
        ({ } t, _) => $"Umbuchung mit {t.AccountName} ({t.BookingDate:dd.MM.})",
        (null, { } c) => $"Umbuchung {(Row.Amount < 0 ? "an" : "von")} {c.AccountName}, Gegenbuchung wird angelegt",
        _ => null,
    };

    public string TransferToolTip => Row.Counterpart is { } counterpart && Row.Transfer is null
        ? $"Die IBAN von „{counterpart.AccountName}“ steht in der Buchung, dort fehlt aber die Gegenbuchung. Mit Haken wird sie angelegt und beide " +
          "werden als Umbuchung verknüpft – sie zählen weder als Einnahme noch als Ausgabe. „Rückgängig“ entfernt sie wieder."
        : "Die Gegenbuchung existiert schon auf dem anderen eigenen Konto. Mit Haken werden beide als Umbuchung verknüpft und zählen weder als Einnahme noch als Ausgabe.";

    public string? PendingText => Row.Pending switch
    {
        { IsLate: true } p => $"Bucht vermutlich Vormerkung „{p.Counterparty}“ vom {p.BookingDate:dd.MM.} ({MoneyFormat.Format(p.Amount, signed: true)}, {DaysAfterPending} Tage später)",
        { } p => $"Bucht Vormerkung „{p.Counterparty}“ vom {p.BookingDate:dd.MM.} ({MoneyFormat.Format(p.Amount, signed: true)})",
        _ => null,
    };

    public string PendingToolTip => Row.Pending is { IsLate: true }
        ? "Die Bank hat erst nach dem üblichen Zeitraum gebucht – deshalb ohne Haken. Mit Haken wird die Vormerkung gebucht, ohne Haken wird " +
          "eine neue Buchung angelegt und die Vormerkung bleibt stehen."
        : "Diese Bankbuchung gehört zu einer Vormerkung. Mit Haken wird die Vormerkung gebucht und behält Kategorie, Aufteilung, Notiz und Tags " +
          "(bei einer Umbuchung nur Notiz und Tags). Ohne Haken wird eine neue Buchung angelegt und die Vormerkung bleibt stehen.";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCategory), nameof(Hint))]
    public partial bool LinkTransfer { get; set; }

    /// <summary>Haken weg: Die Zeile wird eine neue Buchung, die Vormerkung bleibt stehen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCategory), nameof(StatusText), nameof(Hint))]
    public partial bool BookPending { get; set; }

    /// <summary>Verknüpfte Umbuchungen, Depot-Buchungen und gebuchte Vormerkungen bringen ihre Kategorie mit.</summary>
    public bool ShowCategory => !LinkTransfer && !BookPending && Row.Status is not (ImportRowStatus.DepotBooking or ImportRowStatus.TransferSide);

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && !CanImport)
        {
            IsSelected = false;
            return;
        }
        _selectionChanged();
    }

    public ImportDecision ToDecision() =>
        new(Row.Index, LinkTransfer ? null : SelectedCategory?.Id, LinkTransfer, BookPending);
}
