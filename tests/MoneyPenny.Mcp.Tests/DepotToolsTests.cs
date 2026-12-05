using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Gegen eine echte, verschlüsselte Datenbank; alle Werte, Namen und ISINs sind erfunden.</summary>
public sealed class DepotToolsTests : IAsyncLifetime
{
    private const string WorldIsin = "IE00B4L5Y983";
    private static readonly DateOnly Today = new(2026, 11, 23);

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var bankId = (await new BankService(factory).GetAllAsync()).First().Id;
        var giro = await new AccountService(factory).SaveAsync(
            new AccountDraft(null, "Girokonto", bankId, AccountType.Checking, null, "EUR", 50_000m, new DateOnly(2024, 1, 1), null, null, null, null));
        var depots = new DepotService(factory);
        var main = await depots.SaveAsync(new DepotDraft(null, "Hauptdepot", bankId, "111", giro));
        var unpricedDepot = await depots.SaveAsync(new DepotDraft(null, "Kursloses Depot", bankId, "222", giro));
        await depots.SaveAsync(new DepotDraft(null, "Leeres Depot", bankId, "333", giro));

        var securities = new SecurityService(factory);
        var world = await securities.SaveAsync(new SecurityDraft(null, "Muster Welt ETF", WorldIsin, null, SecurityType.Etf,
            AssetClass.Equities, DistributionPolicy.Distributing, "EUR", null, TerPercent: 0.2m));
        var gold = await securities.SaveAsync(new SecurityDraft(null, "Gold Barren", "", null, SecurityType.PreciousMetal,
            AssetClass.Commodities, DistributionPolicy.NotApplicable, "EUR", null, Domain.Investments.Metal.Gold, 31.1035m));
        var unpriced = await securities.SaveAsync(new SecurityDraft(null, "Ohne Kurs AG", "DE0007164600", null, SecurityType.Stock,
            AssetClass.Equities, DistributionPolicy.NotApplicable, "EUR", null));

        // Für die zeitgewichtete Rendite braucht jeder Bewertungstag (Start, Dividende, Ende) einen höchstens 10 Tage alten Kurs.
        await securities.SavePriceAsync(world, new DateOnly(2025, 11, 18), 100m);
        await securities.SavePriceAsync(world, new DateOnly(2026, 3, 19), 110m);
        await securities.SavePriceAsync(world, new DateOnly(2026, 11, 20), 120m);
        await securities.SavePriceAsync(gold, new DateOnly(2025, 11, 18), 1900m);
        await securities.SavePriceAsync(gold, new DateOnly(2026, 3, 19), 1950m);
        await securities.SavePriceAsync(gold, new DateOnly(2026, 11, 20), 2000m);

        var transactions = new SecurityTransactionService(factory);
        Task Save(int depot, int security, SecurityTransactionType type, string date, decimal qty = 0, decimal price = 0, decimal amount = 0, decimal taxes = 0) =>
            transactions.SaveAsync(new SecurityTransactionDraft(null, depot, security, type, DateOnly.Parse(date), qty, price, amount, 0m, taxes,
                null, null, null));

