using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Ergebnis des Nachladens: neu gespeicherte Tageskurse, Wertpapiere mit Kursen und solche ohne.</summary>
public sealed record PriceHistoryResult(int Added, int Securities, IReadOnlyList<string> NotFound);

/// <summary>
/// Lädt Tageskurse ab dem ersten Kauf bzw. der ersten Einlieferung je Wertpapier nach. Bereits vorhandene Kurse der Quelle
/// bleiben unverändert, von Hand erfasste und aus Belegen importierte Kurse werden nie überschrieben.
/// </summary>
public sealed class PriceHistoryService(IUnitOfWorkFactory uowFactory, IEnumerable<IPriceHistoryProvider> providers)
{
    private readonly IReadOnlyList<IPriceHistoryProvider> _providers = providers.ToList();

    public bool HasProviders => _providers.Count > 0;

    public async Task<PriceHistoryResult> LoadAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var firstDates = (await uow.Investments.GetTransactionsAsync(ct: ct))
            .Where(t => t.SecurityId is not null)
            .GroupBy(t => t.SecurityId!.Value)
            .ToDictionary(g => g.Key, g => g.Min(t => t.Date));
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).Where(s => firstDates.ContainsKey(s.Id)).ToList();

        var added = 0;
        var notFound = new List<string>();
        foreach (var security in securities)
        {
            progress?.Report(security.Name);
            var history = await FetchAsync(security, firstDates[security.Id], ct);
            if (history.Count == 0)
            {
                notFound.Add(security.Name);
                continue;
            }
            var known = (await uow.Investments.GetPricesAsync(security.Id, ct))
                .Where(p => p.Source == PriceSource.Provider).Select(p => p.Date).ToHashSet();
            foreach (var quote in history.Where(q => !known.Contains(q.Date)))
            {
                uow.Investments.AddPrice(new SecurityPrice
                {
                    SecurityId = security.Id, Date = quote.Date, Price = quote.Price, Currency = quote.Currency, Source = PriceSource.Provider,
                });
                added++;
            }
            await uow.SaveChangesAsync(ct);
        }
        return new PriceHistoryResult(added, securities.Count - notFound.Count, notFound.Order().ToList());
    }

    /// <summary>Erste Quelle, die etwas liefert.</summary>
    private async Task<IReadOnlyList<PriceQuote>> FetchAsync(Security security, DateOnly from, CancellationToken ct)
    {
        foreach (var provider in _providers)
        {
            var history = await provider.GetHistoryAsync(security, from, ct);
            if (history.Count > 0)
            {
                return history;
            }
        }
        return [];
    }
}
