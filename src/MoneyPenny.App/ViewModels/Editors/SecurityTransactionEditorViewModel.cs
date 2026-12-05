using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Depot-Transaktion erfassen. Welche Felder sichtbar sind, hängt von der Art ab; der Betrag auf dem
/// Verrechnungskonto wird live berechnet, damit er mit der Abrechnung der Bank verglichen werden kann.
/// </summary>
public sealed partial class SecurityTransactionEditorViewModel(
    SecurityTransactionService transactions,
    DepotService depots,
    SecurityService securities,
    SavingsPlanService savingsPlans,
    Func<Task<int?>> createSecurity) : EditorViewModel
{
    private int? _id;
    private IReadOnlyList<SavingsPlan> _plans = [];

    public override string Title => _id is null ? "Neue Depot-Transaktion" : "Depot-Transaktion bearbeiten";
    public override double DialogWidth => 600;

    public IReadOnlyList<Option<SecurityTransactionType>> Types { get; } = DisplayNames.OptionsOf<SecurityTransactionType>(DisplayNames.Of);
    public ObservableCollection<Option<int>> Depots { get; } = [];
    public ObservableCollection<Option<int?>> Securities { get; } = [];

    /// <summary>Sparpläne für Depot und Wertpapier der Transaktion; erster Eintrag "kein Sparplan".</summary>
    public ObservableCollection<Option<int?>> SavingsPlans { get; } = [];

    [ObservableProperty]
    public partial Option<int>? SelectedDepot { get; set; }

    [ObservableProperty]
    public partial Option<int?>? SelectedSavingsPlan { get; set; }

    public bool ShowSavingsPlan => Type == SecurityTransactionType.Buy && SavingsPlans.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTrade), nameof(ShowAmount), nameof(ShowFees), nameof(ShowTaxes), nameof(ShowSplit),
        nameof(AmountLabel), nameof(TaxesLabel), nameof(CashPreview), nameof(Hint), nameof(ShowSavingsPlan))]
    public partial Option<SecurityTransactionType> SelectedType { get; set; } = null!;

    [ObservableProperty]
    public partial Option<int?>? SelectedSecurity { get; set; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; } = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashPreview))]
    public partial string QuantityText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashPreview))]
    public partial string PriceText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashPreview))]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashPreview))]
    public partial string FeesText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashPreview))]
    public partial string TaxesText { get; set; } = "";

    [ObservableProperty]
    public partial string SplitRatioText { get; set; } = "";

    [ObservableProperty]
    public partial string? ExemptionUsedText { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    private SecurityTransactionType Type => SelectedType?.Value ?? SecurityTransactionType.Buy;

    public bool ShowTrade => Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell
        or SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut;
    public bool ShowAmount => Type is SecurityTransactionType.Dividend or SecurityTransactionType.Fee
        or SecurityTransactionType.Tax or SecurityTransactionType.AdvanceLumpSum;
    public bool ShowFees => Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell or SecurityTransactionType.DeliveryIn;
    public bool ShowTaxes => Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell
        or SecurityTransactionType.Dividend or SecurityTransactionType.AdvanceLumpSum;
    public bool ShowSplit => Type == SecurityTransactionType.Split;

    public string AmountLabel => Type switch
    {
        SecurityTransactionType.Dividend => "Betrag brutto (vor Steuern)",
        SecurityTransactionType.AdvanceLumpSum => "Vorabpauschale (Bemessungsgrundlage)",
        SecurityTransactionType.Tax => "Steuerbetrag (Erstattung negativ)",
        _ => "Betrag",
    };

    public string TaxesLabel => Type == SecurityTransactionType.Dividend ? "Einbehaltene Steuern" : "Steuern";

    public string? Hint => Type switch
    {
        SecurityTransactionType.DeliveryIn => "Einlieferung aus einem anderen Depot: als Kurs den bisherigen Einstand je Stück eintragen. Keine Buchung auf dem Verrechnungskonto.",
        SecurityTransactionType.DeliveryOut => "Auslieferung in ein anderes Depot – keine Buchung auf dem Verrechnungskonto, kein realisierter Gewinn.",
        SecurityTransactionType.Split => "Split-Verhältnis: neue Stücke je alter Stück, z. B. 4 bei einem 4:1-Split. Der Einstand bleibt gleich.",
        SecurityTransactionType.Fee => "Depotgebühren ohne Bezug zu einem Wertpapier: Wertpapier leer lassen.",
        _ => null,
    };

    /// <summary>Vorschau der Buchung auf dem Verrechnungskonto.</summary>
    public string CashPreview
    {
        get
        {
            var draft = TryBuildEntity();
            return draft?.CashAmount is { } amount
                ? $"Buchung auf dem Verrechnungskonto: {MoneyFormat.Format(amount, signed: true)}"
                : "Keine Buchung auf dem Verrechnungskonto.";
        }
    }

    public async Task InitializeAsync(int? transactionId, SecurityTransactionDraft? template, int? depotId)
    {
        _id = transactionId;
        _plans = await savingsPlans.GetPlansAsync();
        foreach (var depot in await depots.GetAllAsync())
        {
            Depots.Add(new Option<int>(depot.Id, depot.Name));
        }
        await LoadSecuritiesAsync();
        SelectedType = Types[0];
        SelectedDepot = Depots.FirstOrDefault(d => d.Value == depotId) ?? Depots.FirstOrDefault();

        var source = template;
        if (transactionId is { } id && await transactions.GetAsync(id) is { } existing)
        {
            source = new SecurityTransactionDraft(existing.Id, existing.DepotId, existing.SecurityId, existing.Type, existing.Date,
                existing.Quantity, existing.Price, existing.Amount, existing.Fees, existing.Taxes, existing.SplitRatio,
                existing.ExemptionUsed, existing.Notes, existing.SavingsPlanId);
        }
        if (source is not null)
        {
            Load(source);
        }
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private async Task NewSecurityAsync()
    {
        if (await createSecurity() is { } id)
        {
            await LoadSecuritiesAsync();
            SelectedSecurity = Securities.FirstOrDefault(s => s.Value == id);
        }
    }

    protected override async Task SaveCoreAsync()
    {
        var depot = SelectedDepot?.Value ?? throw new DomainException("Bitte ein Depot auswählen.");
        var date = Date.ToDateOnly() ?? throw new DomainException("Bitte ein Datum angeben.");
        await transactions.SaveAsync(new SecurityTransactionDraft(_id, depot, SelectedSecurity?.Value, Type, date,
            Parse(QuantityText, ShowTrade, "Stückzahl"), Parse(PriceText, ShowTrade, "Kurs"), Parse(AmountText, ShowAmount, "Betrag"),
            Parse(FeesText, false, "Gebühren"), Parse(TaxesText, false, "Steuern"),
            ShowSplit ? Parse(SplitRatioText, true, "Split-Verhältnis") : null,
            AmountParser.ParseOrNull(ExemptionUsedText), Notes, ShowSavingsPlan ? SelectedSavingsPlan?.Value : null));
    }

    private void Load(SecurityTransactionDraft d)
    {
        SelectedDepot = Depots.FirstOrDefault(x => x.Value == d.DepotId) ?? SelectedDepot;
        SelectedType = Types.First(t => t.Value == d.Type);
        SelectedSecurity = Securities.FirstOrDefault(s => s.Value == d.SecurityId) ?? Securities[0];
        Date = d.Date.ToDateTime();
        QuantityText = Format(d.Quantity, decimals: 6);
        PriceText = Format(d.Price, decimals: 4);
        AmountText = Format(d.Amount);
        FeesText = Format(d.Fees);
        TaxesText = Format(d.Taxes);
        SplitRatioText = d.SplitRatio is { } r ? Format(r, decimals: 4) : "";
        ExemptionUsedText = d.ExemptionUsed is { } e ? Format(e) : null;
        Notes = d.Notes;
        SelectedSavingsPlan = SavingsPlans.FirstOrDefault(p => p.Value == d.SavingsPlanId) ?? SavingsPlans.FirstOrDefault();
    }

    partial void OnSelectedDepotChanged(Option<int>? value) => RefreshSavingsPlans();
    partial void OnSelectedSecurityChanged(Option<int?>? value) => RefreshSavingsPlans();

    /// <summary>Nur Sparpläne, die zu Depot und Wertpapier passen; die bisherige Auswahl bleibt, solange sie passt.</summary>
    private void RefreshSavingsPlans()
    {
        var selected = SelectedSavingsPlan?.Value;
        SavingsPlans.Clear();
        SavingsPlans.Add(new Option<int?>(null, "— kein Sparplan —"));
        foreach (var plan in _plans.Where(p => p.DepotId == SelectedDepot?.Value && p.SecurityId == SelectedSecurity?.Value))
        {
            SavingsPlans.Add(new Option<int?>(plan.Id,
                $"{DisplayNames.Of(plan.Interval)} zum {plan.DayOfMonth}. · {MoneyFormat.Format(plan.Amount)}{(plan.IsActive ? "" : " (beendet)")}"));
        }
        SelectedSavingsPlan = SavingsPlans.FirstOrDefault(p => p.Value == selected) ?? SavingsPlans[0];
        OnPropertyChanged(nameof(ShowSavingsPlan));
    }

    private async Task LoadSecuritiesAsync()
    {
        Securities.Clear();
        Securities.Add(new Option<int?>(null, "— kein Wertpapier —"));
        foreach (var security in await securities.GetAllAsync())
        {
            Securities.Add(new Option<int?>(security.Id, security.Isin.Length > 0 ? $"{security.Name}  ({security.Isin})" : security.Name));
        }
        SelectedSecurity ??= Securities.Count > 1 ? Securities[1] : Securities[0];
    }

    private SecurityTransaction? TryBuildEntity()
    {
        decimal Value(string? text) => AmountParser.ParseOrNull(text) ?? 0;
        return new SecurityTransaction
        {
            Type = Type, Quantity = ShowTrade ? Value(QuantityText) : 0, Price = ShowTrade ? Value(PriceText) : 0,
            Amount = ShowAmount ? Value(AmountText) : 0, Fees = ShowFees ? Value(FeesText) : 0, Taxes = ShowTaxes ? Value(TaxesText) : 0,
        };
    }

    private static decimal Parse(string? text, bool required, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return required ? throw new DomainException($"Bitte {field} angeben.") : 0;
        }
        return AmountParser.ParseOrNull(text) ?? throw new DomainException($"{field}: „{text}“ ist keine gültige Zahl.");
    }

    private static string Format(decimal value, int decimals = 2) =>
        value == 0 ? "" : value.ToString("#,##0." + new string('#', decimals), MoneyFormat.Culture);
}
