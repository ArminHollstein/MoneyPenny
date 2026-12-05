using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

public class DocumentImportIntegrationTests
{
    private const string GiroIban = "DE89370400440532013000";
    private static readonly DocumentSecurity Acwi = new("IE00B6R52259", "A1JMDF", "iShsV-MSCI ACWI UCITS ETF", "Registered Shares USD (Acc) oN");

    /// <summary>Sparplankauf am 16.11., Valuta 18.11., Endbetrag 100,05 €.</summary>
    private static readonly SecurityDocument SavingsPlanBuy = new(SecurityDocumentKind.Buy, "Kauf aus Sparplan", new DateOnly(2026, 11, 16), null,
        [new DocumentTransaction(SecurityTransactionType.Buy, Acwi, new DateOnly(2026, 11, 16), 2.36975m, 42.2199m, 0, 0, 0, null, -100.05m,
            new DateOnly(2026, 11, 18), "123456789.001", true)],
        [], []);

    /// <summary>Kontoauszug mit der Abbuchung des Sparplans, so wie die ING sie im CSV liefert.</summary>
    private static readonly byte[] GiroCsv = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 19.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        18.11.2026;18.11.2026;ING;Wertpapierkauf;Sparplan iShsV-MSCI ACWI;899,95;EUR;-100,05;EUR
        """);

    private sealed class FakeReader(IReadOnlyDictionary<string, SecurityDocument> documents) : ISecurityDocumentReader
    {
        public SecurityDocument Read(byte[] content) => documents[Encoding.UTF8.GetString(content)];
    }

    private sealed record Setup(TestDatabase Db, int Giro, int DepotId)
    {
        public SecurityDocumentImportService Documents(params (string Name, SecurityDocument Document)[] docs) =>
            new(Db.Factory, new FakeReader(docs.ToDictionary(d => d.Name, d => d.Document)), new SecurityService(Db.Factory),
                new SecurityTransactionService(Db.Factory));

        public ImportService Csv => new(Db.Factory, new CsvStatementParser(), new IngAccountStatementReader());
    }

    private static async Task<Setup> CreateAsync(TestDatabase db)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var giro = await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, Domain.Banking.AccountType.Checking, GiroIban, "EUR", 1000m, new DateOnly(2026, 1, 1), null, null, null, null));
        var depot = await new DepotService(db.Factory).SaveAsync(new DepotDraft(null, "Direkt-Depot", bankId, "5512345678", giro));
        return new Setup(db, giro, depot);
    }

    private static DocumentFile File(string name) => new(name + ".pdf", Encoding.UTF8.GetBytes(name));

    private static async Task<DocumentImportResult> ImportAllAsync(SecurityDocumentImportService service, int depotId, params DocumentFile[] files)
    {
        var preview = await service.PreviewAsync(depotId, files);
        return await service.ImportAsync(preview, preview.Transactions.Select(t => t.Key).ToList(), importPrices: true);
    }

    private static async Task<IReadOnlyList<TransactionListItem>> BookingsAsync(TestDatabase db) =>
        (await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items;

    [Fact]
    public async Task PdfImport_CreatesSecurityTransactionAndCashBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var service = s.Documents(("kauf", SavingsPlanBuy));

        var preview = await service.PreviewAsync(s.DepotId, [File("kauf")]);
        var entry = Assert.Single(preview.Transactions);
        Assert.Equal((DocumentEntryStatus.New, (int?)null, SecurityType.Etf, DistributionPolicy.Accumulating, -100.05m),
            (entry.Status, entry.SecurityId, entry.NewSecurity!.Type, entry.NewSecurity.DistributionPolicy, entry.CashAmount));

        var result = await service.ImportAsync(preview, [entry.Key], importPrices: true);

        Assert.Equal((1, 0, 1, 1), (result.Imported, result.Linked, result.SecuritiesCreated, result.PricesSaved));
        var booking = Assert.Single(await BookingsAsync(db));
        Assert.Equal((-100.05m, TransactionKind.SecurityTrade, new DateOnly(2026, 11, 16)), (booking.Amount, booking.Kind, booking.BookingDate));
        var transaction = Assert.Single(await new SecurityTransactionService(db.Factory).GetAllAsync(s.DepotId));
        Assert.Contains("Order 123456789.001", transaction.Notes);
    }

    [Fact]
    public async Task Preview_WithSeveralPreciousMetalsWithoutIsin_StillWorks()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var securities = new SecurityService(db.Factory);
        foreach (var (name, metal) in new[] { ("Goldmünze 1 oz", Metal.Gold), ("Silberbarren 100 g", Metal.Silver) })
        {
            await securities.SaveAsync(new SecurityDraft(null, name, "", null, SecurityType.PreciousMetal, AssetClass.Commodities,
                DistributionPolicy.NotApplicable, "EUR", null, metal, 31.1034768m));
        }

        var preview = await s.Documents(("kauf", SavingsPlanBuy)).PreviewAsync(s.DepotId, [File("kauf")]);

        Assert.Null(Assert.Single(preview.Transactions).SecurityId);
    }

    [Fact]
    public async Task PdfImport_RecognizesItsOwnDuplicates()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var service = s.Documents(("kauf", SavingsPlanBuy), ("kopie", SavingsPlanBuy));
        await ImportAllAsync(service, s.DepotId, File("kauf"));

        var preview = await service.PreviewAsync(s.DepotId, [File("kauf"), File("kopie")]);

        Assert.All(preview.Transactions, t => Assert.Equal(DocumentEntryStatus.Duplicate, t.Status));
    }

    [Fact]
    public async Task PdfAfterCsv_LinksExistingBankBooking_InsteadOfDuplicating()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var csv = s.Csv;
        var profile = (await csv.DetectAsync(GiroCsv)).Profile!;
        var csvPreview = await csv.PreviewAsync("umsatz.csv", GiroCsv, profile.Id, s.Giro);
        await csv.ImportAsync(csvPreview, [new ImportDecision(0, null, false)], new ImportOptions(false, false));

        var service = s.Documents(("kauf", SavingsPlanBuy));
        var preview = await service.PreviewAsync(s.DepotId, [File("kauf")]);
        Assert.Equal(new DateOnly(2026, 11, 18), preview.Transactions.Single().CashMatch!.Value.BookingDate);
        var result = await service.ImportAsync(preview, [0], importPrices: false);

        Assert.Equal(1, result.Linked);
        var booking = Assert.Single(await BookingsAsync(db));
        // Bankdaten bleiben, die Buchung zählt jetzt als Wertpapierhandel.
        Assert.Equal(("ING", new DateOnly(2026, 11, 18), TransactionKind.SecurityTrade), (booking.Counterparty, booking.BookingDate, booking.Kind));
    }

    [Fact]
    public async Task CsvAfterPdf_CompletesDepotBooking_AndUndoKeepsIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await ImportAllAsync(s.Documents(("kauf", SavingsPlanBuy)), s.DepotId, File("kauf"));

        var csv = s.Csv;
        var profile = (await csv.DetectAsync(GiroCsv)).Profile!;
        var preview = await csv.PreviewAsync("umsatz.csv", GiroCsv, profile.Id, s.Giro);
        var row = Assert.Single(preview.Rows);
        Assert.Equal(ImportRowStatus.DepotBooking, row.Status);

        var result = await csv.ImportAsync(preview, [new ImportDecision(0, null, false)], new ImportOptions(false, false));

        var booking = Assert.Single(await BookingsAsync(db));
        Assert.Equal(("ING", new DateOnly(2026, 11, 18), TransactionKind.SecurityTrade), (booking.Counterparty, booking.BookingDate, booking.Kind));
        Assert.Equal(ImportRowStatus.Duplicate, Assert.Single((await csv.PreviewAsync("umsatz.csv", GiroCsv, profile.Id, s.Giro)).Rows).Status);

        await csv.UndoAsync(result.BatchId);

        Assert.Single(await BookingsAsync(db));
        Assert.Single(await new SecurityTransactionService(db.Factory).GetAllAsync(s.DepotId));
    }

    [Fact]
    public async Task SavingsPlanBuy_IsAssignedToExistingPlan()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var security = await new SecurityService(db.Factory).SaveAsync(new SecurityDraft(null, Acwi.Name, Acwi.Isin, Acwi.Wkn,
            SecurityType.Etf, AssetClass.Equities, DistributionPolicy.Accumulating, "EUR", null));
        var plans = new SavingsPlanService(db.Factory);
        await plans.SaveAsync(new SavingsPlanDraft(null, s.DepotId, security, 100m, RecurrenceInterval.Monthly, 16, new DateOnly(2026, 11, 1), null, true));

        await ImportAllAsync(s.Documents(("kauf", SavingsPlanBuy)), s.DepotId, File("kauf"));

        var view = Assert.Single(await plans.GetAllAsync(s.DepotId, new DateOnly(2026, 11, 17)));
        Assert.Empty(view.OpenDueDates);
    }

    [Fact]
    public async Task DepotStatement_ComparesHoldings_AndImportsPrices()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        await ImportAllAsync(s.Documents(("kauf", SavingsPlanBuy)), s.DepotId, File("kauf"));
        var statement = new SecurityDocument(SecurityDocumentKind.DepotStatement, "Depotauszug per 30.11.2026", new DateOnly(2026, 11, 30), null, [],
            [new DocumentHolding(Acwi, 3m, 43.10m, 129.30m), new DocumentHolding(new("DE0007037129", "703712", "RWE AG"), 12m, 35.12m, 421.44m)], []);
        var service = s.Documents(("auszug", statement));

        var preview = await service.PreviewAsync(s.DepotId, [File("auszug")]);

        var acwi = preview.Holdings.Single(h => h.Data.Security.Isin == Acwi.Isin);
        Assert.Equal((2.36975m, 0.63025m, false), (acwi.BookedQuantity, acwi.Difference, acwi.Matches));
        Assert.False(preview.Holdings.Single(h => h.Data.Security.Isin == "DE0007037129").CanImportPrice);

        var result = await service.ImportAsync(preview, [], importPrices: true);

        Assert.Equal(1, result.PricesSaved);
        var price = (await new SecurityService(db.Factory).GetLatestPricesAsync(new DateOnly(2026, 12, 31))).Values.Single(p => p.Date.Month == 11 && p.Date.Day == 30);
        Assert.Equal((43.10m, PriceSource.Import), (price.Price, price.Source));
    }

    [Fact]
    public async Task SuggestsDepotByNumberOnDocument()
    {
        await using var db = await TestDatabase.CreateAsync();
        var s = await CreateAsync(db);
        var service = s.Documents(("kauf", SavingsPlanBuy with { DepotNumber = "5512345678" }));

        Assert.Equal(s.DepotId, await service.SuggestDepotAsync([File("kauf")]));
    }
}
