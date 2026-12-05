using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Tests;

public class PreciousMetalTextTests
{
    private static readonly DateOnly Today = new(2026, 11, 22);

    private static Security Coin(decimal grams = PreciousMetals.TroyOunceGrams) => new()
    {
        Id = 1, Name = "Maple Leaf", Type = SecurityType.PreciousMetal, Metal = Metal.Gold, FineWeightGrams = grams,
    };

    private static SecurityTransaction Delivery(string date, decimal quantity) =>
        new() { SecurityId = 1, Type = SecurityTransactionType.DeliveryIn, Date = DateOnly.Parse(date), Quantity = quantity, Price = 1700m };

    private static PositionView Position(Security security, decimal quantity, params SecurityTransaction[] transactions)
    {
        var depot = new Depot { Name = "Tresor" };
        var summary = DepotValuation.Valuate(depot, transactions, new Dictionary<int, SecurityPrice>(), new Dictionary<int, Security> { [1] = security }, Today);
        Assert.Equal(quantity, summary.Positions[0].State.Quantity);
        return summary.Positions[0];
    }

    [Fact]
    public void Subtitle_ShowsMetalTotalWeightAndTaxHint()
    {
        var position = Position(Coin(), 2, Delivery("2025-01-10", 2));

        Assert.Equal("Gold · 62,21 g (2,00 Unzen) · steuerfrei", position.Subtitle);
        Assert.Contains("länger als ein Jahr", position.SubtitleToolTip);
    }

    [Fact]
    public void Subtitle_YoungHolding_NamesTheDate()
    {
        var position = Position(Coin(100m), 1, Delivery("2026-05-03", 1));

        Assert.Equal("Gold · 100 g (3,22 Unzen) · steuerfrei ab 04.05.2027", position.Subtitle);
    }

    [Fact]
    public void Subtitle_MixedAges_PartlyTaxFree()
    {
        var position = Position(Coin(100m), 3, Delivery("2024-05-03", 1), Delivery("2026-05-03", 2));

        Assert.Equal("Gold · 300 g (9,65 Unzen) · teils steuerfrei, Rest ab 04.05.2027", position.Subtitle);
        Assert.Contains("1 von 3 Stück", position.SubtitleToolTip);
    }

    [Fact]
    public void Subtitle_OrdinarySecurity_IsTheIsin()
    {
        var etf = new Security { Id = 1, Name = "ETF", Type = SecurityType.Etf, Isin = "IE00B4L5Y983" };
        var buy = new SecurityTransaction { SecurityId = 1, Type = SecurityTransactionType.Buy, Date = new DateOnly(2025, 1, 1), Quantity = 1, Price = 100m };

        var position = Position(etf, 1, buy);

        Assert.Equal("IE00B4L5Y983", position.Subtitle);
        Assert.Null(position.TaxFree);
        Assert.Null(position.SubtitleToolTip);
    }

    [Fact]
    public void Describe_ShowsMetalAndWeightPerPiece()
    {
        Assert.Equal("Gold · 31,1 g je Stück", PreciousMetalText.Describe(Coin()));
    }
}
