using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Data.Repositories;

internal sealed class InvestmentRepository(MoneyPennyDbContext db) : IInvestmentRepository
{
    public Task<List<Depot>> GetDepotsAsync(bool includeArchived, CancellationToken ct = default) =>
        db.Depots.Include(d => d.Bank).Include(d => d.SettlementAccount)
            .Where(d => includeArchived || !d.IsArchived)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name)
            .ToListAsync(ct);

    public Task<Depot?> FindDepotAsync(int id, CancellationToken ct = default) =>
        db.Depots.Include(d => d.Bank).Include(d => d.SettlementAccount).FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<bool> DepotHasTransactionsAsync(int depotId, CancellationToken ct = default) =>
        db.SecurityTransactions.AnyAsync(t => t.DepotId == depotId, ct);

    public void AddDepot(Depot depot) => db.Depots.Add(depot);

    public void RemoveDepot(Depot depot) => db.Depots.Remove(depot);

    public Task<List<Security>> GetSecuritiesAsync(CancellationToken ct = default) => db.Securities.OrderBy(s => s.Name).ToListAsync(ct);

    public Task<Security?> FindSecurityAsync(int id, CancellationToken ct = default) => db.Securities.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<Security?> FindSecurityByIsinAsync(string isin, CancellationToken ct = default) =>
        db.Securities.FirstOrDefaultAsync(s => s.Isin == isin, ct);

    public async Task<bool> SecurityInUseAsync(int securityId, CancellationToken ct = default) =>
        await db.SecurityTransactions.AnyAsync(t => t.SecurityId == securityId, ct)
        || await db.SavingsPlans.AnyAsync(p => p.SecurityId == securityId, ct);

    public void AddSecurity(Security security) => db.Securities.Add(security);

    public void RemoveSecurity(Security security) => db.Securities.Remove(security);

    public Task<List<SecurityTransaction>> GetTransactionsAsync(int? depotId = null, CancellationToken ct = default) =>
        db.SecurityTransactions.Include(t => t.Security)
            .Where(t => depotId == null || t.DepotId == depotId)
            .ToListAsync(ct);

    public Task<SecurityTransaction?> FindTransactionAsync(int id, CancellationToken ct = default) =>
        db.SecurityTransactions.Include(t => t.Security)
            .Include(t => t.CashTransaction).ThenInclude(c => c!.Splits)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<SecurityTransaction?> FindByCashTransactionAsync(int cashTransactionId, CancellationToken ct = default) =>
        db.SecurityTransactions.FirstOrDefaultAsync(t => t.CashTransactionId == cashTransactionId, ct);

    public void AddTransaction(SecurityTransaction transaction) => db.SecurityTransactions.Add(transaction);

    public void RemoveTransaction(SecurityTransaction transaction) => db.SecurityTransactions.Remove(transaction);

    public async Task<Dictionary<int, SecurityPrice>> GetLatestPricesAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var prices = await db.SecurityPrices.Where(p => p.Date <= asOf).ToListAsync(ct);
        return prices.GroupBy(p => p.SecurityId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Date).ThenByDescending(p => p.Source == PriceSource.Manual).First());
    }

    public Task<List<SecurityPrice>> GetPricesAsync(int securityId, CancellationToken ct = default) =>
        db.SecurityPrices.Where(p => p.SecurityId == securityId).OrderByDescending(p => p.Date).ToListAsync(ct);

    public Task<List<SecurityPrice>> GetAllPricesAsync(CancellationToken ct = default) => db.SecurityPrices.ToListAsync(ct);

    public Task<SecurityPrice?> FindPriceAsync(int id, CancellationToken ct = default) =>
        db.SecurityPrices.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<SecurityPrice?> FindPriceAsync(int securityId, DateOnly date, PriceSource source, CancellationToken ct = default) =>
        db.SecurityPrices.FirstOrDefaultAsync(p => p.SecurityId == securityId && p.Date == date && p.Source == source, ct);

    public void AddPrice(SecurityPrice price) => db.SecurityPrices.Add(price);

    public void RemovePrice(SecurityPrice price) => db.SecurityPrices.Remove(price);

    public Task<List<SavingsPlan>> GetSavingsPlansAsync(int? depotId = null, CancellationToken ct = default) =>
        db.SavingsPlans.Include(p => p.Security).Where(p => depotId == null || p.DepotId == depotId).ToListAsync(ct);

    public Task<SavingsPlan?> FindSavingsPlanAsync(int id, CancellationToken ct = default) =>
        db.SavingsPlans.Include(p => p.Security).FirstOrDefaultAsync(p => p.Id == id, ct);

    public void AddSavingsPlan(SavingsPlan plan) => db.SavingsPlans.Add(plan);

    public void RemoveSavingsPlan(SavingsPlan plan) => db.SavingsPlans.Remove(plan);

    public Task<List<SavingsPlanSkip>> GetSavingsPlanSkipsAsync(int depotId, CancellationToken ct = default) =>
        db.SavingsPlanSkips.Where(s => db.SavingsPlans.Any(p => p.Id == s.SavingsPlanId && p.DepotId == depotId)).ToListAsync(ct);

    public void AddSavingsPlanSkip(SavingsPlanSkip skip) => db.SavingsPlanSkips.Add(skip);

    public void RemoveSavingsPlanSkip(SavingsPlanSkip skip) => db.SavingsPlanSkips.Remove(skip);

    public Task<List<TaxExemptionOrder>> GetExemptionOrdersAsync(int year, CancellationToken ct = default) =>
        db.TaxExemptionOrders.Include(o => o.Bank).Where(o => o.Year == year).ToListAsync(ct);

    public void AddExemptionOrder(TaxExemptionOrder order) => db.TaxExemptionOrders.Add(order);
}
