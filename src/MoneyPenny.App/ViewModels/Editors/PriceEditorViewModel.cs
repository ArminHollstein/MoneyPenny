using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Kurs eines Wertpapiers manuell erfassen, mit Kurshistorie.</summary>
public sealed partial class PriceEditorViewModel(SecurityService securities) : EditorViewModel
{
    private int _securityId;

    public override string Title => "Kurs erfassen";
    public override double DialogWidth => 460;

    public ObservableCollection<SecurityPrice> History { get; } = [];

    [ObservableProperty]
    public partial string SecurityName { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? Date { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string PriceText { get; set; } = "";

    public async Task InitializeAsync(int securityId)
    {
        _securityId = securityId;
        SecurityName = (await securities.GetAsync(securityId))?.Name ?? "";
        await ReloadAsync();
        if (History.FirstOrDefault() is { } latest)
        {
            PriceText = latest.Price.ToString("#,##0.00##", MoneyFormat.Culture);
        }
    }

    [RelayCommand]
    private async Task DeletePriceAsync(SecurityPrice price)
    {
        await securities.DeletePriceAsync(price.Id);
        await ReloadAsync();
    }

    protected override Task SaveCoreAsync() => securities.SavePriceAsync(_securityId,
        Date.ToDateOnly() ?? throw new DomainException("Bitte ein Datum angeben."),
        AmountParser.ParseOrNull(PriceText) ?? throw new DomainException("Bitte einen gültigen Kurs angeben."));

    private async Task ReloadAsync()
    {
        History.Clear();
        foreach (var price in (await securities.GetPricesAsync(_securityId)).Take(20))
        {
            History.Add(price);
        }
    }
}
