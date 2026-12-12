using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.App.ViewModels;

public sealed partial class DashboardViewModel(
    DashboardService dashboard,
    EditorLauncher editors,
    AppNavigator navigator,
    Infrastructure.Receipts.ReceiptInbox receiptInbox,
    AppSettingsStore settings,
    DialogService dialogs) : PageViewModel(dialogs)
{
    /// <summary>Neue Bons im überwachten Ordner – Hinweiskarte mit „Prüfen“.</summary>
    public Infrastructure.Receipts.ReceiptInbox ReceiptInbox => receiptInbox;

    [RelayCommand]
    private Task ReviewReceiptsAsync() => receiptInbox.ReviewAsync();

    public ObservableCollection<AccountBalance> Accounts { get; } = [];
    public ObservableCollection<DepotBalance> Depots { get; } = [];
    public ObservableCollection<TransactionListItem> RecentTransactions { get; } = [];

    public string Greeting => DateTime.Now.Hour switch
    {
        < 11 => "Guten Morgen",
        < 18 => "Guten Tag",
        _ => "Guten Abend",
    };

    public string TodayText => DateTime.Today.ToString("dddd, d. MMMM yyyy", MoneyFormat.Culture);
    public string MonthName => DateTime.Today.ToString("MMMM yyyy", MoneyFormat.Culture);
    public string LastFullMonthName => DateTime.Today.AddMonths(-1).ToString("MMMM yyyy", MoneyFormat.Culture);
    public string AvailableTitle => "Verfügbar";

    [ObservableProperty]
    public partial decimal NetWorth { get; set; }

    [ObservableProperty]
    public partial decimal Assets { get; set; }

    [ObservableProperty]
    public partial decimal Liabilities { get; set; }

    [ObservableProperty]
    public partial CashflowSummary CurrentMonth { get; set; }

    [ObservableProperty]
    public partial PeriodComparison? IncomeComparison { get; set; }

    [ObservableProperty]
    public partial PeriodComparison? ExpenseComparison { get; set; }

    [ObservableProperty]
    public partial string SavingsRateText { get; set; } = "–";

    [ObservableProperty]
    public partial CashflowSummary LastFullMonth { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<BreakdownRow> NetWorthToolTip { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<BreakdownRow> IncomeToolTip { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<BreakdownRow> ExpenseToolTip { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<BreakdownRow> SavingsRateToolTip { get; set; } = [];

    /// <summary>Kachel „Verfügbar“; <c>null</c> ohne Girokonto – dann zeigt die Kachel wie früher die Einnahmen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailable))]
    public partial AvailableMoney? Available { get; set; }

    public bool HasAvailable => Available is not null;

    /// <summary>Wertezeilen der Kachel und Rechnung im Tooltip; <c>null</c> ohne Girokonto.</summary>
    [ObservableProperty]
    public partial AvailableTile? AvailableTile { get; set; }

    [ObservableProperty]
    public partial int UncategorizedCount { get; set; }

    [ObservableProperty]
    public partial bool HasAccounts { get; set; } = true;

    /// <summary>Summe der Vorsorgeverträge; 0 blendet die Angabe in der Kachel aus.</summary>
    [ObservableProperty]
    public partial decimal Pension { get; set; }

    /// <summary>„davon Altersvorsorge“ oder, wenn sie laut Einstellungen nicht mitzählt, „Altersvorsorge (nicht enthalten)“.</summary>
    [ObservableProperty]
    public partial string PensionLabel { get; set; } = "";

    protected override async Task LoadAsync()
    {
        var data = await dashboard.GetAsync(DateConversions.Today);
        var versus = VersusLabel(data.PreviousMonthRange);

        var includePension = settings.Current.PensionInNetWorth;
        var excludedPension = includePension ? 0 : data.Pension;
        NetWorth = data.NetWorth - excludedPension;
        Assets = data.Assets - excludedPension;
        Pension = data.Pension;
        PensionLabel = includePension ? "davon Altersvorsorge" : "Altersvorsorge (nicht enthalten)";
        Liabilities = data.Liabilities;
        CurrentMonth = data.CurrentMonth;
        IncomeComparison = PeriodComparison.Of(data.CurrentMonthToDate.Income, data.PreviousMonth.Income, higherIsGood: true, versus);
        ExpenseComparison = PeriodComparison.Of(data.CurrentMonthToDate.Expenses, data.PreviousMonth.Expenses, higherIsGood: false, versus);
        LastFullMonth = data.LastFullMonth;
        SavingsRateText = MoneyFormat.Percent(data.LastFullMonth.SavingsRate);
        ShowToolTips(data);
        ShowAvailable(data.Available, data.Upcoming, data.VariableSpending);
        UncategorizedCount = data.UncategorizedCount;
        HasAccounts = data.Accounts.Count > 0;

        Replace(Accounts, data.Accounts);
        Replace(Depots, data.Depots);
        Replace(RecentTransactions, data.RecentTransactions);
        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(MonthName));
        OnPropertyChanged(nameof(LastFullMonthName));
        OnPropertyChanged(nameof(AvailableTitle));
    }

    private void ShowToolTips(DashboardData data)
    {
        var today = DateConversions.Today;
        NetWorthToolTip = DashboardToolTips.NetWorth(data.Accounts, data.Depots, settings.Current.PensionInNetWorth);
        IncomeToolTip = DashboardToolTips.MonthComparison("Einnahmen",
            new(data.CurrentMonth.Income, data.CurrentMonthToDate.Income, data.PreviousMonth.Income), data.PreviousMonthRange, today,
            higherIsGood: true);
        ExpenseToolTip = DashboardToolTips.MonthComparison("Ausgaben",
            new(data.CurrentMonth.Expenses, data.CurrentMonthToDate.Expenses, data.PreviousMonth.Expenses), data.PreviousMonthRange, today,
            higherIsGood: false);
        SavingsRateToolTip = DashboardToolTips.SavingsRate(data.LastFullMonth, LastFullMonthName);
    }

    private void ShowAvailable(AvailableMoney? available, UpcomingPaymentList upcoming, VariableSpendingEstimate? variableSpending)
    {
        Available = available;
        AvailableTile = available is null ? null : AvailableTile.Build(available, upcoming, variableSpending, DateConversions.Today);
    }

    /// <summary>"ggü. 1.–23. Okt." – der Vormonat wird nur bis zum selben Tag verglichen.</summary>
    private static string VersusLabel(DateRange previousMonth)
    {
        var month = previousMonth.From!.Value.ToString("MMM", MoneyFormat.Culture).TrimEnd('.');
        return $"ggü. {previousMonth.From.Value.Day}.–{previousMonth.To!.Value.Day}. {month}.";
    }

    [RelayCommand]
    private async Task NewTransactionAsync()
    {
        if (await editors.NewTransactionAsync())
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task NewTransferAsync()
    {
        if (await editors.NewTransferAsync())
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task CreateFirstAccountAsync()
    {
        if (await editors.EditAccountAsync(null))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private async Task EditTransactionAsync(TransactionListItem? item)
    {
        if (item is not null && await editors.EditTransactionAsync(item.Id))
        {
            await RunAsync(LoadAsync);
        }
    }

    [RelayCommand]
    private void OpenAccount(AccountBalance account) => navigator.ShowTransactions(account.AccountId);

    [RelayCommand]
    private void OpenDepots() => navigator.ShowDepots();

    /// <summary>
    /// Abos &amp; Verträge über denselben Zeitraum, den die Kachel für die Erkennung nutzt; bei genau einem Girokonto nur dieses.
    /// </summary>
    [RelayCommand]
    private void OpenRecurring()
    {
        var today = DateConversions.Today;
        var singleAccount = Available?.Accounts is [var only] ? only.Name : null;
        navigator.ShowRecurringReport(new DateRange(today.AddYears(-DashboardService.RecurringLookbackYears), today), singleAccount);
    }

    [RelayCommand]
    private void ShowAllTransactions() => navigator.ShowTransactions();

    [RelayCommand]
    private void ShowUncategorized() => navigator.ShowTransactions(onlyUncategorized: true);

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
