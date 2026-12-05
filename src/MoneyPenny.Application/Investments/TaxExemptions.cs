using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

internal static class TaxExemptions
{
    /// <summary>Freistellungsauftrag je Bank (mit Depot) samt Verbrauch laut erfassten Abrechnungen des Jahres.</summary>
    public static IReadOnlyList<TaxExemptionView> Summarize(IReadOnlyCollection<Depot> depots, IEnumerable<TaxExemptionOrder> orders,
        IEnumerable<SecurityTransaction> transactions, int year)
    {
        var amounts = orders.ToDictionary(o => o.BankId, o => o.Amount);
        var used = transactions
            .Where(t => t.Date.Year == year && t.ExemptionUsed is not null)
            .GroupBy(t => depots.FirstOrDefault(d => d.Id == t.DepotId)?.BankId)
            .ToDictionary(g => g.Key ?? 0, g => g.Sum(t => t.ExemptionUsed!.Value));

        return depots.Where(d => d.Bank is not null).Select(d => d.Bank!).DistinctBy(b => b.Id)
            .Select(b => new TaxExemptionView(b.Id, b.Name, year, amounts.GetValueOrDefault(b.Id), used.GetValueOrDefault(b.Id)))
            .ToList();
    }
}
