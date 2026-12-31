using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Eine Zeile der Aufteilung; Beträge in derselben Richtung wie die Buchung (positiv = Teil davon).</summary>
public sealed partial class SplitLineViewModel(Action changed) : ObservableObject
{
    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArticleLabel))]
    public partial CategoryOption? SelectedCategory { get; set; }

    /// <summary>
    /// Artikel der Bon-Position, aus der die Zeile stammt (bei Rabatt dessen Text, bei der Abweichung zum Bon deren Hinweis);
    /// <c>null</c> bei Zeilen ohne Bon. Solche Zeilen zeigt der Dialog nur an, statt sie bearbeiten zu lassen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArticleLabel), nameof(HasArticle))]
    public partial string? ArticleName { get; set; }

    /// <summary>Rabatt zur Position darüber – eingerückt und mit „Wie darüber“ wie im Bon-Dialog.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArticleLabel))]
    public partial bool IsDiscount { get; set; }

    public bool HasArticle => ArticleName is not null;

    /// <summary>Als Kategoriepfad für <c>CategoryLabel</c>: der Artikel groß, darunter klein seine Kategorie.</summary>
    public string? ArticleLabel => ArticleName is null
        ? null
        : $"{(IsDiscount ? "Wie darüber: " : "")}{CategoryText}{CategoryHierarchy.PathSeparator}{ArticleName}";

    private string CategoryText => SelectedCategory?.Id is null ? "Keine Kategorie" : SelectedCategory.Path;

    [ObservableProperty]
    public partial string? Note { get; set; }

    public decimal? Amount => AmountParser.ParseOrNull(AmountText);

    partial void OnAmountTextChanged(string value) => changed();
}
