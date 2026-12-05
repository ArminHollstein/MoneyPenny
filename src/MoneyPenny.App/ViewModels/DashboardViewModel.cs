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
    public string AvailableTitle => $"Verfügbar im {DateTime.Today.ToString("MMMM", MoneyFormat.Culture)}";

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

    /// <summary>Kachel „Verfügbar“; <c>null</c> ohne Girokonto – dann zeigt die Kachel wie früher die Einnahmen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailable))]
    public partial AvailableMoney? Available { get; set; }

    public bool HasAvailable => Available is not null;

    [ObservableProperty]
    public partial string AvailableSummary { get; set; } = "";

    [ObservableProperty]
    public partial double AvailableSpentPercent { get; set; }

    [ObservableProperty]
    public partial string? AvailableToolTip { get; set; }

    /// <summary>"noch fällig bis 31.12.: … · frei …"; <c>null</c>, wenn bis Monatsende keine erkannte Ausgabe mehr kommt.</summary>
    [ObservableProperty]
    public partial string? UpcomingSummary { get; set; }

    /// <summary>"nach üblichen Ausgaben voraussichtlich ~ …"; <c>null</c>, wenn für eine Schätzung Daten fehlen.</summary>
    [ObservableProperty]
    public partial string? ForecastSummary { get; set; }

    [ObservableProperty]
    public partial int UncategorizedCount { get; set; }

    [ObservableProperty]
    public partial bool HasAccounts { get; set; } = true;

    protected override async Task LoadAsync()
    {
        var data = await dashboard.GetAsync(DateConversions.Today);
        var versus = VersusLabel(data.PreviousMonthRange);

        NetWorth = data.NetWorth;
        Assets = data.Assets;
        Liabilities = data.Liabilities;
        CurrentMonth = data.CurrentMonth;
        IncomeComparison = PeriodComparison.Of(data.CurrentMonth.Income, data.PreviousMonth.Income, higherIsGood: true, versus);
        ExpenseComparison = PeriodComparison.Of(data.CurrentMonth.Expenses, data.PreviousMonth.Expenses, higherIsGood: false, versus);
        LastFullMonth = data.LastFullMonth;
        SavingsRateText = MoneyFormat.Percent(data.LastFullMonth.SavingsRate);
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

    private void ShowAvailable(AvailableMoney? available, UpcomingPaymentList upcoming, VariableSpendingEstimate? variableSpending)
    {
        Available = available;
        if (available is null)
        {
            UpcomingSummary = null;
            ForecastSummary = null;
            return;
        }
        var today = DateConversions.Today;
        AvailableSummary = AvailableMoneyText.Summary(available);
        AvailableSpentPercent = AvailableMoneyText.SpentPercent(available);
        UpcomingSummary = UpcomingPaymentsText.Summary(upcoming, available.Current, today);
        ForecastSummary = variableSpending is null ? null : VariableSpendingText.Summary(available.Current, upcoming, variableSpending);
        AvailableToolTip = string.Join(Environment.NewLine + Environment.NewLine, new[]
        {
            AvailableMoneyText.ToolTip(available, new DateOnly(today.Year, today.Month, 1)),
            UpcomingPaymentsText.ToolTip(upcoming, today),
            variableSpending is null ? "" : VariableSpendingText.ToolTip(available.Current, upcoming, variableSpending),
            "Klick: Auswertungen › Abos & Verträge",
        }.Where(part => part.Length > 0));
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
