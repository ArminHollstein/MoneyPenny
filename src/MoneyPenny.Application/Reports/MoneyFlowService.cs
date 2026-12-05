using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Reports;

/// <summary>
/// Geldfluss eines Zeitraums für das Sankey-Diagramm (<see cref="MoneyFlowBuilder"/>): Salden je Konto vor Beginn und am Ende,
/// reguläre Buchungen nach Kategorie, Umbuchungen und Wertpapierhandel. Archivierte Konten und Konten, die erst nach dem
/// Zeitraum beginnen, zählen nicht. Buchungen vor dem Anfangsdatum eines Kontos bleiben wie im Saldo außen vor.
/// </summary>
public sealed class MoneyFlowService(IUnitOfWorkFactory uowFactory)
{
    /// <param name="accountIds">Nur diese Konten; <c>null</c> = alle nicht archivierten.</param>
    /// <param name="onlyMovements">Anfangs- und Endbestand weglassen.</param>
    /// <param name="maxCategoryLevels">Höchstens so viele Ebenen des Ausgabenbaums; <c>null</c> = alle.</param>
    /// <param name="includeCounterparties">Hinter den Ausgabenkategorien ihre Gegenseiten zeigen.</param>
    public async Task<MoneyFlowGraph> GetAsync(DateOnly from, DateOnly to, IReadOnlySet<int>? accountIds = null, bool onlyMovements = false,
        int? maxCategoryLevels = null, bool includeCounterparties = false, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var all = await uow.Accounts.GetAllAsync(includeArchived: true, ct);
        var accounts = all.Where(a => !a.IsArchived && a.OpeningDate <= to && (accountIds is null || accountIds.Contains(a.Id))).ToList();
        var byId = accounts.ToDictionary(a => a.Id);
        var balanceEntries = await uow.Accounts.GetAllBalanceEntriesAsync(ct);

        var range = new DateRange(from, to);
        var entries = (await uow.Transactions.GetReportEntriesAsync(range, ct))
            .Where(e => byId.TryGetValue(e.AccountId, out var account) && !account.IsBeforeOpening(e.Date))
            .ToList();
        var excluded = (await uow.Transactions.GetExcludedBookingsAsync(range, ct))
            .Where(e => byId.TryGetValue(e.AccountId, out var account) && !account.IsBeforeOpening(e.Date))
            .ToList();

        var flowAccounts = accounts.Select(a =>
        {
            var accountEntries = balanceEntries.GetValueOrDefault(a.Id, []);
            return new MoneyFlowAccount(a.Id, a.Name, a.Color, BalanceCalculator.BalanceAt(a, accountEntries, from.AddDays(-1)),
                BalanceCalculator.BalanceAt(a, accountEntries, to));
        }).ToList();
        return MoneyFlowBuilder.Build(flowAccounts, entries, excluded, await uow.LoadClassifierAsync(ct),
            all.ToDictionary(a => a.Id, a => a.Name), onlyMovements, maxCategoryLevels, includeCounterparties);
    }
}
