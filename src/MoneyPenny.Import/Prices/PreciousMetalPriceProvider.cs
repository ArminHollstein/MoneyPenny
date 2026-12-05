using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Prices;

/// <summary>
/// Kurse für physische Barren und Münzen: holt den Spotkurs des Metalls (€ je Feinunze) bei Lang &amp; Schwarz und rechnet ihn
/// über das Feingewicht in einen Stückpreis um. Gespeichert wird der Stückpreis als normaler Kurs, damit Bestand, Rendite und
/// Vermögensverlauf ohne Sonderfall rechnen. An die Quelle gehen nur die Kennungen der Spotkurse, keine Gewichte oder Stückzahlen.
/// </summary>
public sealed class PreciousMetalPriceProvider(IDailyPriceSource source) : IPriceProvider, IPriceHistoryProvider
{
    private const string Currency = "EUR";

    /// <summary>Kennungen der Spotkurse bei L&amp;S (keine echten ISINs, aber über dieselbe Suche auffindbar).</summary>
    internal static readonly IReadOnlyDictionary<Metal, string> SpotIds = new Dictionary<Metal, string>
    {
        [Metal.Gold] = "LS000IGOLD01",
        [Metal.Silver] = "LS000ISILVE6",
    };

    public string Name => "Lang & Schwarz";

    public async Task<IReadOnlyList<PriceQuote>> GetLatestPricesAsync(IReadOnlyCollection<Security> securities, CancellationToken ct = default)
    {
        var quotes = new List<PriceQuote>();
        foreach (var byMetal in securities.Where(IsPriceable).GroupBy(s => s.Metal!.Value))
        {
            if ((await source.GetDailyAsync(SpotIds[byMetal.Key], ct)).LastOrDefault() is not { Price: > 0 } spot)
            {
                continue;
            }
            quotes.AddRange(byMetal.Select(s => Quote(s, spot)));
        }
        return quotes;
    }

    public async Task<IReadOnlyList<PriceQuote>> GetHistoryAsync(Security security, DateOnly from, CancellationToken ct = default)
    {
        if (!IsPriceable(security))
        {
            return [];
        }
        return (await source.GetDailyAsync(SpotIds[security.Metal!.Value], ct))
            .Where(p => p.Date >= from)
            .Select(p => Quote(security, p))
            .ToList();
    }

    private static bool IsPriceable(Security security) =>
        security is { IsPreciousMetal: true, Metal: { } metal, FineWeightGrams: > 0 } && SpotIds.ContainsKey(metal);

    private static PriceQuote Quote(Security security, PricePoint spot) =>
        new(security.Id, spot.Date, PreciousMetals.PricePerPiece(spot.Price, security.FineWeightGrams!.Value), Currency);
}
