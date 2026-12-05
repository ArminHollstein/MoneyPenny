using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

public sealed class DepotService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<Depot>> GetAllAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.GetDepotsAsync(includeArchived, ct);
    }

    /// <summary>Bewertete Depots zum Stichtag, mit Positionen und Kennzahlen.</summary>
    public async Task<IReadOnlyList<DepotSummary>> GetSummariesAsync(DateOnly asOf, bool includeArchived = false, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var depots = await uow.Investments.GetDepotsAsync(includeArchived, ct);
        var transactions = await uow.Investments.GetTransactionsAsync(ct: ct);
        var prices = await uow.Investments.GetLatestPricesAsync(asOf, ct);
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).ToDictionary(s => s.Id);
        var allPrices = await uow.Investments.GetAllPricesAsync(ct);
        var previous = PreviousPrices(allPrices, asOf);
        var history = new PriceHistory(allPrices);

        return depots
            .Select(d => DepotValuation.Valuate(d, transactions.Where(t => t.DepotId == d.Id).ToList(), prices, securities, asOf, previous, history))
            .ToList();
    }

    private static Dictionary<int, PricePoint> PreviousPrices(IEnumerable<SecurityPrice> allPrices, DateOnly asOf) =>
        allPrices
            .GroupBy(p => p.SecurityId)
            .Select(g => (g.Key, Previous: PriceSeries.Previous(PriceSeries.Daily(g), asOf)))
            .Where(x => x.Previous is not null)
            .ToDictionary(x => x.Key, x => x.Previous!.Value);

    /// <summary>Tageskurse eines Wertpapiers und die Käufe/Verkäufe im Depot – für den Kursverlauf einer Position.</summary>
    public async Task<PriceChartData> GetPriceChartAsync(int depotId, int securityId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var prices = PriceSeries.Daily(await uow.Investments.GetPricesAsync(securityId, ct));
        var trades = (await uow.Investments.GetTransactionsAsync(depotId, ct))
            .Where(t => t.SecurityId == securityId && t.Price > 0
                        && t.Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell
                            or SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut)
            .OrderBy(t => t.Date)
            .Select(t => new PriceChartTrade(t.Date, t.Price, t.Quantity, t.Type))
            .ToList();
        return new PriceChartData(prices, trades);
    }

    /// <summary>Transaktionen und Kurse einer Wertpapierart im Depot – für den Wertverlauf einer Positionsgruppe.</summary>
    public async Task<DepotGroupHistory> GetGroupHistoryAsync(int depotId, SecurityType type, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var securityIds = (await uow.Investments.GetSecuritiesAsync(ct)).Where(s => s.Type == type).Select(s => s.Id).ToHashSet();
        var transactions = (await uow.Investments.GetTransactionsAsync(depotId, ct))
            .Where(t => t.SecurityId is { } id && securityIds.Contains(id))
            .ToList();
        var prices = (await uow.Investments.GetAllPricesAsync(ct)).Where(p => securityIds.Contains(p.SecurityId));
        return new DepotGroupHistory(transactions, new PriceHistory(prices));
    }

    public async Task<int> SaveAsync(DepotDraft draft, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException("Bitte einen Namen für das Depot angeben.");
        }

        await using var uow = uowFactory.Create();
        _ = await uow.Accounts.FindAsync(draft.SettlementAccountId, ct) ?? throw new DomainException("Bitte ein Verrechnungskonto auswählen.");
        var depot = draft.Id is { } id
            ? await uow.Investments.FindDepotAsync(id, ct) ?? throw new DomainException("Das Depot existiert nicht mehr.")
            : new Depot { SortOrder = int.MaxValue };

        depot.Name = draft.Name.Trim();
        depot.BankId = draft.BankId;
        depot.DepotNumber = string.IsNullOrWhiteSpace(draft.DepotNumber) ? null : draft.DepotNumber.Trim();
        depot.SettlementAccountId = draft.SettlementAccountId;
        if (draft.Id is null)
        {
            uow.Investments.AddDepot(depot);
        }
        await uow.SaveChangesAsync(ct);
        return depot.Id;
    }

    public async Task SetArchivedAsync(int id, bool archived, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var depot = await uow.Investments.FindDepotAsync(id, ct) ?? throw new DomainException("Das Depot existiert nicht mehr.");
        depot.IsArchived = archived;
        await uow.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindDepotAsync(id, ct) is not { } depot)
        {
            return;
        }
        if (await uow.Investments.DepotHasTransactionsAsync(id, ct))
        {
            throw new DomainException($"„{depot.Name}“ enthält Transaktionen. Archiviere das Depot stattdessen.");
        }
        foreach (var plan in await uow.Investments.GetSavingsPlansAsync(id, ct))
        {
            uow.Investments.RemoveSavingsPlan(plan);
        }
        uow.Investments.RemoveDepot(depot);
        await uow.SaveChangesAsync(ct);
    }
}
