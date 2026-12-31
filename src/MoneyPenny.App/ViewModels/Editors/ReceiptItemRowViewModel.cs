using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Eine Position im Bon-Dialog. Ein erkannter Artikel bleibt verknüpft; ein neuer Name benennt ihn auf allen Bons um (heißt schon
/// ein anderer Artikel so, gehört die Position zu ihm). Die gewählte Kategorie gilt für den Artikel. Ohne erkannte Menge gilt 1 Stück zum Betrag.
/// Betrag = Menge × Einzelpreis: Menge oder Einzelpreis ändern rechnet den Betrag neu, den Betrag ändern den Einzelpreis.
/// Eine Rabattzeile (<see cref="IsDiscount"/>) hat weder Artikel noch Kategorie; sie zählt zur Position darüber.
/// </summary>
public sealed partial class ReceiptItemRowViewModel : ObservableObject
{
    /// <summary>Erst nach dem Vorbelegen gesetzt, damit das Anlegen der Zeile keine Summenberechnung auslöst.</summary>
    private Action _changed = () => { };
    private int? _articleId;
    private string _knownArticleName;
    private int? _knownCategoryId;
    private readonly SimilarArticleSuggestion? _similar;
    private readonly CategoryOption? _similarCategory;

    /// <summary>Verhindert, dass sich Betrag und Einzelpreis beim Vorbelegen oder gegenseitigen Nachrechnen hochschaukeln.</summary>
    private bool _syncing = true;

    /// <param name="similarCategory">Kategorie des ähnlichen Artikels (<see cref="ProposedItem.Similar"/>), falls er eine hat.</param>
    public ReceiptItemRowViewModel(ProposedItem? item, string merchant, CategoryOption category, Action changed,
        CategoryOption? similarCategory = null)
    {
        _articleId = item?.ArticleId;
        _similar = item?.Similar;
        _similarCategory = similarCategory;
        IsDiscount = item?.Draft.Kind == DraftItemKind.Discount;
        _knownArticleName = item?.ArticleName ?? "";
        _knownCategoryId = item?.CategoryId;
        var quantity = item?.Draft.Quantity ?? 1m;
        QuantityText = FormatQuantity(quantity);
        UnitPriceText = item is null ? "" : AmountParser.Format(item.Draft.UnitPrice ?? UnitPriceOf(item.Draft.Amount, quantity));
        Text = item?.Draft.Text ?? "";
        ArticleName = item?.ArticleName ?? "";
        AmountText = item is null ? "" : AmountParser.Format(item.Draft.Amount);
        SelectedCategory = category;
        IsUncertain = item?.Draft.IsUncertain ?? false;
        _hint = item is null ? null : Hint(item, merchant);
        _changed = changed;
        _syncing = false;
    }

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenamed), nameof(HintText))]
    public partial string ArticleName { get; set; }

    /// <summary>Id des erkannten Artikels – der Dialog gleicht damit den Namen in weiteren Zeilen desselben Artikels an.</summary>
    public int? ArticleId => _articleId;

    /// <summary>Ein ähnlicher vorhandener Artikel ist vorgeschlagen und noch nicht übernommen.</summary>
    public bool HasSimilar => _similar is not null && _articleId is null && !IsDiscount;

    public string? SimilarText => _similar is { } s ? $"Ähnlich: „{s.Name}“ – übernehmen" : null;

    public string? SimilarToolTip => _similar is { } s
        ? $"Ein vorhandener Artikel hat einen ähnlichen Bontext („{s.ReceiptText}“) – vermutlich ein Lesefehler oder eine andere " +
          "Abkürzung. Übernehmen ordnet die Position diesem Artikel zu, und er erkennt diesen Bontext künftig. Ohne Klick entsteht ein neuer Artikel."
        : null;

    /// <summary>Den vorgeschlagenen ähnlichen Artikel übernehmen: Name und Kategorie wie dort, beim Speichern lernt er den Bontext.</summary>
    [RelayCommand]
    private void AcceptSimilar()
    {
        if (_similar is not { } similar)
        {
            return;
        }
        _articleId = similar.ArticleId;
        _knownArticleName = similar.Name;
        _knownCategoryId = similar.CategoryId;
        ArticleName = similar.Name;
        if (_similarCategory is { } category)
        {
            SelectedCategory = category;
        }
        _hint = "Ähnlicher Artikel übernommen – er lernt diesen Bontext";
        OnPropertyChanged(nameof(ArticleId));
        OnPropertyChanged(nameof(HasSimilar));
        OnPropertyChanged(nameof(IsRenamed));
        OnPropertyChanged(nameof(HintText));
    }

    [ObservableProperty]
    public partial string AmountText { get; set; }

    /// <summary>Stück oder Gewicht („3“, „0,512“); vorbelegt mit 1, leer gilt beim Speichern als 1.</summary>
    [ObservableProperty]
    public partial string QuantityText { get; set; } = "";

    [ObservableProperty]
    public partial string UnitPriceText { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    /// <summary>Rabatt zur Position darüber: ohne Artikel, die Kategorie kommt beim Aufteilen von der Position darüber.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArticle), nameof(HintText), nameof(HasSimilar))]
    public partial bool IsDiscount { get; set; }

    public bool IsArticle => !IsDiscount;

    /// <summary>Bei einer Rabattzeile: welche Kategorie sie von der Position darüber erbt – vom Dialog gesetzt.</summary>
    [ObservableProperty]
    public partial string InheritedCategoryText { get; set; } = "";

    /// <summary>Kaum Text, unplausibler Betrag oder Preis aus der Summe ergänzt – hervorgehoben zum Prüfen.</summary>
    public bool IsUncertain { get; }

    private string? _hint;

    /// <summary>
    /// Herkunft der Kategorie oder Prüfhinweis; bei einem umbenannten Artikel, was das Speichern bewirkt. Bei einer Rabattzeile
    /// zeigt der Dialog stattdessen die geerbte Kategorie.
    /// </summary>
    public string? HintText => IsDiscount ? null
        : IsRenamed ? $"Benennt „{_knownArticleName}“ auf allen Bons um – heißt schon ein anderer Artikel so, gehört die Position zu ihm"
        : _hint;

    /// <summary>Erkannter Artikel mit geändertem Namen – wird beim Speichern umbenannt.</summary>
    public bool IsRenamed => _articleId is not null && !string.IsNullOrWhiteSpace(ArticleName) && ArticleName.Trim() != _knownArticleName;

    /// <summary>Vorhandener Artikel, dessen Kategorie hier geändert wurde – betrifft auch andere Bons mit diesem Artikel.</summary>
    public int? ChangedArticleId => _articleId is not null && SelectedCategory?.Id != _knownCategoryId ? _articleId : null;

    public decimal? Amount => AmountParser.ParseOrNull(AmountText);

    public decimal? Quantity => ParseQuantity(QuantityText);

    public decimal? UnitPrice => AmountParser.ParseOrNull(UnitPriceText);

    partial void OnAmountTextChanged(string value)
    {
        CalculateUnitPrice();
        _changed();
    }

    partial void OnQuantityTextChanged(string value) => CalculateAmount();

    partial void OnSelectedCategoryChanged(CategoryOption? value) => _changed();

    partial void OnIsDiscountChanged(bool value) => _changed();

    /// <summary>Zwischen Artikel und Rabatt umschalten, falls die Erkennung sich geirrt hat. Als Artikel ist der Text der Startname.</summary>
    [RelayCommand]
    private void ToggleDiscount()
    {
        if (IsDiscount && string.IsNullOrWhiteSpace(ArticleName))
        {
            ArticleName = Text;
        }
        IsDiscount = !IsDiscount;
    }

    partial void OnUnitPriceTextChanged(string value) => CalculateAmount();

    /// <summary>Menge × Einzelpreis auf den Cent, wie die Kasse rundet; ohne beide Angaben bleibt der Betrag, wie er ist.</summary>
    private void CalculateAmount()
    {
        if (Quantity is { } quantity && UnitPrice is { } unitPrice)
        {
            Sync(() => AmountText = AmountParser.Format(Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero)));
        }
    }

    private void CalculateUnitPrice()
    {
        if (Amount is { } amount)
        {
            Sync(() => UnitPriceText = AmountParser.Format(UnitPriceOf(amount, Quantity ?? 1m)));
        }
    }

    private void Sync(Action update)
    {
        if (_syncing)
        {
            return;
        }
        _syncing = true;
        try
        {
            update();
        }
        finally
        {
            _syncing = false;
        }
    }

    private static decimal UnitPriceOf(decimal amount, decimal quantity) => Math.Round(amount / quantity, 2, MidpointRounding.AwayFromZero);

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private static decimal? ParseQuantity(string? text) =>
        decimal.TryParse(text?.Trim(), NumberStyles.Number, German, out var value) && value > 0 ? value : null;

    private static string FormatQuantity(decimal quantity) => quantity.ToString("0.###", German);

    public ReceiptItemInput ToInput()
    {
        var amount = Amount ?? throw new DomainException($"Bitte bei „{Text}“ einen gültigen Betrag eingeben.");
        if (IsDiscount)
        {
            return new ReceiptItemInput(Text.Trim(), amount, null, "", null, IsDiscount: true);
        }
        var name = !string.IsNullOrWhiteSpace(ArticleName) ? ArticleName : _articleId is not null ? _knownArticleName : Text;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Jede Position braucht einen Text oder Artikelnamen.");
        }
        if (!string.IsNullOrWhiteSpace(QuantityText) && Quantity is null)
        {
            throw new DomainException($"Bitte bei „{Text}“ eine gültige Menge eingeben, z. B. 3 oder 0,512.");
        }
        if (!string.IsNullOrWhiteSpace(UnitPriceText) && UnitPrice is null)
        {
            throw new DomainException($"Bitte bei „{Text}“ einen gültigen Einzelpreis eingeben.");
        }
        var quantity = Quantity ?? 1m;
        var unitPrice = UnitPrice ?? UnitPriceOf(amount, quantity);
        return new ReceiptItemInput(Text.Trim(), amount, _articleId, name.Trim(), SelectedCategory?.Id, quantity, unitPrice);
    }

    private static string? Hint(ProposedItem item, string merchant) => item switch
    {
        { Draft.AmountFromTotal: true } => "Preis nicht lesbar – aus der Summe ergänzt, bitte prüfen",
        { Draft.IsUncertain: true } => "Unsicher erkannt – bitte prüfen",
        { Match: ArticleMatch.Existing } => "Bekannter Artikel",
        { Match: ArticleMatch.SameTextOtherMerchant } => "Kategorie wie bei einem anderen Händler",
        { Match: ArticleMatch.MerchantHistory } => $"Übliche Kategorie bei {merchant}",
        _ => null,
    };
}
