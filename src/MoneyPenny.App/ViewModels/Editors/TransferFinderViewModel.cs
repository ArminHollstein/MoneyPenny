using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Zeigt Buchungspaare, die wie nicht erkannte Umbuchungen aussehen, und Buchungen, deren Gegenbuchung auf einem per IBAN
/// genannten eigenen Konto fehlt, zum Bestätigen. Alle sind vorausgewählt; Fehltreffer (z. B. eine Erstattung über denselben
/// Betrag) lassen sich abwählen.
/// </summary>
public sealed partial class TransferFinderViewModel(TransferDetectionService detection) : EditorViewModel
{
    public override string Title => "Umbuchungen finden";
    public override double DialogWidth => 920;
    public override string SaveButtonText => $"{SelectedCount} als Umbuchung _verknüpfen";
    public override bool ShowSaveButton => HasAny;

    public ObservableCollection<TransferPairRow> Rows { get; } = [];

    /// <summary>Buchungen, zu denen die Gegenbuchung beim Bestätigen angelegt wird.</summary>
    public ObservableCollection<MissingCounterpartRow> Counterparts { get; } = [];

    public bool HasAny => Rows.Count + Counterparts.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveButtonText))]
    public partial int SelectedCount { get; set; }

    public string? ResultMessage { get; private set; }

    /// <summary>Beide Seiten der verknüpften Umbuchungen – für „Anzeigen“.</summary>
    public IReadOnlyList<int> LinkedIds { get; private set; } = [];

    public string Explanation => !HasAny
        ? "Keine weiteren Kandidaten: Es gibt keine unverknüpften Buchungen mit gleichem Betrag und umgekehrtem Vorzeichen auf zwei eigenen Konten innerhalb weniger Tage "
          + "und keine Buchung, die per IBAN ein eigenes Konto ohne Gegenbuchung nennt."
        : string.Join(" ", new[]
        {
            Rows.Count > 0
                ? $"{Rows.Count} Buchungspaar(e) sehen aus wie Umbuchungen zwischen eigenen Konten: gleicher Betrag mit umgekehrtem Vorzeichen, höchstens drei Tage auseinander."
                : null,
            Counterparts.Count > 0
                ? $"{Counterparts.Count} Buchung(en) nennen per IBAN ein eigenes Konto, auf dem die Gegenbuchung fehlt – sie wird beim Verknüpfen angelegt."
                : null,
            "Unverknüpft zählen sie als Einnahme und Ausgabe. Abwählen, was keine Umbuchung ist (z. B. eine Rückzahlung über denselben Betrag).",
        }.Where(s => s is not null));

    public async Task InitializeAsync(DateRange range)
    {
        foreach (var pair in await detection.FindAsync(range))
        {
            Rows.Add(new TransferPairRow(pair, UpdateSelectedCount));
        }
        foreach (var missing in await detection.FindMissingCounterpartsAsync(range))
        {
            Counterparts.Add(new MissingCounterpartRow(missing, UpdateSelectedCount));
        }
        UpdateSelectedCount();
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void SelectAll(bool select)
    {
        foreach (var row in Rows)
        {
            row.IsSelected = select;
        }
        foreach (var row in Counterparts)
        {
            row.IsSelected = select;
        }
    }

    protected override async Task SaveCoreAsync()
    {
        var pairs = Rows.Where(r => r.IsSelected).Select(r => (r.Pair.OutgoingId, r.Pair.IncomingId)).ToList();
        var missing = Counterparts.Where(r => r.IsSelected).Select(r => r.Suggestion.TransactionId).ToList();
        if (pairs.Count + missing.Count == 0)
        {
            throw new DomainException("Bitte mindestens einen Eintrag auswählen.");
        }

        var linked = new List<int>();
        if (pairs.Count > 0)
        {
            linked.AddRange(await detection.LinkAsync(pairs));
        }
        if (missing.Count > 0)
        {
            linked.AddRange(await detection.CreateCounterpartsAsync(missing));
        }
        LinkedIds = linked;
        ResultMessage = $"{pairs.Count + missing.Count} Umbuchung(en) verknüpft" +
                        (missing.Count > 0 ? $", davon {missing.Count} mit neu angelegter Gegenbuchung" : "") +
                        " – sie zählen nicht mehr als Einnahme oder Ausgabe.";
    }

    private void UpdateSelectedCount() => SelectedCount = Rows.Count(r => r.IsSelected) + Counterparts.Count(r => r.IsSelected);
}

public sealed partial class TransferPairRow(TransferPairSuggestion pair, Action selectionChanged) : ObservableObject
{
    public TransferPairSuggestion Pair { get; } = pair;
    public string DateText => Pair.OutgoingDate == Pair.IncomingDate
        ? Pair.OutgoingDate.ToString("dd.MM.yyyy")
        : $"{Pair.OutgoingDate:dd.MM.yyyy} / {Pair.IncomingDate:dd.MM.}";
    public string RouteText => $"{Pair.FromAccount} → {Pair.ToAccount}";
    public string AmountText => MoneyFormat.Format(Pair.Amount);

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    partial void OnIsSelectedChanged(bool value) => selectionChanged();
}

public sealed partial class MissingCounterpartRow(MissingCounterpartSuggestion suggestion, Action selectionChanged) : ObservableObject
{
    public MissingCounterpartSuggestion Suggestion { get; } = suggestion;
    public string DateText => Suggestion.Date.ToString("dd.MM.yyyy");
    public string RouteText => Suggestion.Amount < 0
        ? $"{Suggestion.Account} → {Suggestion.TargetAccount}"
        : $"{Suggestion.TargetAccount} → {Suggestion.Account}";
    public string CounterpartText => $"Gegenbuchung auf {Suggestion.TargetAccount} wird angelegt";
    public string AmountText => MoneyFormat.Format(Math.Abs(Suggestion.Amount));

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    partial void OnIsSelectedChanged(bool value) => selectionChanged();
}
