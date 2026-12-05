using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Application.Reports;

/// <summary>
/// Depot-Sankey eines Zeitraums (<see cref="DepotFlowBuilder"/>): ein Depot oder alle nicht archivierten, mit allen Vorgängen
/// und Kursen, damit der Bestand am Anfang stimmt.
/// </summary>
public sealed class DepotFlowService(IUnitOfWorkFactory uowFactory)
{
    /// <param name="depotId">Nur dieses Depot (auch archiviert); <c>null</c> = alle nicht archivierten.</param>
    /// <param name="to">Letzter Stichtag; nicht in der Zukunft.</param>
    /// <param name="levels">1 = Depotwert am Ende, 2 = je Gruppe, 3 = je Position (<see cref="DepotFlowBuilder.MaxLevels"/>).</param>
    /// <param name="groupOf">Gruppe eines Wertpapiers für Stufe 2, z. B. „ETFs“ oder „Gold“; die Oberfläche kennt die Anzeigenamen.</param>
    public async Task<DepotFlowGraph> GetAsync(DateOnly from, DateOnly to, int? depotId = null, int levels = 1,
        Func<Security, string>? groupOf = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var depots = (await uow.Investments.GetDepotsAsync(includeArchived: depotId is not null, ct))
            .Where(d => depotId is null || d.Id == depotId)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(d => new DepotFlowDepot(d.Id, d.Name))
            .ToList();
        var transactions = await uow.Investments.GetTransactionsAsync(depotId, ct);
        var prices = new PriceHistory(await uow.Investments.GetAllPricesAsync(ct));
        var securities = levels > 1
            ? (await uow.Investments.GetSecuritiesAsync(ct)).ToDictionary(s => s.Id,
                s => new DepotFlowSecurity(s.Id, s.Name, groupOf?.Invoke(s) ?? s.Type.ToString()))
            : null;
        return DepotFlowBuilder.Build(depots, transactions, prices, from, to, securities, levels);
    }
}
