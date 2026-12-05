using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Eine Position im Bon-Dialog. Ein erkannter Artikel bleibt verknüpft, solange sein Name unverändert ist; ein neuer Name
/// legt einen neuen Artikel an. Die gewählte Kategorie gilt für den Artikel. Ohne erkannte Menge gilt 1 Stück zum Betrag.
/// Betrag = Menge × Einzelpreis: Menge oder Einzelpreis ändern rechnet den Betrag neu, den Betrag ändern den Einzelpreis.
/// Eine Rabattzeile (<see cref="IsDiscount"/>) hat weder Artikel noch Kategorie; sie zählt zur Position darüber.
/// </summary>
public sealed partial class ReceiptItemRowViewModel : ObservableObject
{
    /// <summary>Erst nach dem Vorbelegen gesetzt, damit das Anlegen der Zeile keine Summenberechnung auslöst.</summary>
    private Action _changed = () => { };
    private readonly int? _articleId;
    private readonly string _knownArticleName;
    private readonly int? _knownCategoryId;

    /// <summary>Verhindert, dass sich Betrag und Einzelpreis beim Vorbelegen oder gegenseitigen Nachrechnen hochschaukeln.</summary>
    private bool _syncing = true;

    public ReceiptItemRowViewModel(ProposedItem? item, string merchant, CategoryOption category, Action changed)
    {
        _articleId = item?.ArticleId;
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
    [NotifyPropertyChangedFor(nameof(IsKnownArticle))]
    public partial string ArticleName { get; set; }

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
    [NotifyPropertyChangedFor(nameof(IsArticle), nameof(HintText))]
    public partial bool IsDiscount { get; set; }

    public bool IsArticle => !IsDiscount;

    /// <summary>Bei einer Rabattzeile: welche Kategorie sie von der Position darüber erbt – vom Dialog gesetzt.</summary>
    [ObservableProperty]
    public partial string InheritedCategoryText { get; set; } = "";

    /// <summary>Kaum Text, unplausibler Betrag oder Preis aus der Summe ergänzt – hervorgehoben zum Prüfen.</summary>
    public bool IsUncertain { get; }

    private readonly string? _hint;

    /// <summary>Herkunft der Kategorie oder Prüfhinweis; bei einer Rabattzeile zeigt der Dialog stattdessen die geerbte Kategorie.</summary>
    public string? HintText => IsDiscount ? null : _hint;

    public bool IsKnownArticle => _articleId is not null && ArticleName == _knownArticleName;

    /// <summary>Vorhandener Artikel, dessen Kategorie hier geändert wurde – betrifft auch andere Bons mit diesem Artikel.</summary>
    public int? ChangedArticleId => IsKnownArticle && SelectedCategory?.Id != _knownCategoryId ? _articleId : null;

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
        var name = string.IsNullOrWhiteSpace(ArticleName) ? Text : ArticleName;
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
        return new ReceiptItemInput(Text.Trim(), amount, IsKnownArticle ? _articleId : null, name.Trim(), SelectedCategory?.Id, quantity, unitPrice);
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
