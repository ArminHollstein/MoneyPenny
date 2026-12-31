using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class InvestmentIntegrationTests
{
    private const string MsciWorld = "IE00B4L5Y983";

    private sealed record Setup(TestDatabase Db, int Giro, int DepotId, int SecurityId)
    {
        public SecurityTransactionService Transactions => new(Db.Factory);
    }

    private static async Task<Setup> CreateAsync(TestDatabase db)
    {
        var giro = await db.CreateAccountAsync("Girokonto", 10_000m, openingDate: new DateOnly(2024, 1, 1));
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var depot = await new DepotService(db.Factory).SaveAsync(new DepotDraft(null, "ING Depot", bankId, "123", giro));
        var security = await new SecurityService(db.Factory).SaveAsync(new SecurityDraft(null, "iShares Core MSCI World", MsciWorld,
            "A0RPWH", SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null));
        return new Setup(db, giro, depot, security);
    }

    private static SecurityTransactionDraft Draft(Setup s, SecurityTransactionType type, string date, decimal qty = 0, decimal price = 0,
        decimal amount = 0, decimal fees = 0, decimal taxes = 0, int? id = null, decimal? ratio = null) =>
        new(id, s.DepotId, s.SecurityId, type, DateOnly.Parse(date), qty, price, amount, fees, taxes, ratio, null, null);

    [Fact]
    public async Task Buy_CreatesNeutralCashBookingOnSettlementAccount()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);

        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100, fees: 4.9m));

        var booking = Assert.Single((await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items);
        Assert.Equal((-1004.9m, TransactionKind.SecurityTrade, "iShares Core MSCI World"), (booking.Amount, booking.Kind, booking.Counterparty));
        Assert.Contains("Kauf 10 Stk.", booking.Purpose);
        var summary = await new AccountService(db.Factory).GetSummariesAsync(false);
        Assert.Equal(8995.1m, summary.Single().Balance);
    }

    [Fact]
    public async Task Dividend_IsIncomeWithTaxAsExpense()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));

        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Dividend, "2025-03-20", amount: 12m, taxes: 3.17m));

        var result = await new TransactionService(db.Factory).QueryAsync(new TransactionFilter());
        var dividend = result.Items.Single(i => i.Kind == TransactionKind.Regular);
        Assert.Equal((8.83m, "Aufgeteilt (2)"), (dividend.Amount, dividend.CategoryText));
        Assert.Equal((12m, 3.17m), (result.Summary.Income, result.Summary.Expenses));
    }

    [Fact]
    public async Task Overselling_IsRejected_AlsoWhenEditingEarlierBuy()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var buy = await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Sell, "2025-02-15", 8, 110));

        await Assert.ThrowsAsync<DomainException>(() => s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Sell, "2025-03-01", 3, 110)));
        await Assert.ThrowsAsync<DomainException>(() => s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 5, 100, id: buy)));
        await Assert.ThrowsAsync<DomainException>(() => s.Transactions.DeleteAsync(buy));
    }

    [Fact]
    public async Task EditAndDelete_KeepCashBookingInSync()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var id = await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));
        var transactions = new TransactionService(db.Factory);

        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-16", 12, 100, id: id));
        var booking = Assert.Single((await transactions.QueryAsync(new TransactionFilter())).Items);
        Assert.Equal((-1200m, new DateOnly(2025, 1, 16)), (booking.Amount, booking.BookingDate));

        await s.Transactions.DeleteAsync(id);
        Assert.Empty((await transactions.QueryAsync(new TransactionFilter())).Items);
    }

    [Fact]
    public async Task CashBooking_CannotBeChangedOutsideTheDepot()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var id = await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Dividend, "2025-03-20", amount: 12m));
        var transactions = new TransactionService(db.Factory);
        var booking = Assert.Single((await transactions.QueryAsync(new TransactionFilter())).Items);

        var details = await transactions.GetAsync(booking.Id);
        Assert.Equal(id, details!.SecurityTransactionId);
        await Assert.ThrowsAsync<DomainException>(() => transactions.DeleteAsync(booking.Id));
        await Assert.ThrowsAsync<DomainException>(() => transactions.SaveAsync(new TransactionDraft(booking.Id, s.Giro, booking.BookingDate, null,
            1m, "x", null, "y", null, null, [new SplitLine(1m, null)], [])));
    }

    [Fact]
    public async Task Split_HasNoCashBookingAndAdjustsQuantity()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));

        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Split, "2025-06-01", ratio: 2));

        Assert.Single((await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items);
        var position = (await new DepotService(db.Factory).GetSummariesAsync(new DateOnly(2025, 12, 31))).Single().Positions.Single();
        Assert.Equal((20m, 50m), (position.State.Quantity, position.State.AverageCost));
    }

    [Fact]
    public async Task Summary_ValuesPositionsWithLatestPrice_AndDashboardCountsDepot()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2024-01-02", 10, 100));
        var securities = new SecurityService(db.Factory);
        await securities.SavePriceAsync(s.SecurityId, new DateOnly(2024, 12, 30), 110m);
        await securities.SavePriceAsync(s.SecurityId, new DateOnly(2025, 6, 30), 999m); // nach dem Stichtag

        var summary = (await new DepotService(db.Factory).GetSummariesAsync(new DateOnly(2025, 1, 1))).Single();

        Assert.Equal((1100m, 1000m, 100m, 0.1m), (summary.MarketValue, summary.CostBasis, summary.UnrealizedGain, summary.UnrealizedGainPercent));
        Assert.InRange((double)summary.Irr!, 0.099, 0.101);
        Assert.Equal(0, summary.PositionsWithoutPrice);

        var dashboard = await new DashboardService(db.Factory).GetAsync(new DateOnly(2025, 1, 1));
        Assert.Equal(1100m, Assert.Single(dashboard.Depots).MarketValue);
        Assert.Equal(9000m + 1100m, dashboard.NetWorth);
    }

    [Fact]
    public async Task PositionWithoutPrice_IsValuedAtCost()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100, fees: 5));

        var summary = (await new DepotService(db.Factory).GetSummariesAsync(new DateOnly(2025, 2, 1))).Single();

        Assert.Equal((1005m, 1, 0m), (summary.MarketValue, summary.PositionsWithoutPrice, summary.UnrealizedGain));
    }

    private static readonly DateOnly PlanToday = new(2025, 4, 15);

    /// <summary>
    /// Sparplan 250 € zum 1., Käufe vor dem Anlegen des Plans importiert: Januar laut Beleg Sparplan, März über genau die Sparrate,
    /// Februar ein anderer Kauf (kein Vorschlag), April fehlt.
    /// </summary>
    private static async Task<(SavingsPlanService Plans, int PlanId, Setup S)> CreatePlanWithImportedBuysAsync(TestDatabase db)
    {
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-02", qty: 2.5m, price: 100m)
            with { Notes = SecurityTransactionNotes.FromDocument(true, "1", "jan.pdf") });
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-02-03", qty: 1m, price: 99m));
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-03-01", qty: 2.5m, price: 100m));
        var plans = new SavingsPlanService(db.Factory);
        var planId = await plans.SaveAsync(new SavingsPlanDraft(null, s.DepotId, s.SecurityId, 250m, RecurrenceInterval.Monthly, 1,
            new DateOnly(2025, 1, 1), null, true));
        return (plans, planId, s);
    }

    [Fact]
    public async Task SavingsPlan_SuggestsImportedBuysWithoutLinkingThem()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (plans, _, s) = await CreatePlanWithImportedBuysAsync(db);

        var view = Assert.Single(await plans.GetAllAsync(s.DepotId, PlanToday));

        Assert.Equal([new DateOnly(2025, 1, 1), new DateOnly(2025, 2, 1), new DateOnly(2025, 3, 1), new DateOnly(2025, 4, 1)], view.OpenDueDates);
        Assert.Equal([true, false, true, false], view.OpenExecutions.Select(e => e.HasSuggestion));
    }

    [Fact]
    public async Task SavingsPlan_CandidatesForDueDate_MarkSuggestionAndReasons()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (plans, planId, _) = await CreatePlanWithImportedBuysAsync(db);

        // Februar: nur der Kauf vom 03.02. liegt im Umfeld von ±20 Tagen – angeboten, aber kein Vorschlag (passt nicht zur Sparrate).
        var february = Assert.Single(await plans.GetCandidatesAsync(planId, new DateOnly(2025, 2, 1), PlanToday));
        Assert.Equal((new DateOnly(2025, 2, 3), false, false), (february.Date, february.IsSuggested, february.AmountMatches));

        var january = (await plans.GetCandidatesAsync(planId, new DateOnly(2025, 1, 1), PlanToday))[0];
        Assert.Equal((true, true, true, "jan.pdf"), (january.IsSuggested, january.MarkedAsSavingsPlan, january.AmountMatches, january.DocumentFileName));
    }

    [Fact]
    public async Task SavingsPlan_LinkAllSuggested_LinksOnlySuggestions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (plans, planId, s) = await CreatePlanWithImportedBuysAsync(db);

        Assert.Equal(2, await plans.LinkAllSuggestedAsync(planId, PlanToday));

        var view = Assert.Single(await plans.GetAllAsync(s.DepotId, PlanToday));
        Assert.Equal([new DateOnly(2025, 2, 1), new DateOnly(2025, 4, 1)], view.OpenDueDates);
    }

    [Fact]
    public async Task SavingsPlan_LinkSingleBuy_AndSkipAndUndoSkip()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (plans, planId, s) = await CreatePlanWithImportedBuysAsync(db);
        var february = (await plans.GetCandidatesAsync(planId, new DateOnly(2025, 2, 1), PlanToday))[0];

        await plans.LinkAsync(planId, february.TransactionId);
        await plans.SetSkippedAsync(planId, new DateOnly(2025, 4, 1), skipped: true);

        var view = Assert.Single(await plans.GetAllAsync(s.DepotId, PlanToday));
        Assert.Equal([new DateOnly(2025, 1, 1), new DateOnly(2025, 3, 1)], view.OpenDueDates);
        Assert.Equal([new DateOnly(2025, 4, 1)], view.Skipped);

        await plans.SetSkippedAsync(planId, new DateOnly(2025, 4, 1), skipped: false);
        Assert.Contains(new DateOnly(2025, 4, 1), Assert.Single(await plans.GetAllAsync(s.DepotId, PlanToday)).OpenDueDates);
        await Assert.ThrowsAsync<MoneyPenny.Domain.Common.DomainException>(() => plans.LinkAsync(planId, february.TransactionId));
    }

    [Fact]
    public void Notes_RecognizeDocumentAndSavingsPlan()
    {
        var notes = SecurityTransactionNotes.FromDocument(true, "492482714.001", "20260917_Abrechnung.pdf");

        Assert.Equal("Sparplan · Order 492482714.001 · Beleg 20260917_Abrechnung.pdf", notes);
        Assert.Equal("20260917_Abrechnung.pdf", SecurityTransactionNotes.DocumentFileName(notes));
        Assert.True(SecurityTransactionNotes.IsSavingsPlan(notes));
        Assert.Null(SecurityTransactionNotes.DocumentFileName(SecurityTransactionNotes.SavingsPlan));
    }

    private sealed class FixedPrices(string name, params (int SecurityId, decimal Price)[] prices) : IPriceProvider
    {
        public string Name => name;
        public List<int> AskedFor { get; } = [];

        public Task<IReadOnlyList<PriceQuote>> GetLatestPricesAsync(IReadOnlyCollection<Security> securities, CancellationToken ct = default)
        {
            AskedFor.AddRange(securities.Select(s => s.Id));
            return Task.FromResult<IReadOnlyList<PriceQuote>>(prices.Where(p => securities.Any(s => s.Id == p.SecurityId))
                .Select(p => new PriceQuote(p.SecurityId, new DateOnly(2026, 11, 19), p.Price, "EUR")).ToList());
        }
    }

    [Fact]
    public async Task PriceUpdate_AsksLaterSourcesOnlyForMissing_AndReportsNotFound()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var securities = new SecurityService(db.Factory);
        var other = await securities.SaveAsync(new SecurityDraft(null, "Muster AG", "DE0007164600", null, SecurityType.Stock,
            AssetClass.Equities, DistributionPolicy.NotApplicable, "EUR", null));
        var first = new FixedPrices("Quelle 1", (s.SecurityId, 105.5m));
        var second = new FixedPrices("Quelle 2");

        var result = await new PriceUpdateService(db.Factory, [first, second]).UpdateAllAsync();

        Assert.Equal(1, result.Saved);
        Assert.Equal(["Muster AG"], result.NotFound);
        Assert.Equal([other], second.AskedFor);
        Assert.Equal(105.5m, (await securities.GetLatestPricesAsync(new DateOnly(2026, 11, 20)))[s.SecurityId].Price);
    }

    [Fact]
    public async Task PriceUpdate_SkipsSecuritiesWhosePositionsAreClosed()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var securities = new SecurityService(db.Factory);
        var dissolved = await securities.SaveAsync(new SecurityDraft(null, "Aufgelöster ETF", "DE0007164600", null, SecurityType.Etf,
            AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null));
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-02", qty: 2m, price: 100m));
        await s.Transactions.SaveAsync(new SecurityTransactionDraft(null, s.DepotId, dissolved, SecurityTransactionType.Buy,
            new DateOnly(2025, 1, 2), 5m, 50m, 0, 0, 0, null, null, null));
        await s.Transactions.SaveAsync(new SecurityTransactionDraft(null, s.DepotId, dissolved, SecurityTransactionType.Sell,
            new DateOnly(2025, 6, 2), 5m, 55m, 0, 0, 0, null, null, null));
        var provider = new FixedPrices("Quelle", (s.SecurityId, 105.5m));

        var result = await new PriceUpdateService(db.Factory, [provider]).UpdateAllAsync();

        Assert.Equal([s.SecurityId], provider.AskedFor);
        Assert.Equal(1, result.Saved);
        Assert.Empty(result.NotFound);
    }

    private sealed class FixedHistory(params (string Date, decimal Price)[] days) : IPriceHistoryProvider
    {
        public string Name => "Historie";
        public DateOnly? AskedFrom { get; private set; }

        public Task<IReadOnlyList<PriceQuote>> GetHistoryAsync(Security security, DateOnly from, CancellationToken ct = default)
        {
            AskedFrom = from;
            return Task.FromResult<IReadOnlyList<PriceQuote>>(days.Select(d => new PriceQuote(security.Id, DateOnly.Parse(d.Date), d.Price, "EUR"))
                .Where(q => q.Date >= from).ToList());
        }
    }

    [Fact]
    public async Task PriceHistory_LoadsFromFirstBuy_KeepsExisting_AndSkipsSecuritiesWithoutTransactions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-02", qty: 1m, price: 100m));
        var securities = new SecurityService(db.Factory);
        await securities.SaveAsync(new SecurityDraft(null, "Nie gekauft", "DE0007164600", null, SecurityType.Stock,
            AssetClass.Equities, DistributionPolicy.NotApplicable, "EUR", null));
        var history = new FixedHistory(("2024-12-30", 98m), ("2025-01-02", 100m), ("2025-01-03", 101m));
        var service = new PriceHistoryService(db.Factory, [history]);

        var first = await service.LoadAsync();
        var second = await service.LoadAsync();

        Assert.Equal(new DateOnly(2025, 1, 2), history.AskedFrom);
        Assert.Equal((2, 1), (first.Added, first.Securities));
        Assert.Empty(first.NotFound);
        Assert.Equal(0, second.Added);
        Assert.Equal(101m, (await securities.GetLatestPricesAsync(new DateOnly(2025, 1, 10)))[s.SecurityId].Price);
    }

    [Fact]
    public async Task TaxExemption_SumsUsageFromTransactions()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var plans = new SavingsPlanService(db.Factory);
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        await plans.SaveExemptionAsync(bankId, 2025, 1000m);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Dividend, "2025-03-20", amount: 40m) with { ExemptionUsed = 40m });
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Dividend, "2024-03-20", amount: 30m) with { ExemptionUsed = 30m });

        var exemption = Assert.Single(await plans.GetExemptionsAsync(2025));

        Assert.Equal((1000m, 40m, 960m), (exemption.Amount, exemption.Used, exemption.Remaining));
    }

    [Fact]
    public async Task Securities_RequireValidUniqueIsin()
    {
        await using var db = await TestDatabase.CreateAsync();
        await CreateAsync(db);
        var service = new SecurityService(db.Factory);

        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(new SecurityDraft(null, "Kaputt", "IE00B4L5Y984", null,
            SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null)));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(new SecurityDraft(null, "Doppelt", MsciWorld.ToLowerInvariant(), null,
            SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null)));
    }

    [Fact]
    public async Task PreciousMetal_NeedsNoIsin_ButMetalAndFineWeight()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new SecurityService(db.Factory);
        SecurityDraft Coin(string isin, Metal? metal, decimal? grams) => new(null, "Maple Leaf 1 oz", isin, "abc", SecurityType.PreciousMetal,
            AssetClass.Commodities, DistributionPolicy.NotApplicable, "EUR", "XAU", metal, grams);

        var id = await service.SaveAsync(Coin("", Metal.Gold, PreciousMetals.TroyOunceGrams));

        var saved = await service.GetAsync(id);
        Assert.Equal("", saved!.Isin);
        Assert.Null(saved.Wkn);
        Assert.Null(saved.Symbol);
        Assert.Equal(Metal.Gold, saved.Metal);
        Assert.Equal(PreciousMetals.TroyOunceGrams, saved.FineWeightGrams);
        await service.SaveAsync(Coin("", Metal.Silver, 100m));
        Assert.Equal(2, (await service.GetAllAsync()).Count(s => s.Isin == ""));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Coin("", null, 31.1m)));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Coin("", Metal.Silver, null)));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Coin("", Metal.Silver, 0m)));
    }

    [Fact]
    public async Task Etc_StillNeedsValidIsin()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new SecurityService(db.Factory);

        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(new SecurityDraft(null, "Gold-ETC", "", null,
            SecurityType.Etc, AssetClass.Commodities, DistributionPolicy.NotApplicable, "EUR", null)));
    }

    [Fact]
    public async Task DepotWithTransactions_CannotBeDeleted_SettlementAccountProtected()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 1, 100));

        await Assert.ThrowsAsync<DomainException>(() => new DepotService(db.Factory).DeleteAsync(s.DepotId));
        await Assert.ThrowsAsync<DomainException>(() => new SecurityService(db.Factory).DeleteAsync(s.SecurityId));
    }

    [Fact]
    public async Task Positions_CompareWithPreviousPrice_AndChartListsPricesAndTrades()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2026-11-02", 10, 100));
        var prices = new SecurityService(db.Factory);
        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2026, 11, 19), 100m, PriceSource.Provider);
        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2026, 11, 20), 102m, PriceSource.Provider);
        var depots = new DepotService(db.Factory);

        var position = (await depots.GetSummariesAsync(new DateOnly(2026, 11, 20))).Single().Positions.Single();
        var chart = await depots.GetPriceChartAsync(s.DepotId, s.SecurityId);

        Assert.Equal((0.02m, 1000m), (position.ChangeSincePrevious, position.PreviousMarketValue));
        Assert.Equal([100m, 102m], chart.Prices.Select(p => p.Price));
        var trade = Assert.Single(chart.Trades);
        Assert.Equal((new DateOnly(2026, 11, 2), 100m, true), (trade.Date, trade.Price, trade.IsBuy));
    }

    [Fact]
    public async Task ArchivedDepot_IsLeftOutOfAggregatedReports_ButStillAvailableByItself()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));
        var reports = new WealthReportService(db.Factory);
        var from = new DateOnly(2025, 1, 1);
        var to = new DateOnly(2025, 2, 1);
        Assert.True((await reports.GetDepotReportAsync(from, to, null, to)).HasTransactions);

        await new DepotService(db.Factory).SetArchivedAsync(s.DepotId, true);

        Assert.False((await reports.GetDepotReportAsync(from, to, null, to)).HasTransactions);
        Assert.DoesNotContain((await reports.GetWealthAsync(from, to)).Series, x => x.Name == "ING Depot");
        Assert.True((await reports.GetDepotReportAsync(from, to, s.DepotId, to)).HasTransactions);
    }

    [Fact]
    public async Task TimeWeightedReturn_AppearsOnDepotSummaryAndReport_OnlyWithCompletePrices()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var prices = new SecurityService(db.Factory);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-02", 10, 100));
        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2025, 1, 2), 100m);
        var asOf = new DateOnly(2025, 3, 31);
        var depots = new DepotService(db.Factory);
        var reports = new WealthReportService(db.Factory);

        Assert.Null(Assert.Single(await depots.GetSummariesAsync(asOf)).TimeWeighted); // letzter Kurs fast drei Monate alt

        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2025, 3, 31), 105m);

        Assert.Equal(0.05m, Assert.Single(await depots.GetSummariesAsync(asOf)).TimeWeighted!.Total);
        Assert.Equal(0.05m, (await reports.GetDepotReportAsync(new DateOnly(2025, 1, 1), asOf, null, asOf)).TimeWeighted!.Total);
    }

    [Fact]
    public async Task DepotFlow_SplitsTheChangeOfTheDepotValue_AndLeavesArchivedDepotsOut()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-01-15", 10, 100));
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-02-10", 5, 100, fees: 2));
        var prices = new SecurityService(db.Factory);
        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2025, 1, 31), 100m);
        await prices.SavePriceAsync(s.SecurityId, new DateOnly(2025, 2, 28), 110m);
        var flows = new DepotFlowService(db.Factory);
        var (from, to) = (new DateOnly(2025, 2, 1), new DateOnly(2025, 2, 28));

        var graph = await flows.GetAsync(from, to);

        var depot = DepotFlowBuilder.DepotId(s.DepotId);
        Assert.Equal("ING Depot", graph.Nodes.Single(n => n.Id == depot).Label);
        Assert.Equal((1000m, 502m, 150m), Bands(graph, ("start", depot), ("kauf", depot), ("kursgewinn", depot)));
        Assert.Equal((2m, 1650m), (Band(graph, depot, "gebuehren"), Band(graph, depot, "end")));
        Assert.Equal(0m, Assert.Single(graph.Checks).Difference);

        var detailed = await flows.GetAsync(from, to, levels: 3, groupOf: security => $"Gruppe {security.Type}");
        Assert.Equal(1650m, Band(detailed, depot, "gruppe:Gruppe Etf"));
        Assert.Equal(1650m, Band(detailed, "gruppe:Gruppe Etf", $"position:{s.SecurityId}"));
        Assert.Equal("iShares Core MSCI World", detailed.Nodes.Single(n => n.Id == $"position:{s.SecurityId}").Label);

        await new DepotService(db.Factory).SetArchivedAsync(s.DepotId, true);

        Assert.Empty((await flows.GetAsync(from, to)).Nodes);
        Assert.NotEmpty((await flows.GetAsync(from, to, s.DepotId)).Nodes);

        static decimal Band(DepotFlowGraph g, string source, string target) => g.Links.Single(l => l.SourceId == source && l.TargetId == target).Value;
        static (decimal, decimal, decimal) Bands(DepotFlowGraph g, (string, string) a, (string, string) b, (string, string) c) =>
            (Band(g, a.Item1, a.Item2), Band(g, b.Item1, b.Item2), Band(g, c.Item1, c.Item2));
    }

    [Fact]
    public async Task InvestedSavings_CountsTransfersToSavingsAccountsAndBuysPerDepot()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var tagesgeld = await db.CreateAccountAsync("Tagesgeld", 0m, MoneyPenny.Domain.Banking.AccountType.Savings, new DateOnly(2024, 1, 1));
        var transactions = new TransactionService(db.Factory);
        await transactions.SaveTransferAsync(new TransferDraft(null, s.Giro, tagesgeld, new DateOnly(2025, 3, 5), 300m, "Sparen"));
        await transactions.SaveTransferAsync(new TransferDraft(null, tagesgeld, s.Giro, new DateOnly(2025, 3, 20), 50m, "Entnahme"));
        await s.Transactions.SaveAsync(Draft(s, SecurityTransactionType.Buy, "2025-03-10", 2.5m, 100));
        var reports = new CashflowReportService(db.Factory);

        var result = await reports.GetInvestedSavingsAsync(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31));

        Assert.Equal([new SavingsTarget("Tagesgeld", 250m), new SavingsTarget("ING Depot", 250m)], result.Targets);
        Assert.Equal(500m, result.Total);
        Assert.Equal(0m, (await reports.GetInvestedSavingsAsync(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31),
            new HashSet<int> { tagesgeld })).Total);
    }
}
