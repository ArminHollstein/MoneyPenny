using MoneyPenny.Domain.Investments;

namespace MoneyPenny.SampleData;

/// <summary>
/// Edelmetalle im Depot: Goldmünzen (ein Verkauf nach mehr als einem Jahr – steuerfrei), Silbermünzen (Verkauf innerhalb eines
/// Jahres – steuerpflichtig) und ein Gold-ETC. Das Geld kommt jeweils per Umbuchung vom Tagesgeld aufs Verrechnungskonto.
/// </summary>
internal sealed partial class SampleDataBuilder
{
    private const decimal OunceGrams = 31.1035m;

    private async Task AddPreciousMetalsAsync()
    {
        var gold = NewSecurity("Goldmünze 1 oz (Beispiel)", "", "", SecurityType.PreciousMetal, AssetClass.Commodities,
            DistributionPolicy.Accumulating, 1750m, 0.018m);
        gold.Security.Metal = Metal.Gold;
        gold.Security.FineWeightGrams = OunceGrams;
        var silver = NewSecurity("Silbermünze 1 oz (Beispiel)", "", "", SecurityType.PreciousMetal, AssetClass.Commodities,
            DistributionPolicy.Accumulating, 24m, 0.025m);
        silver.Security.Metal = Metal.Silver;
        silver.Security.FineWeightGrams = OunceGrams;
        var etc = NewSecurity("Gold ETC (Beispiel)", "DE000A0S9GB0", "A0S9GB", SecurityType.Etc, AssetClass.Commodities,
            DistributionPolicy.Accumulating, 55m, 0.017m);
        etc.Security.TerPercent = 0.25m;
        PricedSecurity[] all = [gold, silver, etc];
        Db.Securities.AddRange(all.Select(s => s.Security));
        await Db.SaveChangesAsync();
        Db.SecurityPrices.AddRange(all.SelectMany(s => s.CreatePrices()));

        BuyPieces(gold, Day(Today.AddMonths(-26), 8), 2);
        SellPieces(gold, Day(Today.AddMonths(-3), 14), 1);
        BuyPieces(silver, Day(Today.AddMonths(-9), 6), 10);
        SellPieces(silver, Day(Today.AddMonths(-1), 9), 4);

        var etcDate = Day(Today.AddMonths(-12), 12);
        AddTransfer(_savings, _settlement, etcDate.AddDays(-1), 1500, "Kauf Gold ETC");
        Buy(etc, etcDate, 1500, null);
    }

    /// <summary>Ganze Stücke kaufen; der Betrag kommt am Vortag vom Tagesgeld.</summary>
    private void BuyPieces(PricedSecurity s, DateOnly date, int pieces)
    {
        var price = s.PriceAt(date);
        AddTransfer(_savings, _settlement, date.AddDays(-1), Math.Ceiling(price * pieces), "Edelmetallkauf");
        Record(new SecurityTransaction
        {
            Type = SecurityTransactionType.Buy, SecurityId = s.Security.Id, Date = date, Price = price, Quantity = pieces,
        }, "Edelmetallhandel Beispiel");
    }

    /// <summary>Privates Veräußerungsgeschäft: keine Abgeltungsteuer, steuerpflichtig nur innerhalb eines Jahres (zeigt der Steuer-Reiter).</summary>
    private void SellPieces(PricedSecurity s, DateOnly date, int pieces) =>
        Record(new SecurityTransaction
        {
            Type = SecurityTransactionType.Sell, SecurityId = s.Security.Id, Date = date, Price = s.PriceAt(date), Quantity = pieces,
        }, "Edelmetallhandel Beispiel");
}
