using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Artikel umbenennen, seine Kategorie ändern oder ihn mit einem anderen zusammenführen (z. B. „H-MILCH“ und „Haltbare Milch“).
/// Auf Wunsch werden die verknüpften Buchungen danach nach den aktuellen Kategorien neu aufgeteilt.
/// </summary>
public sealed partial class ArticleEditorViewModel(ArticleService articles, LookupService lookup) : EditorViewModel
{
    private static readonly Option<int?> NoMerge = new(null, "Nicht zusammenführen");
    private ArticleOverview _article = null!;

    public override string Title => "Artikel bearbeiten";

    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<Option<int?>> MergeTargets { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMerging))]
    public partial Option<int?>? SelectedMergeTarget { get; set; }

    public bool IsMerging => SelectedMergeTarget?.Value is not null;

    [ObservableProperty]
    public partial bool ResplitLinked { get; set; }

    [ObservableProperty]
    public partial string? LinkedText { get; set; }

    public string? ResultMessage { get; private set; }

    public async Task InitializeAsync(ArticleOverview article, IReadOnlyList<ArticleOverview> all)
    {
        _article = article;
        Name = article.Name;
        Categories.ReplaceWith((await lookup.GetCategoriesAsync()).Prepend(LookupService.NoCategory));
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == article.CategoryId) ?? LookupService.NoCategory;
        MergeTargets.ReplaceWith(all.Where(a => a.Id != article.Id)
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new Option<int?>(a.Id, a.MerchantKey is { } merchant ? $"{a.Name} ({merchant})" : a.Name))
            .Prepend(NoMerge));
        SelectedMergeTarget = NoMerge;

        var linked = await articles.CountLinkedAsync(article.Id);
        ResplitLinked = linked > 0;
        LinkedText = linked > 0
            ? $"{linked} Buchung(en) sind über Kassenbons mit diesem Artikel aufgeteilt."
            : "Dieser Artikel steckt in keinem Kassenbon mit verknüpfter Buchung.";
    }

    protected override async Task SaveCoreAsync()
    {
        var resplit = SelectedMergeTarget?.Value is { } targetId
            ? await articles.MergeAsync(_article.Id, targetId, ResplitLinked)
            : await articles.SaveAsync(_article.Id, Name, SelectedCategory?.Id, ResplitLinked);
        ResultMessage = (IsMerging ? $"„{_article.Name}“ zusammengeführt." : "Artikel gespeichert.")
                        + (resplit > 0 ? $" {resplit} Buchung(en) neu aufgeteilt." : "");
    }
}
