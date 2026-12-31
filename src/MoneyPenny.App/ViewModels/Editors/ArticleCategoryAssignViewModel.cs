using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Eine Kategorie für mehrere markierte Artikel auf einmal – etwa alle Milchsorten unter „Lebensmittel › Milch“. Eine fehlende
/// Kategorie lässt sich im Picker anlegen. Auf Wunsch werden die verknüpften Buchungen danach neu aufgeteilt.
/// </summary>
public sealed partial class ArticleCategoryAssignViewModel(ArticleService articles, LookupService lookup) : EditorViewModel
{
    private IReadOnlyList<ArticleOverview> _articles = [];

    public override string Title => "Kategorie zuordnen";
    public override string SaveButtonText => "_Zuordnen";
    public override double DialogWidth => 460;

    public List<CategoryOption> Categories { get; } = [];

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool ResplitLinked { get; set; }

    [ObservableProperty]
    public partial string? LinkedText { get; set; }

    public string Message => _articles.Count == 1 ? $"„{_articles[0].Name}“ ist markiert." : $"{_articles.Count} Artikel sind markiert.";

    /// <summary>Die markierten Artikel, bei vielen gekürzt – zur Kontrolle im Dialog.</summary>
    public string Names => ArticleNames(_articles);

    /// <summary>Nach dem Speichern: die neu aufgeteilten Buchungen.</summary>
    public IReadOnlyList<int> ResplitIds { get; private set; } = [];

    public async Task InitializeAsync(IReadOnlyList<ArticleOverview> selected)
    {
        _articles = selected;
        Categories.Add(LookupService.NoCategory);
        Categories.AddRange(await lookup.GetCategoriesAsync());
        SelectedCategory = CommonCategory(selected);

        var linked = await articles.CountLinkedAsync(selected.Select(a => a.Id).ToList());
        ResplitLinked = linked > 0;
        LinkedText = linked > 0
            ? $"{linked} Buchung(en) sind über Kassenbons mit diesen Artikeln aufgeteilt."
            : "Keiner der Artikel steckt in einem Kassenbon mit verknüpfter Buchung.";
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(Names));
    }

    protected override async Task SaveCoreAsync()
    {
        if (SelectedCategory is null)
        {
            throw new DomainException("Bitte eine Kategorie wählen.");
        }
        ResplitIds = await articles.AssignCategoryAsync(_articles.Select(a => a.Id).ToList(), SelectedCategory.Id, ResplitLinked);
    }

    /// <summary>Haben alle markierten Artikel dieselbe Kategorie, ist sie vorbelegt; sonst bleibt die Auswahl leer.</summary>
    private CategoryOption? CommonCategory(IReadOnlyList<ArticleOverview> selected) =>
        selected.Select(a => a.CategoryId).Distinct().ToList() is [var id]
            ? Categories.FirstOrDefault(c => c.Id == id)
            : null;

    private static string ArticleNames(IReadOnlyList<ArticleOverview> selected)
    {
        const int shown = 5;
        var names = string.Join(", ", selected.Take(shown).Select(a => a.Name));
        return selected.Count > shown ? $"{names} und {selected.Count - shown} weitere" : names;
    }
}
