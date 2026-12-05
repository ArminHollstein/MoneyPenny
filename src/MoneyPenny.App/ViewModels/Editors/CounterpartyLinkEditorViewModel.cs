using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.Application.Counterparties;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Speichert die Website (z. B. Kundenkonto mit den letzten Bestellungen) zu einem Empfänger.</summary>
public sealed partial class CounterpartyLinkEditorViewModel(CounterpartyLinkService links) : EditorViewModel
{
    public override string Title => "Website des Empfängers";
    public override double DialogWidth => 520;

    public string Counterparty { get; private set; } = "";

    [ObservableProperty]
    public partial string Url { get; set; } = "";

    public async Task InitializeAsync(string counterparty)
    {
        Counterparty = counterparty;
        Url = await links.GetUrlAsync(counterparty) ?? "";
        OnPropertyChanged(nameof(Counterparty));
    }

    protected override Task SaveCoreAsync() => links.SaveAsync(Counterparty, Url);
}
