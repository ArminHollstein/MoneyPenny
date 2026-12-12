using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Standmitteilung eines Vorsorgevertrags erfassen: Datum und Wert laut Anbieter. Die Differenz zum bisherigen Stand bucht
/// <see cref="PensionService"/> als Wertentwicklung.
/// </summary>
public sealed partial class PensionStatementEditorViewModel(PensionService pensions) : EditorViewModel
{
    private int _accountId;

    public override string Title => "Stand erfassen";
    public override string SaveButtonText => "_Erfassen";
    public override double DialogWidth => 560;

    public ObservableCollection<PensionStatementView> History { get; } = [];

    [ObservableProperty]
    public partial string AccountName { get; set; } = "";

    [ObservableProperty]
    public partial decimal CurrentValue { get; set; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string ValueText { get; set; } = "";

    /// <summary>Wertentwicklung, die sich aus der erfassten Mitteilung ergibt; <c>null</c>, solange nicht gespeichert.</summary>
    public decimal? Valuation { get; private set; }

    public async Task InitializeAsync(int accountId, string accountName, decimal currentValue)
    {
        _accountId = accountId;
        AccountName = accountName;
        CurrentValue = currentValue;
        ValueText = AmountParser.Format(currentValue);
        await ReloadHistoryAsync();
    }

    [RelayCommand]
    private async Task DeleteStatementAsync(PensionStatementView statement)
    {
        await pensions.DeleteStatementAsync(statement.CheckpointId);
        await ReloadHistoryAsync();
    }

    protected override async Task SaveCoreAsync()
    {
        if (!AmountParser.TryParse(ValueText, out var value))
        {
            throw new DomainException("Bitte den Wert laut Standmitteilung als Zahl eingeben.");
        }
        var date = Date.ToDateOnly() ?? throw new DomainException("Bitte das Datum der Standmitteilung angeben.");
        Valuation = await pensions.RecordStatementAsync(_accountId, date, value);
    }

    private async Task ReloadHistoryAsync()
    {
        History.Clear();
        foreach (var statement in await pensions.GetStatementsAsync(_accountId))
        {
            History.Add(statement);
        }
    }
}
