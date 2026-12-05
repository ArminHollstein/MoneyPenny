using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Rules;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

public class ImportIntegrationTests
{
    private const string GiroIban = "DE89370400440532013000";

    private static readonly byte[] IngGiro = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        03.11.2026;03.11.2026;Bäckerei Müller;Lastschrift;Kartenzahlung;1.480,00;EUR;-20,00;EUR
        03.11.2026;03.11.2026;Max Mustermann;Übertrag;Sparrate;1.500,00;EUR;-500,00;EUR
        01.11.2026;01.11.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt 11/2026;2.000,00;EUR;2.000,00;EUR
        """);

    private static ImportService Imports(TestDatabase db) => new(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());

    private static async Task<int> CreateGiroAsync(TestDatabase db)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        return await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, GiroIban, "EUR", 0m, new DateOnly(2026, 1, 1), null, null, null, null));
    }

    private static IReadOnlyList<ImportDecision> AcceptDefaults(ImportPreview preview) =>
        preview.Rows.Where(r => r.SelectedByDefault)
            .Select(r => new ImportDecision(r.Index, r.SuggestedCategoryId, r.Transfer is not null)).ToList();

    [Fact]
    public async Task Detect_FindsIngProfileAndAccountByIban()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);

        var detection = await Imports(db).DetectAsync(IngGiro);

        Assert.Equal("ING (CSV-Export)", detection.Profile!.Name);
        Assert.Equal(giro, detection.AccountId);
    }

    [Fact]
    public async Task Detect_FallsBackToIbanInFileName_WhenFileHasNoPreamble()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var withoutPreamble = Encoding.UTF8.GetBytes(
            "Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung\n" +
            "03.11.2026;03.11.2026;Bäckerei;Lastschrift;Brot;1,00;EUR;-1,00;EUR");

        var byName = await Imports(db).DetectAsync(withoutPreamble, $"20261116_Umsatzanzeige_{GiroIban}.csv");
        var unknown = await Imports(db).DetectAsync(withoutPreamble, "20261116_Umsatzanzeige.csv");

        Assert.Equal(giro, byName.AccountId);
        Assert.Null(unknown.AccountId);
    }

    [Fact]
    public async Task FirstImport_SetsOpeningBalance_ReconcilesAndSuggestsCategories()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var gehalt = (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == "Gehalt").Id;
        await new RuleService(db.Factory).SaveAsync(new RuleDraft(null, "Gehalt", gehalt, null, true,
            [new RuleConditionDraft(RuleField.Counterparty, RuleOperator.Contains, "Musterfirma", null, null)]));
        var service = Imports(db);
        var profile = (await service.DetectAsync(IngGiro)).Profile!;

        var preview = await service.PreviewAsync("umsatz.csv", IngGiro, profile.Id, giro);

        Assert.Equal(3, preview.Count(ImportRowStatus.New));
        Assert.True(preview.AccountIsEmpty);
        Assert.Equal((new DateOnly(2026, 11, 1), 0m), (preview.OpeningBalance!.Value.Date, preview.OpeningBalance.Value.Balance));
        Assert.Equal(1480m, preview.ClosingBalance!.Value.Balance);
        Assert.Equal(gehalt, preview.Rows.Single(r => r.Counterparty == "Musterfirma GmbH").SuggestedCategoryId);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));

        Assert.Equal(3, result.Imported);
        Assert.True(result.Reconciliation!.Value.IsBalanced);
        var account = await new AccountService(db.Factory).GetAsync(giro);
        Assert.Equal(new DateOnly(2026, 11, 1), account!.OpeningDate);
        Assert.Equal(1480m, (await new AccountService(db.Factory).GetSummariesAsync(false)).Single().Balance);
    }

    [Fact]
    public async Task Import_ReportsNewDirectDebitsAndUnusuallyHighExpenses_ButNotKnownOnes()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var transactions = new TransactionService(db.Factory);
        foreach (var month in new[] { 7, 8, 9 })
        {
            await transactions.SaveAsync(new TransactionDraft(null, giro, new DateOnly(2026, month, 5), null, -20m,
                "Bäckerei Müller", null, "Kartenzahlung", "Lastschrift", null, [new SplitLine(-20m, null)], []));
        }
        var file = Encoding.UTF8.GetBytes(
            """
            Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00

