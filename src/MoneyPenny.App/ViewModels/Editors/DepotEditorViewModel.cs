using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class DepotEditorViewModel(DepotService depots, BankService banks, LookupService lookup) : EditorViewModel
{
    private int? _id;

    public override string Title => _id is null ? "Neues Depot" : "Depot bearbeiten";
    public override double DialogWidth => 480;

    public List<Option<int?>> Banks { get; } = [];
    public List<AccountOption> Accounts { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial Option<int?>? SelectedBank { get; set; }

    [ObservableProperty]
    public partial string? DepotNumber { get; set; }

    [ObservableProperty]
    public partial AccountOption? SettlementAccount { get; set; }

    public async Task InitializeAsync(int? depotId)
    {
        _id = depotId;
        Banks.Add(new Option<int?>(null, "Keine Bank"));
        Banks.AddRange((await banks.GetAllAsync()).Select(b => new Option<int?>(b.Id, b.Name)));
        var depot = depotId is { } id ? (await depots.GetAllAsync(includeArchived: true)).FirstOrDefault(d => d.Id == id) : null;
        Accounts.AddRange(await lookup.GetAccountsInUseAsync(depot?.SettlementAccountId));
        SelectedBank = Banks.Skip(1).FirstOrDefault() ?? Banks[0];
        SettlementAccount = Accounts.FirstOrDefault(a => a.Type == Domain.Banking.AccountType.Checking) ?? Accounts.FirstOrDefault();

        if (depot is not null)
        {
            Name = depot.Name;
            SelectedBank = Banks.FirstOrDefault(b => b.Value == depot.BankId) ?? Banks[0];
            DepotNumber = depot.DepotNumber;
            SettlementAccount = Accounts.FirstOrDefault(a => a.Id == depot.SettlementAccountId);
        }
        else
        {
            Name = "Depot";
        }
        OnPropertyChanged(nameof(Title));
    }

    protected override Task SaveCoreAsync() => depots.SaveAsync(new DepotDraft(_id, Name, SelectedBank?.Value, DepotNumber,
        SettlementAccount?.Id ?? throw new DomainException("Bitte ein Verrechnungskonto auswählen.")));
}
