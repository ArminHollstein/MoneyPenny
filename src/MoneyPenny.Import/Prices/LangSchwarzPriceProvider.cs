using System.Net.Http;
using System.Text.Json;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Prices;

/// <summary>
/// Kurse von Lang &amp; Schwarz (LS Exchange) über die öffentlichen JSON-Abfragen der Website ls-tc.de: ISIN → Instrument,
/// dann die Tageskurs-Reihe (seit 2008). Der aktuelle Kurs ist ihr letzter Punkt. Keine offizielle Schnittstelle – ändert
/// sich das Format, liefert die Quelle keine Kurse statt falscher. An die Quelle gehen nur die ISINs.
/// </summary>
public sealed class LangSchwarzPriceProvider(HttpClient http) : IPriceProvider, IPriceHistoryProvider, IDailyPriceSource
{
    private const string BaseUrl = "https://www.ls-tc.de/_rpc/json";
    private const string Currency = "EUR";
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");

    public string Name => "Lang & Schwarz";

    public async Task<IReadOnlyList<PriceQuote>> GetLatestPricesAsync(IReadOnlyCollection<Security> securities, CancellationToken ct = default)
    {
        var quotes = new List<PriceQuote>();
        foreach (var security in securities)
        {
            if ((await GetDailyAsync(security.Isin, ct)).LastOrDefault() is { Price: > 0 } latest)
            {
                quotes.Add(new PriceQuote(security.Id, latest.Date, latest.Price, Currency));
            }
        }
        return quotes;
    }

    public async Task<IReadOnlyList<PriceQuote>> GetHistoryAsync(Security security, DateOnly from, CancellationToken ct = default) =>
        (await GetDailyAsync(security.Isin, ct))
        .Where(p => p.Date >= from)
        .Select(p => new PriceQuote(security.Id, p.Date, p.Price, Currency))
        .ToList();

    /// <summary>Tageskurse in Euro; leer, wenn L&amp;S die Kennung nicht kennt oder nicht erreichbar ist.</summary>
    public async Task<IReadOnlyList<PricePoint>> GetDailyAsync(string isin, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(isin))
        {
            return [];
        }
        try
        {
            var search = await http.GetStringAsync($"{BaseUrl}/.lstc/instrument/search/main?q={Uri.EscapeDataString(isin)}&localeId=2", ct);
            if (ParseInstrumentId(search, isin) is not { } instrumentId)
            {
                return [];
            }
            var daily = ParseDaily(await http.GetStringAsync(
                $"{BaseUrl}/instrument/chart/dataForInstrument?instrumentId={instrumentId}&marketId=1&quotetype=mid&series=history&type=mini&localeId=2", ct));
            return daily.Select(p => new PricePoint(p.Date, p.Price)).ToList();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Quelle nicht erreichbar oder Format geändert: dieses Wertpapier gilt als nicht gefunden.
            return [];
        }
    }

    /// <summary>Instrument-Nummer aus der Suche; nur ein Treffer mit genau dieser ISIN zählt.</summary>
    internal static int? ParseInstrumentId(string json, string isin)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        foreach (var hit in document.RootElement.EnumerateArray())
        {
            if (hit.TryGetProperty("isin", out var hitIsin) && string.Equals(hitIsin.GetString(), isin, StringComparison.OrdinalIgnoreCase)
                && hit.TryGetProperty("instrumentId", out var id) && id.TryGetInt32(out var value))
            {
                return value;
            }
        }
        return null;
    }

    /// <summary>
    /// Tageskurs-Reihe ("series.history.data": [[Zeit in ms, Kurs], …]) als ein Kurs je Tag in deutscher Zeit, aufsteigend.
    /// Der laufende Tag kann mehrfach vorkommen (Schluss des Vortags und aktueller Kurs) – es zählt der letzte Punkt.
    /// </summary>
    internal static IReadOnlyList<(DateOnly Date, decimal Price)> ParseDaily(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("series", out var series) || !series.TryGetProperty("history", out var history)
            || !history.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var byDay = new SortedDictionary<DateOnly, decimal>();
        foreach (var point in data.EnumerateArray())
        {
            if (point.ValueKind == JsonValueKind.Array && point.GetArrayLength() >= 2
                && point[0].TryGetInt64(out var milliseconds) && point[1].TryGetDecimal(out var price) && price > 0)
            {
                var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds), Berlin);
                byDay[DateOnly.FromDateTime(local.DateTime)] = price;
            }
        }
        return byDay.Select(kv => (kv.Key, kv.Value)).ToList();
    }
}