            IBAN;DE89 3704 0044 0532 0130 00
            Kontoname;Girokonto

            Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
            12.11.2026;12.11.2026;Möbelhaus Beispiel;Lastschrift;Sofa;100,00;EUR;-900,00;EUR
            10.11.2026;10.11.2026;Streamingdienst;Lastschrift;Abo;1.000,00;EUR;-12,99;EUR
            03.11.2026;03.11.2026;Bäckerei Müller;Lastschrift;Kartenzahlung;1.012,99;EUR;-20,00;EUR
            """);
        var service = Imports(db);
        var preview = await service.PreviewAsync("umsatz.csv", file, (await service.DetectAsync(file)).Profile!.Id, giro);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, false));

        Assert.Equal(3, result.Imported);
        Assert.Equal(
            [("Möbelhaus Beispiel", UnusualReason.NewDirectDebit | UnusualReason.UnusuallyHigh), ("Streamingdienst", UnusualReason.NewDirectDebit)],
            result.Unusual.OrderBy(u => u.Booking.Counterparty).Select(u => (u.Booking.Counterparty, u.Reason)));
    }

    [Fact]
    public async Task FirstImportIntoEmptyAccount_ReportsNothingUnusual()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = Imports(db);
        var preview = await service.PreviewAsync("umsatz.csv", IngGiro, (await service.DetectAsync(IngGiro)).Profile!.Id, giro);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, false, UnusualAmountThreshold: 10m));

        Assert.Empty(result.Unusual);
    }

    [Fact]
    public async Task ReImportingSameFile_MarksAllRowsAsDuplicates()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = Imports(db);
        var profileId = (await service.DetectAsync(IngGiro)).Profile!.Id;
        var first = await service.PreviewAsync("a.csv", IngGiro, profileId, giro);
        await service.ImportAsync(first, AcceptDefaults(first), new ImportOptions(false, false));

        var second = await service.PreviewAsync("a.csv", IngGiro, profileId, giro);

        Assert.All(second.Rows, r => Assert.Equal(ImportRowStatus.Duplicate, r.Status));
        await Assert.ThrowsAsync<Domain.Common.DomainException>(() =>
            service.ImportAsync(second, AcceptDefaults(second), new ImportOptions(false, false)));
    }

    [Fact]
    public async Task ManuallyEnteredBooking_IsFlaggedAsPossibleDuplicate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, giro, new DateOnly(2026, 11, 3), null, -20m,
            "Bäckerei Müller", null, "von Hand", null, null, [new SplitLine(-20m, null)], []));
        var service = Imports(db);

        var preview = await service.PreviewAsync("a.csv", IngGiro, (await service.DetectAsync(IngGiro)).Profile!.Id, giro);

        var bakery = preview.Rows.Single(r => r.Counterparty == "Bäckerei Müller");
        Assert.Equal(ImportRowStatus.PossibleDuplicate, bakery.Status);
        Assert.False(bakery.SelectedByDefault);
        Assert.False(preview.AccountIsEmpty);
    }

    [Fact]
    public async Task Transfer_IsLinkedToCounterpartAndUndoRestoresIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var extra = await db.CreateAccountAsync("Extra-Konto", 0m, AccountType.Savings);
        var transactions = new TransactionService(db.Factory);
        var counterpartId = await transactions.SaveAsync(new TransactionDraft(null, extra, new DateOnly(2026, 11, 4), null, 500m,
            "Max Mustermann", null, "Sparrate", null, null, [new SplitLine(500m, null)], [], ApplyRules: false));
        var service = Imports(db);

        var preview = await service.PreviewAsync("a.csv", IngGiro, (await service.DetectAsync(IngGiro)).Profile!.Id, giro);
        var savingsRow = preview.Rows.Single(r => r.Amount == -500m);
        Assert.Equal((counterpartId, "Extra-Konto"), (savingsRow.Transfer!.TransactionId, savingsRow.Transfer.AccountName));

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));
        Assert.Equal(1, result.TransfersLinked);
        var all = await transactions.QueryAsync(new TransactionFilter());
        Assert.Equal(2, all.Items.Count(i => i.Kind == TransactionKind.Transfer));
        Assert.Equal((2000m, 20m), (all.Summary.Income, all.Summary.Expenses));

        var history = Assert.Single(await service.GetHistoryAsync());
        Assert.Equal((3, 3), (history.RowCount, history.RemainingTransactions));

        Assert.Equal(new ImportUndoResult(3, 0), await service.UndoAsync(result.BatchId));
        var remaining = Assert.Single((await transactions.QueryAsync(new TransactionFilter())).Items);
        Assert.Equal((counterpartId, TransactionKind.Regular), (remaining.Id, remaining.Kind));
        Assert.Empty(await service.GetHistoryAsync());
        Assert.Empty(await new AccountService(db.Factory).GetCheckpointsAsync(giro));
    }

    [Fact]
    public async Task BuiltInProfile_IsRefreshedOnUnlock_AndCannotBeEdited()
    {
        await using var db = await TestDatabase.CreateAsync();
        var profiles = new ImportProfileService(db.Factory, new CsvStatementParser());
        var ing = (await profiles.GetAllAsync()).Single(p => p.IsBuiltIn);

        // Stand vor der Korrektur simulieren: Profil ohne Spaltennamen.
        await using (var uow = db.Factory.Create())
        {
            var stored = (await uow.Imports.FindProfileAsync(ing.Id))!;
            (CsvLayout.Ing with { HeaderNames = null }).ApplyTo(stored);
            await uow.SaveChangesAsync();
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Assert.Equal(Application.Abstractions.UnlockResult.Success, await db.Session.UnlockAsync(TestDatabase.Password));

        var refreshed = (await profiles.GetAllAsync()).Single(p => p.IsBuiltIn);
        Assert.Equal(CsvLayout.Ing, CsvLayout.FromProfile(refreshed));
        await Assert.ThrowsAsync<Domain.Common.DomainException>(() => profiles.SaveAsync(refreshed.Id, "geändert", CsvLayout.Ing));
    }

    [Fact]
    public async Task NewHeader_IsUnconfirmedUntilImported_AndRememberedAcrossProfileRefresh()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = Imports(db);
        var profileId = (await service.DetectAsync(IngGiro)).Profile!.Id;

        var first = await service.PreviewAsync("a.csv", IngGiro, profileId, giro);
        Assert.False(first.Mapping.IsConfirmed);
        Assert.Equal("Betrag", first.Mapping.Header[first.Mapping.Columns.Amount!.Value]);
        Assert.Equal("-20,00", first.Mapping.SampleValues[first.Mapping.Columns.Amount.Value]);

        await service.ImportAsync(first, AcceptDefaults(first), new ImportOptions(false, false));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        await db.Session.UnlockAsync(TestDatabase.Password); // aktualisiert das mitgelieferte Profil

        Assert.True((await service.PreviewAsync("a.csv", IngGiro, profileId, giro)).Mapping.IsConfirmed);
    }

    [Fact]
    public async Task ColumnOverride_ChangesParsing_AndConfirmedMappingWinsNextTime()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = Imports(db);
        var profileId = (await service.DetectAsync(IngGiro)).Profile!.Id;
        var detected = (await service.PreviewAsync("a.csv", IngGiro, profileId, giro)).Mapping.Columns;

        // Absichtlich "falsch": Betrag aus der Saldo-Spalte lesen.
        var overridden = detected with { Amount = detected.Balance };
        var preview = await service.PreviewAsync("a.csv", IngGiro, profileId, giro, overridden);

        Assert.False(preview.Mapping.IsConfirmed);
        Assert.Equal([1480m, 1500m, 2000m], preview.Rows.Select(r => r.Amount));

        await service.ImportAsync(preview, [new ImportDecision(0, null, false)], new ImportOptions(false, false));
        var again = await service.PreviewAsync("a.csv", IngGiro, profileId, giro);
        Assert.True(again.Mapping.IsConfirmed);
        Assert.Equal(overridden, again.Mapping.Columns);
    }

    [Fact]
    public async Task UserCanOverrideCategoryAndSkipRows()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var baeckerei = (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == "Bäckerei").Id;
        var service = Imports(db);
        var preview = await service.PreviewAsync("a.csv", IngGiro, (await service.DetectAsync(IngGiro)).Profile!.Id, giro);
        var bakeryRow = preview.Rows.Single(r => r.Counterparty == "Bäckerei Müller");

        await service.ImportAsync(preview, [new ImportDecision(bakeryRow.Index, baeckerei, false)], new ImportOptions(false, false));

        var item = Assert.Single((await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items);
        Assert.Equal("Lebensmittel › Bäckerei", item.CategoryText);
    }

    private sealed class FixedPdfReader(PdfStatement statement) : IPdfStatementReader
    {
        public PdfStatement? Read(byte[] content) => statement;
    }

    private static readonly byte[] AnyPdf = "%PDF-1.7"u8.ToArray();

    private static StatementRow PdfRow(int number, int day, decimal amount, string counterparty) =>
        new(number, new DateOnly(2026, 11, day), new DateOnly(2026, 11, day), amount, counterparty, "Text aus dem PDF", "Lastschrift", null, null, null);

    [Fact]
    public async Task PdfStatement_AfterCsv_MarksSameDateAndAmountAsPossibleDuplicate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var csv = Imports(db);
        var csvPreview = await csv.PreviewAsync("a.csv", IngGiro, (await csv.DetectAsync(IngGiro)).Profile!.Id, giro);
        await csv.ImportAsync(csvPreview, AcceptDefaults(csvPreview), new ImportOptions(false, true));

        // Gleiche Buchungen wie in der CSV, aber mit den (anderen) Texten des PDF – dazu eine neue.
        var pdf = new PdfStatement([new PdfStatementAccount(GiroIban,
        [
            PdfRow(1, 1, 2000.00m, "MUSTERFIRMA GMBH"),
            PdfRow(2, 3, -20.00m, "VISA BAECKEREI MUELLER"),
            PdfRow(3, 3, -500.00m, "MAX MUSTERMANN"),
            PdfRow(4, 4, -9.99m, "VISA STREAMING"),
        ])]);
        var service = new ImportService(db.Factory, new CsvStatementParser(), new FixedPdfReader(pdf));

        var detection = await service.DetectAsync(AnyPdf);
        var preview = await service.PreviewPdfAsync("auszug.pdf", AnyPdf, giro);

        Assert.True(detection.IsPdfStatement);
        Assert.Equal(giro, detection.AccountId);
        Assert.Null(preview.ProfileId);
        Assert.Equal([ImportRowStatus.PossibleDuplicate, ImportRowStatus.PossibleDuplicate, ImportRowStatus.PossibleDuplicate, ImportRowStatus.New],
            preview.Rows.Select(r => r.Status));
        Assert.Equal(1, (await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, false))).Imported);
    }

    [Fact]
    public async Task PdfStatement_WithSeveralAccounts_UsesTheSelectedOne()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var pdf = new PdfStatement(
        [
            new PdfStatementAccount("DE12500105171111111111", [PdfRow(1, 2, 40m, "")]),
            new PdfStatementAccount(GiroIban, [PdfRow(1, 5, 1.5m, ""), PdfRow(2, 6, 2.5m, "")]),
        ]);
        var service = new ImportService(db.Factory, new CsvStatementParser(), new FixedPdfReader(pdf));

        var preview = await service.PreviewPdfAsync("vl.pdf", AnyPdf, giro);

        Assert.Equal(2, preview.Rows.Count);
        Assert.Equal(["DE12500105171111111111"], preview.OtherIbansInFile);
    }
}
