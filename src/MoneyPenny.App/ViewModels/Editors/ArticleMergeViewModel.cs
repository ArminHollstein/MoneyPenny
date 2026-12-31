using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Mehrere markierte Artikel zu einem zusammenführen – etwa drei Schreibweisen derselben Milch. Ziel ist einer der markierten
/// Artikel (vorbelegt: der mit den meisten Käufen); sein Name lässt sich dabei ändern, seine Kategorie bleibt. Das Ziel übernimmt
/// die Bontexte der anderen, damit künftige Bons sie wiedererkennen.
/// </summary>
public sealed partial class ArticleMergeViewModel(ArticleService articles) : EditorViewModel
{
    private IReadOnlyList<ArticleRow> _rows = [];

    public override string Title => "Artikel zusammenführen";
    public override string SaveButtonText => "_Zusammenführen";
    public override double DialogWidth => 500;

    public List<Option<ArticleRow>> Targets { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetInfo))]
    public partial Option<ArticleRow>? SelectedTarget { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial bool ResplitLinked { get; set; }

    [ObservableProperty]
    public partial string? LinkedText { get; set; }

    public string Message => $"{_rows.Count} Artikel werden zu einem zusammengeführt.";

    /// <summary>Was mit den anderen Artikeln passiert und welche Kategorie gilt.</summary>
    public string? TargetInfo => SelectedTarget?.Value is { } target
        ? $"Die anderen {_rows.Count - 1} Artikel entfallen; ihre Käufe und Bontexte gehören danach zu diesem Artikel. Kategorie: {target.CategoryPath}."
        : null;

    /// <summary>Nach dem Speichern: Name des Ziels und die neu aufgeteilten Buchungen.</summary>
    public string? ResultName { get; private set; }

    public IReadOnlyList<int> ResplitIds { get; private set; } = [];

    public async Task InitializeAsync(IReadOnlyList<ArticleRow> rows)
    {
        _rows = rows;
        Targets.AddRange(rows
            .OrderByDescending(r => r.Article.Purchases).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new Option<ArticleRow>(r, $"{r.Name} ({r.MerchantText} · {r.PurchasesText})")));
        SelectedTarget = Targets.FirstOrDefault();

        var linked = await articles.CountLinkedAsync(rows.Select(r => r.Article.Id).ToList());
        ResplitLinked = linked > 0;
        LinkedText = linked > 0
            ? $"{linked} Buchung(en) sind über Kassenbons mit diesen Artikeln aufgeteilt."
            : "Keiner der Artikel steckt in einem Kassenbon mit verknüpfter Buchung.";
        OnPropertyChanged(nameof(Message));
    }

    /// <summary>Neues Ziel gewählt: dessen Name wird vorgeschlagen.</summary>
    partial void OnSelectedTargetChanged(Option<ArticleRow>? value) => Name = value?.Value.Name ?? "";

    protected override async Task SaveCoreAsync()
    {
        if (SelectedTarget?.Value is not { } target)
        {
            throw new DomainException("Bitte den Artikel wählen, in dem die anderen aufgehen.");
        }
        if (string.IsNullOrWhiteSpace(Name))
        {
            throw new DomainException("Ein Artikel braucht einen Namen.");
        }
        ResplitIds = await articles.MergeManyAsync(_rows.Select(r => r.Article.Id).ToList(), target.Article.Id, Name, ResplitLinked);
        ResultName = Name.Trim();
    }
}
