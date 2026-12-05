using MoneyPenny.Domain.Investments;
using MoneyPenny.Import.Prices;

namespace MoneyPenny.Import.Tests;

/// <summary>Spotkurse erfunden; die Quelle wird gezählt, damit je Metall nur einmal abgefragt wird.</summary>
public class PreciousMetalPriceProviderTests
{
    private sealed class FakeSource(Dictionary<string, PricePoint[]> series) : IDailyPriceSource
    {
        public List<string> Requests { get; } = [];

        public Task<IReadOnlyList<PricePoint>> GetDailyAsync(string isin, CancellationToken ct = default)
        {
            Requests.Add(isin);
            return Task.FromResult<IReadOnlyList<PricePoint>>(series.GetValueOrDefault(isin, []));
        }
    }

    private static readonly DateOnly Day1 = new(2026, 11, 19);
    private static readonly DateOnly Day2 = new(2026, 11, 20);

    private static FakeSource Source() => new(new()
    {
        ["LS000IGOLD01"] = [new(Day1, 3000m), new(Day2, 3110.34768m)],
        ["LS000ISILVE6"] = [new(Day1, 40m), new(Day2, 31.1034768m)],
    });

    private static Security Metal(int id, Metal metal, decimal? grams) =>
        new() { Id = id, Name = $"Barren {id}", Type = SecurityType.PreciousMetal, Metal = metal, FineWeightGrams = grams };

    [Fact]
    public async Task Latest_ConvertsSpotToPricePerPiece_OneRequestPerMetal()
    {
        var source = Source();
        var provider = new PreciousMetalPriceProvider(source);

        var quotes = await provider.GetLatestPricesAsync(
            [Metal(1, Domain.Investments.Metal.Gold, 100m), Metal(2, Domain.Investments.Metal.Gold, PreciousMetals.TroyOunceGrams),
             Metal(3, Domain.Investments.Metal.Silver, 1000m)]);

        Assert.Equal(
            [(1, Day2, 10000m), (2, Day2, 3110.3477m), (3, Day2, 1000m)],
            quotes.Select(q => (q.SecurityId, q.Date, q.Price)).OrderBy(q => q.SecurityId));
        Assert.All(quotes, q => Assert.Equal("EUR", q.Currency));
        Assert.Equal(["LS000IGOLD01", "LS000ISILVE6"], source.Requests.Order());
    }

    [Fact]
    public async Task Latest_IgnoresSecuritiesAndIncompleteMetals_WithoutAskingTheSource()
    {
        var source = Source();
        var provider = new PreciousMetalPriceProvider(source);
        var etf = new Security { Id = 4, Type = SecurityType.Etf, Isin = "IE00B4L5Y983" };
        var withoutWeight = Metal(5, Domain.Investments.Metal.Gold, null);

        Assert.Empty(await provider.GetLatestPricesAsync([etf, withoutWeight]));
        Assert.Empty(source.Requests);
    }

    [Fact]
    public async Task Latest_SkipsMetal_WhenSourceKnowsNoPrice()
    {
        var provider = new PreciousMetalPriceProvider(new FakeSource(new()));

        Assert.Empty(await provider.GetLatestPricesAsync([Metal(1, Domain.Investments.Metal.Gold, 100m)]));
    }

    [Fact]
    public async Task History_FromDate_AsPricePerPiece()
    {
        var provider = new PreciousMetalPriceProvider(Source());

        var history = await provider.GetHistoryAsync(Metal(1, Domain.Investments.Metal.Silver, PreciousMetals.TroyOunceGrams), Day2);

        Assert.Equal([(1, Day2, 31.1035m)], history.Select(q => (q.SecurityId, q.Date, q.Price)));
    }

    [Fact]
    public async Task History_EmptyForOtherSecurities()
    {
        var source = Source();

        Assert.Empty(await new PreciousMetalPriceProvider(source).GetHistoryAsync(new Security { Id = 4, Type = SecurityType.Etc }, Day1));
        Assert.Empty(source.Requests);
    }
}
