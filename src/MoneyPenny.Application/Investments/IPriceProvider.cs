using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

public sealed record PriceQuote(int SecurityId, DateOnly Date, decimal Price, string Currency);

/// <summary>Ergebnis eines Kursabrufs: gespeicherte Kurse und Wertpapiere, für die keine Quelle einen Kurs kannte.</summary>
public sealed record PriceUpdateResult(int Saved, IReadOnlyList<string> NotFound);

/// <summary>
/// Automatische Kursquelle (Strategy). Eine neue Quelle wird als weitere Implementierung registriert,
/// ohne bestehenden Code zu ändern.
/// </summary>
public interface IPriceProvider
{
    string Name { get; }

    /// <summary>Liefert aktuelle Kurse für die Wertpapiere, die die Quelle kennt (z. B. anhand von ISIN oder Symbol).</summary>
    Task<IReadOnlyList<PriceQuote>> GetLatestPricesAsync(IReadOnlyCollection<Security> securities, CancellationToken ct = default);
}

/// <summary>Kursquelle, die auch zurückliegende Tageskurse liefert (für Vermögensverlauf und Depot-Auswertung).</summary>
public interface IPriceHistoryProvider
{
    string Name { get; }

    /// <summary>Ein Kurs je Handelstag ab <paramref name="from"/>; leer, wenn die Quelle das Wertpapier nicht kennt.</summary>
    Task<IReadOnlyList<PriceQuote>> GetHistoryAsync(Security security, DateOnly from, CancellationToken ct = default);
}

/// <summary>Fragt alle registrierten Kursquellen ab und speichert die Kurse.</summary>
public sealed class PriceUpdateService(IUnitOfWorkFactory uowFactory, IEnumerable<IPriceProvider> providers)
{
    private readonly IReadOnlyList<IPriceProvider> _providers = providers.ToList();

    public bool HasProviders => _providers.Count > 0;

    public string ProviderNames => string.Join(", ", _providers.Select(p => p.Name).Distinct());

    /// <summary>
    /// Fragt die Quellen nacheinander ab; eine spätere Quelle wird nur nach Wertpapieren gefragt, die noch fehlen.
    /// Wertpapiere, deren Positionen in allen Depots geschlossen sind (verkauft, ausgebucht, aufgelöst), werden nicht abgefragt.
    /// </summary>
    public async Task<PriceUpdateResult> UpdateAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var closed = ClosedSecurityIds(await uow.Investments.GetTransactionsAsync(ct: ct));
        var securities = (await uow.Investments.GetSecuritiesAsync(ct)).Where(s => !closed.Contains(s.Id)).ToList();
        var found = new HashSet<int>();
        var saved = 0;
        foreach (var provider in _providers)
        {
            foreach (var quote in await provider.GetLatestPricesAsync(securities.Where(s => !found.Contains(s.Id)).ToList(), ct))
            {
                found.Add(quote.SecurityId);
                var price = await uow.Investments.FindPriceAsync(quote.SecurityId, quote.Date, PriceSource.Provider, ct);
                if (price is null)
                {
                    price = new SecurityPrice { SecurityId = quote.SecurityId, Date = quote.Date, Source = PriceSource.Provider };
                    uow.Investments.AddPrice(price);
                }
                price.Price = quote.Price;
                price.Currency = quote.Currency;
                saved++;
            }
        }
        await uow.SaveChangesAsync(ct);
        return new PriceUpdateResult(saved, securities.Where(s => !found.Contains(s.Id)).Select(s => s.Name).Order().ToList());
    }

    /// <summary>
    /// Wertpapiere mit Transaktionen, aber ohne offene Position in irgendeinem Depot. Wertpapiere ganz ohne Transaktionen
    /// (gerade angelegt, Sparplan noch nicht ausgeführt) gelten nicht als geschlossen.
    /// </summary>
    private static HashSet<int> ClosedSecurityIds(IEnumerable<SecurityTransaction> transactions)
    {
        var positions = transactions
            .Where(t => t.SecurityId is not null)
            .GroupBy(t => t.DepotId)
            .SelectMany(depot => PortfolioCalculator.Calculate(depot).Values)
            .ToList();
        var open = positions.Where(p => p.IsOpen).Select(p => p.SecurityId).ToHashSet();
        return positions.Select(p => p.SecurityId).Where(id => !open.Contains(id)).ToHashSet();
    }
}
