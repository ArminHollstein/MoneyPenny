using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class DamagedWordRowViewModel(DamagedWord word) : ObservableObject
{
    public string Word { get; } = word.Word;
    public int Count { get; } = word.Count;
    public bool HasSuggestion { get; } = word.Suggestion is not null;

    [ObservableProperty]
    public partial string ReplaceText { get; set; } = word.Suggestion ?? "";

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = word.Suggestion is not null;
}

/// <summary>
/// Korrektur beschädigter Umlaute (�): je Wort einen Ersatz festlegen. Was mit den Korrekturen passiert
/// (Importvorschau aktualisieren oder vorhandene Buchungen ändern), bestimmt der Aufrufer.
/// </summary>
public sealed partial class UmlautRepairViewModel : EditorViewModel
{
    private Func<IReadOnlyCollection<Replacement>, bool, Task<string>> _apply = (_, _) => Task.FromResult("");

    public override string Title => "Umlaute reparieren";
    public override string SaveButtonText => "_Korrigieren";
    public override double DialogWidth => 620;

    public ObservableCollection<DamagedWordRowViewModel> Words { get; } = [];

    [ObservableProperty]
    public partial string Intro { get; set; } = "";

    [ObservableProperty]
    public partial bool Remember { get; set; } = true;

    /// <summary>In der Importvorschau werden Korrekturen immer gemerkt (die Vorschau wendet die gespeicherten an).</summary>
    public bool ShowRememberOption { get; private set; }

    /// <summary>Ergebnismeldung für den Aufrufer, z. B. "12 Buchungen korrigiert".</summary>
    public string? ResultMessage { get; private set; }

    public void Initialize(IEnumerable<DamagedWord> words, string intro, bool showRememberOption,
        Func<IReadOnlyCollection<Replacement>, bool, Task<string>> apply)
    {
        Intro = intro;
        _apply = apply;
        ShowRememberOption = showRememberOption;
        Remember = true;
        Words.Clear();
        foreach (var word in words)
        {
            Words.Add(new DamagedWordRowViewModel(word));
        }
    }

    protected override async Task SaveCoreAsync()
    {
        var replacements = Words
            .Where(w => w.IsSelected && !string.IsNullOrWhiteSpace(w.ReplaceText))
            .Select(w => new Replacement(w.Word, w.ReplaceText.Trim()))
            .ToList();
        if (replacements.Count == 0)
        {
            throw new DomainException("Bitte mindestens ein Wort mit Korrektur auswählen.");
        }
        if (replacements.Any(r => r.Replace.Contains(UmlautRepair.Damaged)))
        {
            throw new DomainException("Die Korrektur darf selbst kein „�“ enthalten.");
        }
        ResultMessage = await _apply(replacements, Remember);
    }
}
