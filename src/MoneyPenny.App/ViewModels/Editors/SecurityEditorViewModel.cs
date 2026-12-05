using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class SecurityEditorViewModel(SecurityService securities) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neues Wertpapier" : "Wertpapier bearbeiten";
    public override double DialogWidth => 540;

    public int? SavedId { get; private set; }

    public IReadOnlyList<Option<SecurityType>> Types { get; } = DisplayNames.OptionsOf<SecurityType>(DisplayNames.Of);
    public IReadOnlyList<Option<AssetClass>> AssetClasses { get; } = DisplayNames.OptionsOf<AssetClass>(DisplayNames.Of);
    public IReadOnlyList<Option<DistributionPolicy>> Policies { get; } = DisplayNames.OptionsOf<DistributionPolicy>(DisplayNames.Of);
    public IReadOnlyList<Option<Metal>> Metals { get; } = DisplayNames.OptionsOf<Metal>(DisplayNames.Of);

    /// <summary>Übliche Stückelungen; die Auswahl füllt das Feingewicht vor, das danach noch änderbar bleibt.</summary>
    public IReadOnlyList<Option<decimal>> WeightTemplates { get; } =
    [
        new(PreciousMetals.TroyOunceGrams, "1 Unze"),
        new(PreciousMetals.TroyOunceGrams / 2, "½ Unze"),
        new(PreciousMetals.TroyOunceGrams / 4, "¼ Unze"),
        new(1m, "1 g"),
        new(10m, "10 g"),
        new(100m, "100 g"),
        new(1000m, "1 kg"),
    ];

    /// <summary>Barren und Münzen haben keine Kennungen; ihr Kurs kommt aus Metall und Feingewicht.</summary>
    public bool IsPreciousMetal => SelectedType?.Value == SecurityType.PreciousMetal;
    public bool HasIdentifiers => !IsPreciousMetal;

    /// <summary>Fonds, ETFs und ETCs haben laufende Kosten (TER).</summary>
    public bool HasTer => SelectedType?.Value is SecurityType.Etf or SecurityType.Fund or SecurityType.Etc;

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Isin { get; set; } = "";

    [ObservableProperty]
    public partial string? Wkn { get; set; }

    [ObservableProperty]
    public partial Option<SecurityType> SelectedType { get; set; } = null!;

    [ObservableProperty]
    public partial Option<AssetClass> SelectedAssetClass { get; set; } = null!;

    [ObservableProperty]
    public partial Option<DistributionPolicy> SelectedPolicy { get; set; } = null!;

    [ObservableProperty]
    public partial string Currency { get; set; } = "EUR";

    [ObservableProperty]
    public partial string? Symbol { get; set; }

    [ObservableProperty]
    public partial Option<Metal> SelectedMetal { get; set; } = null!;

    [ObservableProperty]
    public partial string? FineWeightText { get; set; }

    /// <summary>Laufende Kosten in Prozent pro Jahr (optional), z. B. „0,20“.</summary>
    [ObservableProperty]
    public partial string? TerText { get; set; }

    [ObservableProperty]
    public partial Option<decimal>? SelectedWeightTemplate { get; set; }

    public async Task InitializeAsync(int? securityId)
    {
        _id = securityId;
        SelectedType = Types.First(t => t.Value == SecurityType.Etf);
        SelectedAssetClass = AssetClasses.First(a => a.Value == AssetClass.Equities);
        SelectedPolicy = Policies.First(p => p.Value == DistributionPolicy.Accumulating);
        SelectedMetal = Metals.First(m => m.Value == Metal.Gold);

        if (securityId is { } id && await securities.GetAsync(id) is { } s)
        {
            Name = s.Name;
            Isin = s.Isin;
            Wkn = s.Wkn;
            SelectedType = Types.First(t => t.Value == s.Type);
            SelectedAssetClass = AssetClasses.First(a => a.Value == s.AssetClass);
            SelectedPolicy = Policies.First(p => p.Value == s.DistributionPolicy);
            Currency = s.Currency;
            Symbol = s.Symbol;
            SelectedMetal = Metals.First(m => m.Value == (s.Metal ?? Metal.Gold));
            FineWeightText = s.FineWeightGrams is { } grams ? FormatGrams(grams) : null;
            TerText = s.TerPercent is { } ter ? AmountParser.Format(ter) : null;
        }
        OnPropertyChanged(nameof(Title));
    }

    /// <summary>Aktien schütten in der Regel aus, Anleihen sind meist Anleihen-Anlageklasse – sinnvolle Vorbelegung.</summary>
    partial void OnSelectedTypeChanged(Option<SecurityType> value)
    {
        OnPropertyChanged(nameof(IsPreciousMetal));
        OnPropertyChanged(nameof(HasIdentifiers));
        OnPropertyChanged(nameof(HasTer));
        if (_id is not null || value is null)
        {
            return;
        }
        if (value.Value is SecurityType.Etc or SecurityType.PreciousMetal)
        {
            SelectedAssetClass = AssetClasses.First(a => a.Value == AssetClass.Commodities);
            SelectedPolicy = Policies.First(p => p.Value == DistributionPolicy.NotApplicable);
        }
        if (value.Value == SecurityType.Stock)
        {
            SelectedPolicy = Policies.First(p => p.Value == DistributionPolicy.Distributing);
        }
        if (value.Value == SecurityType.Bond)
        {
            SelectedAssetClass = AssetClasses.First(a => a.Value == AssetClass.Bonds);
        }
    }

    partial void OnSelectedWeightTemplateChanged(Option<decimal>? value)
    {
        if (value is not null)
        {
            FineWeightText = FormatGrams(value.Value);
        }
    }

    /// <summary>Bis zu sieben Nachkommastellen, damit das Feingewicht einer Unze (31,1034768 g) beim Speichern unverändert bleibt.</summary>
    private static string FormatGrams(decimal grams) => grams.ToString("0.#######", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    private decimal? ParseFineWeight()
    {
        if (!IsPreciousMetal)
        {
            return null;
        }
        return AmountParser.TryParse(FineWeightText, out var grams) ? grams : throw new DomainException("Das Feingewicht ist keine gültige Zahl.");
    }

    private decimal? ParseTer()
    {
        if (!HasTer || string.IsNullOrWhiteSpace(TerText))
        {
            return null;
        }
        return AmountParser.TryParse(TerText.Replace("%", ""), out var ter) ? ter : throw new DomainException("Die TER ist keine gültige Zahl.");
    }

    protected override async Task SaveCoreAsync() => SavedId = await securities.SaveAsync(new SecurityDraft(_id, Name, Isin, Wkn,
        SelectedType.Value, SelectedAssetClass.Value, SelectedPolicy.Value, Currency, Symbol,
        IsPreciousMetal ? SelectedMetal.Value : null, ParseFineWeight(), ParseTer()));
}
