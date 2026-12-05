using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed record CheckpointRow(int Id, DateOnly Date, decimal StatementBalance, decimal CalculatedBalance, decimal Difference, string? Note)
{
    public bool IsBalanced => Difference == 0;
}

/// <summary>Saldenabgleich: Kontostand laut Auszug erfassen und mit dem berechneten Saldo vergleichen.</summary>
public sealed partial class CheckpointEditorViewModel(AccountService accounts) : EditorViewModel
{
    private int _accountId;

    public override string Title => "Saldo abgleichen";
    public override string SaveButtonText => "Ab_gleichen";
    public override double DialogWidth => 560;

    public ObservableCollection<CheckpointRow> History { get; } = [];

    [ObservableProperty]
    public partial string AccountName { get; set; } = "";

    [ObservableProperty]
    public partial decimal CurrentBalance { get; set; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string StatementBalanceText { get; set; } = "";

    [ObservableProperty]
    public partial string? Note { get; set; }

    public ReconciliationResult? Result { get; private set; }

    public async Task InitializeAsync(int accountId, string accountName, decimal currentBalance)
    {
        _accountId = accountId;
        AccountName = accountName;
        CurrentBalance = currentBalance;
        StatementBalanceText = AmountParser.Format(currentBalance);
        await ReloadHistoryAsync();
    }

    [RelayCommand]
    private async Task DeleteCheckpointAsync(CheckpointRow row)
    {
        await accounts.DeleteCheckpointAsync(row.Id);
        await ReloadHistoryAsync();
    }

    protected override async Task SaveCoreAsync()
    {
        if (!AmountParser.TryParse(StatementBalanceText, out var statement))
        {
            throw new DomainException("Bitte den Kontostand laut Auszug als Zahl eingeben.");
        }
        var date = Date.ToDateOnly() ?? throw new DomainException("Bitte das Datum des Kontoauszugs angeben.");
        Result = await accounts.AddCheckpointAsync(_accountId, date, statement, Note);
    }

    private async Task ReloadHistoryAsync()
    {
        History.Clear();
        foreach (var c in await accounts.GetCheckpointsAsync(_accountId))
        {
            History.Add(new CheckpointRow(c.Checkpoint.Id, c.Checkpoint.Date, c.Checkpoint.StatementBalance,
                c.Reconciliation.CalculatedBalance, c.Reconciliation.Difference, c.Checkpoint.Note));
        }
    }
}