        await Save(main, world, SecurityTransactionType.Buy, "2025-01-15", 10, 100);
        await Save(main, world, SecurityTransactionType.Dividend, "2026-03-20", amount: 12m, taxes: 3m);
        await Save(main, gold, SecurityTransactionType.Buy, "2025-02-01", 1, 1800);
        await Save(unpricedDepot, unpriced, SecurityTransactionType.Buy, "2026-05-01", 5, 40);
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private DepotTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new DepotTools(access, services.GetRequiredService<DepotService>(), services.GetRequiredService<WealthReportService>(), new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task Positions_ShowQuantityPriceValueAndGain()
    {
        var result = await CreateTools().DepotPositions(depot: "Hauptdepot");

        var world = result.Depots.Single().Positions.Single(p => p.Name == "Muster Welt ETF");
        Assert.Equal(WorldIsin, world.Isin);
        Assert.Equal("Etf", world.Type);
        Assert.Equal("Equities", world.AssetClass);
        Assert.Equal(10m, world.Quantity);
        Assert.Equal(120m, world.Price);
        Assert.Equal(new DateOnly(2026, 11, 20), world.PriceDate);
        Assert.Equal(1200m, world.MarketValue);
        Assert.Equal(1000m, world.CostBasis);
        Assert.Equal(200m, world.UnrealizedGain);
        Assert.Equal(20m, world.UnrealizedGainPercent);
        Assert.Equal(0.2m, world.TerPercent);
    }

    [Fact]
    public async Task PreciousMetal_IsListedWithoutIsin_WithMetal()
    {
        var gold = (await CreateTools().DepotPositions()).Depots.SelectMany(d => d.Positions).Single(p => p.Name == "Gold Barren");

        Assert.Null(gold.Isin);
        Assert.Equal("Gold", gold.Metal);
        Assert.Equal("Commodities", gold.AssetClass);
        Assert.Equal(2000m, gold.MarketValue);
        Assert.Equal(200m, gold.UnrealizedGain);
    }

    [Fact]
    public async Task PositionWithoutPrice_IsValuedAtCost_AndCounted()
    {
        var depot = (await CreateTools().DepotPositions(depot: "Kursloses Depot")).Depots.Single();

        var position = Assert.Single(depot.Positions);
        Assert.Null(position.Price);
        Assert.Null(position.UnrealizedGain);
        Assert.Equal(200m, position.MarketValue);
        Assert.Equal(1, depot.PositionsWithoutPrice);
    }

    [Fact]
    public async Task Totals_SumAllDepots_AndEmptyDepotsAreListed()
    {
        var result = await CreateTools().DepotPositions();

        Assert.Equal(3, result.DepotCount);
        Assert.Contains(result.Depots, d => d.Name == "Leeres Depot" && d.Positions.Count == 0 && d.MarketValue == 0);
        Assert.Equal(1200m + 2000m + 200m, result.MarketValue);
        Assert.Equal(1000m + 1800m + 200m, result.CostBasis);
        Assert.Equal(result.MarketValue - result.CostBasis, result.UnrealizedGain);
        Assert.Equal(Today, result.AsOf);
    }

    [Fact]
    public async Task DepotLine_ShowsDividendsTaxesAndRunningCosts()
    {
        var depot = (await CreateTools().DepotPositions(depot: "Hauptdepot")).Depots.Single();

        Assert.Equal(12m, depot.DividendsTotal);
        Assert.Equal(12m, depot.DividendsThisYear);
        Assert.Equal(3m, depot.Taxes);
        Assert.Equal(0m, depot.RealizedGain);
        Assert.Equal(2.4m, depot.AnnualTerCosts);
    }

    [Fact]
    public async Task PeriodFigures_CoverDividendsAndForecast()
    {
        var result = await CreateTools().DepotPositions(depot: "Hauptdepot");

        Assert.Equal(12m, result.DividendsInPeriod);
        Assert.Equal(12m, result.DividendForecastNextTwelveMonths);
    }

    [Fact]
    public async Task DividendsOutsideThePeriod_DoNotCount()
    {
        var result = await CreateTools().DepotPositions(depot: "Hauptdepot", from: new DateOnly(2026, 6, 1), to: Today);

        Assert.Equal(0m, result.DividendsInPeriod);
    }

    /// <summary>Echte Prüfung der Prozentumrechnung: Der Wert ist nicht null und liegt bei etwa 10 %, nicht bei 0,1.</summary>
    [Fact]
    public async Task TimeWeightedReturn_IsReportedInPercent()
    {
        var result = await CreateTools().DepotPositions(depot: "Hauptdepot", from: new DateOnly(2025, 11, 20), to: Today);

        Assert.NotNull(result.TimeWeightedReturnPercent);
        Assert.InRange(result.TimeWeightedReturnPercent.Value, 8m, 13m);
        Assert.NotNull(result.TimeWeightedReturnAnnualizedPercent);
    }

    [Fact]
    public async Task TimeWeightedReturn_IsMissing_WhenAPositionHasNoPrice()
    {
        var result = await CreateTools().DepotPositions(depot: "Kursloses Depot");

        Assert.Null(result.TimeWeightedReturnPercent);
    }

    [Fact]
    public async Task DepotFilter_RestrictsTheResult()
    {
        var result = await CreateTools().DepotPositions(depot: "leeres depot");

        Assert.Equal(1, result.DepotCount);
        Assert.Equal(0m, result.MarketValue);
        Assert.Null(result.UnrealizedGainPercent);
    }

    [Fact]
    public async Task InvalidArguments_AreRejected()
    {
        await Assert.ThrowsAsync<McpException>(() => CreateTools().DepotPositions(depot: "Sparbuch"));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().DepotPositions(to: Today.AddDays(1)));
        await Assert.ThrowsAsync<McpException>(() => CreateTools().DepotPositions(from: Today, to: Today.AddDays(-1)));
    }

    [Fact]
    public async Task WhenHelloIsCancelled_FailsWithMessage() =>
        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(
            new FakeHelloVault().Returns(new Platform.Security.HelloUnlockResult(Platform.Security.HelloUnlockStatus.Cancelled)))
            .DepotPositions());
}
