using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Dashboard;

/// <param name="Balance">Kontostand einschließlich Vormerkungen.</param>
/// <param name="PendingAmount">Summe der Vormerkungen (Ausgaben negativ), in <paramref name="Balance"/> enthalten.</param>
public sealed record AccountBalance(int AccountId, string Name, string? BankName, AccountType Type, string? Color, decimal Balance,
    decimal PendingAmount = 0)
{
    public bool HasPending => PendingAmount != 0;
}

public sealed record DepotBalance(int DepotId, string Name, string? BankName, decimal MarketValue, decimal UnrealizedGain);

public sealed record DashboardData(
    decimal NetWorth,
    decimal Assets,
    decimal Liabilities,
    IReadOnlyList<AccountBalance> Accounts,
    CashflowSummary CurrentMonth,
    CashflowSummary PreviousMonth,
    IReadOnlyList<TransactionListItem> RecentTransactions,
    int UncategorizedCount)
{
    public IReadOnlyList<DepotBalance> Depots { get; init; } = [];

    /// <summary>Summe der Vorsorgeverträge – in <see cref="Assets"/> und <see cref="NetWorth"/> enthalten, aber bis zur Rente gebunden.</summary>
    public decimal Pension { get; init; }

    /// <summary>Zeitraum, aus dem <see cref="PreviousMonth"/> berechnet ist: der Vormonat bis zum selben Tag wie heute.</summary>
    public DateRange PreviousMonthRange { get; init; }

    /// <summary>Laufender Monat bis heute – Gegenstück zu <see cref="PreviousMonth"/>; ohne vorausdatierte Buchungen.</summary>
    public CashflowSummary CurrentMonthToDate { get; init; }

    /// <summary>Was vom Saldo der Girokonten zu Monatsbeginn noch da ist; <c>null</c> ohne Girokonto.</summary>
    public AvailableMoney? Available { get; init; }

    /// <summary>Einnahmen und Ausgaben des letzten vollständigen Monats – Grundlage der Sparquote.</summary>
    public CashflowSummary LastFullMonth { get; init; }

    /// <summary>Regelmäßige Ausgaben der Girokonten, die bis Monatsende noch kommen.</summary>
    public UpcomingPaymentList Upcoming { get; init; } = UpcomingPaymentList.Empty;

    /// <summary>Übliche variable Ausgaben der Girokonten bis Monatsende; <c>null</c> ohne Girokonto oder bei zu wenig Daten.</summary>
    public VariableSpendingEstimate? VariableSpending { get; init; }
}

public sealed class DashboardService(IUnitOfWorkFactory uowFactory)
{
    private const int RecentTransactionCount = 8;

    /// <summary>Zeitraum für die Erkennung regelmäßiger Zahlungen – genug für drei Jahresbeiträge.</summary>
    public const int RecurringLookbackYears = 3;

    public async Task<DashboardData> GetAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var accounts = await uow.Accounts.GetAllAsync(includeArchived: false, ct);
        var sums = await uow.Accounts.GetBalanceSumsAsync(ct);
        var pending = await uow.Accounts.GetPendingSumsAsync(ct);

        var balances = accounts
            .Select(a => new AccountBalance(a.Id, a.Name, a.Bank?.Name, a.Type, a.Color, a.OpeningBalance + sums.GetValueOrDefault(a.Id),
                pending.GetValueOrDefault(a.Id)))
            .ToList();
        var depots = await GetDepotBalancesAsync(uow, today, ct);
        var assets = balances.Where(b => !b.Type.IsLiability()).Sum(b => b.Balance) + depots.Sum(d => d.MarketValue);
        var liabilities = -balances.Where(b => b.Type.IsLiability()).Sum(b => b.Balance);

        var thisMonth = DateRange.Month(today.Year, today.Month);
        var previousMonth = DateRange.PreviousMonthToDate(today);
        var monthStart = thisMonth.From!.Value;
        var lastFullMonth = DateRange.Month(monthStart.AddMonths(-1).Year, monthStart.AddMonths(-1).Month);

