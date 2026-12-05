using MoneyPenny.Import.Prices;

namespace MoneyPenny.Import.Tests;

/// <summary>Antworten im Format von ls-tc.de – Werte erfunden.</summary>
public class LangSchwarzPriceProviderTests
{
    private static long Ms(int year, int month, int day, int hour, int minute = 0) =>
        new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static string Chart(params (long Ms, decimal Price)[] points) =>
        """{"info":{"isin":"DE0000000002"},"series":{"history":{"id":"x","data":["""
        + string.Join(",", points.Select(p => $"[{p.Ms},{p.Price.ToString(System.Globalization.CultureInfo.InvariantCulture)}]"))
        + "]}}}";

    [Fact]
    public void ParseInstrumentId_TakesOnlyTheHitWithThisIsin()
    {
        const string json = """
            [{"id":1,"displayname":"Anderes","isin":"DE0000000001","instrumentId":111},
             {"id":2,"displayname":"Muster AG","isin":"DE0000000002","instrumentId":222,"categorySymbol":"STK"}]
            """;

        Assert.Equal(222, LangSchwarzPriceProvider.ParseInstrumentId(json, "de0000000002"));
        Assert.Null(LangSchwarzPriceProvider.ParseInstrumentId(json, "DE0000000003"));
        Assert.Null(LangSchwarzPriceProvider.ParseInstrumentId("[]", "DE0000000002"));
    }

    [Fact]
    public void ParseDaily_OnePricePerGermanDay_LastPointWins()
    {
        var daily = LangSchwarzPriceProvider.ParseDaily(Chart(
            (Ms(2026, 11, 18, 0), 180.00m),
            (Ms(2026, 11, 19, 0), 185.00m),       // Tageswert
            (Ms(2026, 11, 19, 22, 30), 184.77m),  // 23:30 deutscher Zeit: noch der 19.11., ersetzt den Tageswert
            (Ms(2026, 11, 19, 23, 30), 0m)));     // 00:30 am 20.11., aber ungültiger Kurs

        Assert.Equal([(new DateOnly(2026, 11, 18), 180.00m), (new DateOnly(2026, 11, 19), 184.77m)], daily);
    }

    [Fact]
    public void ParseDaily_ReturnsEmpty_WhenFormatChanged()
    {
        Assert.Empty(LangSchwarzPriceProvider.ParseDaily("""{"series":{}}"""));
        Assert.Empty(LangSchwarzPriceProvider.ParseDaily("""{"series":{"history":{"data":"x"}}}"""));
        Assert.Empty(LangSchwarzPriceProvider.ParseDaily("""{"other":1}"""));
    }
}
