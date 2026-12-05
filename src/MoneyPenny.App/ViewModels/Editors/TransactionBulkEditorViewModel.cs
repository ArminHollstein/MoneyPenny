using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Kategorie, Tags und Notiz für mehrere Buchungen. Felder mit unterschiedlichen Werten bleiben leer
/// (<see cref="DifferentPlaceholder"/>); gespeichert wird nur, was der Nutzer angefasst hat. Tags zeigen nur, was alle
/// Buchungen gemeinsam haben – hinzugefügte und entfernte Tags gelten für alle, übrige bleiben unberührt.
/// </summary>
public sealed partial class TransactionBulkEditorViewModel(TransactionService transactions, LookupService lookup) : EditorViewModel
{
    public const string DifferentPlaceholder = "Unterschiedlich";

    private IReadOnlyCollection<int> _ids = [];
    private TransactionBulkSummary _summary = new(0, 0, 0, null, false, null, false, []);
    private bool _initialized;
    private bool _categoryTouched;
    private bool _notesTouched;

    public override string Title => "Buchungen bearbeiten";
    public override double DialogWidth => 560;

    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<string> TagSuggestions { get; } = [];

    public string Header => $"{_summary.Count} Buchungen · Summe {MoneyFormat.Format(_summary.Total)}";

    public bool CanChangeCategory => _summary.CategorizableCount > 0;

    /// <summary>Hinweis, welche Buchungen die Kategorie nicht erhalten; leer, wenn alle sie erhalten.</summary>
    public string? CategoryNotice => _summary.CategorizableCount switch
    {
        _ when _summary.CategorizableCount == _summary.Count => null,
        0 => "Aufgeteilte Buchungen, Umbuchungen und Wertpapierbuchungen haben keine einzelne Kategorie – sie lässt sich nur einzeln ändern.",
        var n => $"{_summary.Count - n} von {_summary.Count} Buchungen (aufgeteilt, Umbuchung oder Wertpapier) behalten ihre Kategorie.",
    };

    /// <summary>Wasserzeichen des Kategoriefelds; <c>null</c>, wenn alle Buchungen dieselbe Kategorie haben.</summary>
    public string? CategoryPlaceholder => _summary.CategoriesDiffer ? DifferentPlaceholder : null;

    /// <summary>Erscheint nur bei leerem Feld: vor der Eingabe „Unterschiedlich“, danach der Hinweis, was Speichern bewirkt.</summary>
    public string? NotesPlaceholder => !_summary.NotesDiffer ? null : _notesTouched ? "Notizen aller Buchungen werden gelöscht" : DifferentPlaceholder;

    public string TagsHint => _summary.CommonTags.Count == 0
        ? "Die Buchungen haben keinen gemeinsamen Tag. Neue Tags erhalten alle, vorhandene Tags bleiben bestehen."
        : "Angezeigt sind die Tags, die alle Buchungen haben. Hinzugefügte Tags erhalten alle, entfernte verlieren alle; weitere Tags einzelner Buchungen bleiben bestehen.";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    [ObservableProperty]
    public partial string TagsText { get; set; } = "";

    /// <summary>Nach dem Speichern: geänderte und bei der Kategorie übersprungene Buchungen.</summary>
    public TransactionBulkResult? Result { get; private set; }

    /// <summary>Nach dem Speichern: die angewendete Änderung (für die Rückmeldung an den Nutzer).</summary>
    public TransactionBulkChange? AppliedChange { get; private set; }

    public async Task InitializeAsync(IReadOnlyCollection<int> ids)
    {
        _ids = ids;
        _summary = await transactions.GetBulkSummaryAsync(ids);
        Categories.Add(LookupService.NoCategory);
        foreach (var category in await lookup.GetCategoriesAsync())
        {
            Categories.Add(category);
        }
        foreach (var tag in await transactions.GetTagNamesAsync())
        {
            TagSuggestions.Add(tag);
        }

        SelectedCategory = _summary.CategoriesDiffer ? null : Categories.FirstOrDefault(c => c.Id == _summary.CommonCategoryId);
        Notes = _summary.CommonNotes;
        TagsText = string.Join(", ", _summary.CommonTags);
        _initialized = true;

        OnPropertyChanged(string.Empty);
    }

    // Erst nach dem Laden zählt eine Änderung als „angefasst“.
    partial void OnSelectedCategoryChanged(CategoryOption? value) => _categoryTouched |= _initialized;

    partial void OnNotesChanged(string? value)
    {
        _notesTouched |= _initialized;
        OnPropertyChanged(nameof(NotesPlaceholder));
    }

    [RelayCommand]
    private void AddTag(string tag) => TagsText = TagText.Append(TagsText, tag);

    protected override async Task SaveCoreAsync()
    {
        var change = BuildChange();
        if (change is null)
        {
            throw new DomainException("Es wurde nichts geändert.");
        }
        Result = await transactions.BulkUpdateAsync(_ids, change);
        AppliedChange = change;
    }

    private TransactionBulkChange? BuildChange()
    {
        var current = TagText.Parse(TagsText);
        var added = current.Where(tag => !Contains(_summary.CommonTags, tag)).ToList();
        var removed = _summary.CommonTags.Where(tag => !Contains(current, tag)).ToList();

        var category = _categoryTouched && CanChangeCategory ? new FieldChange<int?>(SelectedCategory?.Id) : null;
        var notes = _notesTouched ? new FieldChange<string?>(Notes) : null;
        return category is null && notes is null && added.Count == 0 && removed.Count == 0
            ? null
            : new TransactionBulkChange(category, notes, added, removed);
    }

    private static bool Contains(IEnumerable<string> tags, string tag) => tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase);
}