        var forecast = await GetMonthEndForecastAsync(uow, accounts, today, ct);
        var mapper = new TransactionListItemMapper(new CategoryHierarchy(await uow.Categories.GetAllAsync(ct)));
        return new DashboardData(
            NetWorth: assets - liabilities,
            Assets: assets,
            Liabilities: liabilities,
            Accounts: balances,
            CurrentMonth: CashflowCalculator.Summarize(await uow.Transactions.GetCashflowItemsAsync(thisMonth, ct)),
            PreviousMonth: CashflowCalculator.Summarize(await uow.Transactions.GetCashflowItemsAsync(previousMonth, ct)),
            RecentTransactions: (await uow.Transactions.GetRecentAsync(RecentTransactionCount, ct)).Select(t => mapper.Map(t)).ToList(),
            UncategorizedCount: (await uow.Transactions.GetUncategorizedRegularAsync(ct)).Count(t => t.Account is not { IsArchived: true }))
        {
            Depots = depots,
            Pension = balances.Where(b => b.Type.IsPension()).Sum(b => b.Balance),
            PreviousMonthRange = previousMonth,
            CurrentMonthToDate = CashflowCalculator.Summarize(await uow.Transactions.GetCashflowItemsAsync(new DateRange(monthStart, today), ct)),
            Available = await GetAvailableMoneyAsync(uow, accounts, balances, monthStart, ct),
            Upcoming = forecast.Upcoming,
            VariableSpending = forecast.VariableSpending,
            LastFullMonth = CashflowCalculator.Summarize(await uow.Transactions.GetCashflowItemsAsync(lastFullMonth, ct)),
        };
    }

    /// <summary>
    /// Girokonten: Saldo am Tag vor <paramref name="monthStart"/> (bei Eröffnung im laufenden Monat der Anfangssaldo), heutiger
    /// Saldo wie unter „Kontostände“ und alle Bewegungen seit Monatsbeginn – auch vorausdatierte, die der Saldo ebenfalls enthält.
    /// </summary>
    private static async Task<AvailableMoney?> GetAvailableMoneyAsync(IUnitOfWork uow, IReadOnlyList<Account> accounts,
        IReadOnlyList<AccountBalance> balances, DateOnly monthStart, CancellationToken ct)
    {
        var checking = accounts.Where(a => a.Type == AccountType.Checking).ToDictionary(a => a.Id);
        if (checking.Count == 0)
        {
            return null;
        }
        var balanceEntries = await uow.Accounts.GetAllBalanceEntriesAsync(ct);
        var available = balances.Where(b => checking.ContainsKey(b.AccountId))
            .Select(b => new AvailableMoneyAccount(b.AccountId, b.Name,
                BalanceCalculator.BalanceAt(checking[b.AccountId], balanceEntries.GetValueOrDefault(b.AccountId, []), monthStart.AddDays(-1)),
                b.Balance))
            .ToList();

        var sinceMonthStart = new DateRange(monthStart, null);
        bool CountsFor(int accountId, DateOnly date) => checking.TryGetValue(accountId, out var account) && !account.IsBeforeOpening(date);
        var entries = (await uow.Transactions.GetReportEntriesAsync(sinceMonthStart, ct)).Where(e => CountsFor(e.AccountId, e.Date));
        var excluded = (await uow.Transactions.GetExcludedBookingsAsync(sinceMonthStart, ct)).Where(e => CountsFor(e.AccountId, e.Date));
        return AvailableMoneyCalculator.Calculate(available, entries, excluded, await uow.LoadClassifierAsync(ct));
    }

    private sealed record MonthEndForecast(UpcomingPaymentList Upcoming, VariableSpendingEstimate? VariableSpending);

    /// <summary>
    /// Hochrechnung bis Monatsende für die Girokonten. Erkennung wie unter „Abos &amp; Verträge“ (ohne Vormerkungen), dazu die
    /// abgehenden Umbuchungen und Wertpapierkäufe als Sparraten – beides gemeinsam, damit der Datenstand eines Kontos die letzte
    /// Buchung jeder Art ist und eine eingestellte Sparrate als beendet gilt. Die variablen Ausgaben lassen die Buchungen
    /// erkannter Zahlungen aus, sonst zählten sie doppelt.
    /// </summary>
    private static async Task<MonthEndForecast> GetMonthEndForecastAsync(IUnitOfWork uow, IReadOnlyList<Account> accounts, DateOnly today,
        CancellationToken ct)
    {
        var checking = accounts.Where(a => a.Type == AccountType.Checking).Select(a => a.Id).ToHashSet();
        if (checking.Count == 0)
        {
            return new MonthEndForecast(UpcomingPaymentList.Empty, null);
        }
        var range = new DateRange(today.AddYears(-RecurringLookbackYears), today);
        var regular = (await uow.Transactions.GetReportEntriesAsync(range, ct)).Where(e => !e.IsPending && checking.Contains(e.AccountId)).ToList();
        var savings = RecurringTransferEntries.From(await uow.Transactions.GetExcludedBookingsAsync(range, ct), checking,
            accounts.ToDictionary(a => a.Id, a => a.Name)).ToList();

        var recurring = RecurringDetector.Detect(regular.Concat(savings), today);
        var recurringIds = recurring.SelectMany(r => r.TransactionIds).ToHashSet();
        return new MonthEndForecast(
            UpcomingPayments.UntilMonthEnd(recurring, today, savings.Select(e => e.TransactionId).ToHashSet()),
            VariableSpendingForecast.Estimate(regular, await uow.LoadClassifierAsync(ct), recurringIds, today));
    }

    private static async Task<List<DepotBalance>> GetDepotBalancesAsync(IUnitOfWork uow, DateOnly today, CancellationToken ct)
    {
        var depots = await uow.Investments.GetDepotsAsync(includeArchived: false, ct);
        if (depots.Count == 0)
        {
            return [];
        }
        var transactions = await uow.Investments.GetTransactionsAsync(ct: ct);
        var prices = await uow.Investments.GetLatestPricesAsync(today, ct);
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).ToDictionary(s => s.Id);
        return depots.Select(d =>
        {
            var summary = DepotValuation.Valuate(d, transactions.Where(t => t.DepotId == d.Id).ToList(), prices, securities, today);
            return new DepotBalance(d.Id, d.Name, d.Bank?.Name, summary.MarketValue, summary.UnrealizedGain);
        }).ToList();
    }
}
