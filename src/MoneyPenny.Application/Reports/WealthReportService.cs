using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Reports;

/// <summary>Vermögensverlauf aus Konten und Depots sowie Depot-Wertentwicklung und Dividenden in einem Zeitraum.</summary>
public sealed class WealthReportService(IUnitOfWorkFactory uowFactory)
{
    /// <param name="to">Letzter Stichtag; nicht in der Zukunft, sonst zählen Buchungen mit, die noch nicht stattgefunden haben.</param>
    /// <param name="accountIds">Nur diese Konten und die Depots, die über sie abgerechnet werden; <c>null</c> = alle.</param>
    public async Task<WealthReport> GetWealthAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var accounts = (await uow.Accounts.GetAllAsync(includeArchived: true, ct)).Where(a => accountIds is null || accountIds.Contains(a.Id)).ToList();
        var entries = await uow.Accounts.GetAllBalanceEntriesAsync(ct);
        var depots = (await uow.Investments.GetDepotsAsync(includeArchived: false, ct))
            .Where(d => accountIds is null || accountIds.Contains(d.SettlementAccountId))
            .ToList();
        var depotIds = depots.Select(d => d.Id).ToHashSet();
        var transactions = (await uow.Investments.GetTransactionsAsync(ct: ct)).Where(t => depotIds.Contains(t.DepotId)).ToList();
        var prices = new PriceHistory(await uow.Investments.GetAllPricesAsync(ct));

        var dates = ValuationSchedule.Dates(from, to);
        if (dates.Count == 0)
        {
            return new WealthReport([], false, [], []);
        }
        var before = from.AddDays(-1);

        var accountSeries = accounts.Select(a =>
        {
            var accountEntries = entries.GetValueOrDefault(a.Id) ?? [];
            return new WealthSeries(a.Name, a.Type, a.Color, BalanceHistory.BalanceAt(a, accountEntries, before),
                dates.Select(d => BalanceHistory.BalanceAt(a, accountEntries, d)).ToList());
        });
        var depotSeries = depots.Select(d =>
        {
            var depotTransactions = transactions.Where(t => t.DepotId == d.Id).ToList();
            return new WealthSeries(d.Name, null, null, DepotHistory.ValueAt(depotTransactions, prices, before).MarketValue,
                dates.Select(date => DepotHistory.ValueAt(depotTransactions, prices, date).MarketValue).ToList());
        });

        return new WealthReport(
            dates,
            ValuationSchedule.IsDaily(from, to),
            accountSeries.Concat(depotSeries).Where(s => s.Start != 0 || s.Values.Any(v => v != 0)).ToList(),
            await ValueByAssetClassAsync(uow, transactions, prices, to, ct));
    }

    /// <param name="to">Letzter Stichtag; nicht in der Zukunft.</param>
    /// <param name="depotId">Nur dieses Depot; <c>null</c> = alle nicht archivierten.</param>
    /// <param name="today">Stichtag der Dividendenprognose – sie schaut immer von heute nach vorn, unabhängig vom Zeitraum.</param>
    public async Task<DepotReport> GetDepotReportAsync(DateOnly from, DateOnly to, int? depotId, DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var transactions = await uow.Investments.GetTransactionsAsync(depotId, ct);
        if (depotId is null)
        {
            var activeDepotIds = (await uow.Investments.GetDepotsAsync(includeArchived: false, ct)).Select(d => d.Id).ToHashSet();
            transactions = transactions.Where(t => activeDepotIds.Contains(t.DepotId)).ToList();
        }
        if (transactions.Count == 0)
        {
            return DepotReport.Empty;
        }

        var prices = new PriceHistory(await uow.Investments.GetAllPricesAsync(ct));
        var history = ValuationSchedule.Dates(from, to).Select(date => DepotHistory.ValueAt(transactions, prices, date)).ToList();

        return new DepotReport(
            true,
            history,
            ValuationSchedule.IsDaily(from, to),
            history.Count == 0 ? null : DepotHistory.ChangeBetween(transactions, prices, from, to),
            DividendStatistics.ByYear(transactions).Where(d => d.Year >= from.Year && d.Year <= to.Year).ToList(),
            DividendStatistics.Between(transactions, from, to),
            DividendStatistics.ForecastNextTwelveMonths(transactions, today))
        {
            TimeWeighted = TimeWeightedReturn.Calculate(transactions, prices, from, to),
        };
    }

    private static async Task<IReadOnlyList<AssetClassValue>> ValueByAssetClassAsync(IUnitOfWork uow,
        IReadOnlyCollection<SecurityTransaction> transactions, PriceHistory prices, DateOnly asOf, CancellationToken ct)
    {
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).ToDictionary(s => s.Id);
        return PortfolioCalculator.Calculate(transactions, asOf).Values
            .Where(p => p.IsOpen && securities.ContainsKey(p.SecurityId))
            .GroupBy(p => securities[p.SecurityId].AssetClass)
            .Select(g => new AssetClassValue(g.Key, g.Sum(p => DepotHistory.MarketValue(p, prices, asOf))))
            .OrderByDescending(v => v.Value)
            .ToList();
    }
}
