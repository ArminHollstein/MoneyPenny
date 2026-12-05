using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

/// <summary>Kontoauszüge in beliebiger Reihenfolge importieren: eine ältere Datei zieht den Anfang des Kontos vor.</summary>
public class ImportOrderTests
{
    private static byte[] Statement(string rows) => Encoding.UTF8.GetBytes(
        $"""
        Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        {rows}
        """);

    /// <summary>Oktober: 1.000 € Anfang, Gehalt und Miete → 2.200 €.</summary>
    private static readonly byte[] October = Statement(
        """
        03.10.2026;03.10.2026;Vermieter;Dauerauftrag;Miete;2.200,00;EUR;-800,00;EUR
        01.10.2026;01.10.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt;3.000,00;EUR;2.000,00;EUR
        """);

    /// <summary>November: schließt an Oktober an (2.200 €) → 3.400 €.</summary>
    private static readonly byte[] November = Statement(
        """
        03.11.2026;03.11.2026;Vermieter;Dauerauftrag;Miete;3.400,00;EUR;-800,00;EUR
        01.11.2026;01.11.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt;4.200,00;EUR;2.000,00;EUR
        """);

    private static async Task<int> CreateGiroAsync(TestDatabase db)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        return await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, "DE89370400440532013000", "EUR", 0m, new DateOnly(2026, 11, 17), null, null, null, null));
    }

    private static async Task<(ImportPreview Preview, ImportResult Result)> ImportAsync(ImportService service, byte[] file, int giro)
    {
        var profile = (await service.DetectAsync(file)).Profile!;
        var preview = await service.PreviewAsync("auszug.csv", file, profile.Id, giro);
        var decisions = preview.Rows.Where(r => r.SelectedByDefault).Select(r => new ImportDecision(r.Index, null, false)).ToList();
        return (preview, await service.ImportAsync(preview, decisions, new ImportOptions(CreateCheckpoint: true, ApplyOpeningBalance: true)));
    }

    [Fact]
    public async Task OlderFileAfterNewerOne_MovesOpeningBack_AndBalances()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = new ImportService(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());

        var (_, novemberResult) = await ImportAsync(service, November, giro);
        Assert.True(novemberResult.Reconciliation!.Value.IsBalanced);

        var (octoberPreview, octoberResult) = await ImportAsync(service, October, giro);

        Assert.True(octoberPreview.StartsBeforeAccountOpening);
        Assert.Equal(octoberPreview.AccountOpening.Balance, octoberPreview.FileBalanceBeforeAccountOpening);
        Assert.True(octoberResult.Reconciliation!.Value.IsBalanced);
        var account = (await new AccountService(db.Factory).GetAllAsync(false)).Single();
        Assert.Equal((1000m, new DateOnly(2026, 10, 1)), (account.OpeningBalance, account.OpeningDate));
        Assert.Equal(3400m, (await new AccountService(db.Factory).GetSummariesAsync(false)).Single().Balance);
    }

    [Fact]
    public async Task Undo_RestoresPreviousOpening_UnlessLaterImportChangedIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = new ImportService(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());
        var (_, november) = await ImportAsync(service, November, giro);
        var (_, october) = await ImportAsync(service, October, giro);

        // November wurde vor Oktober importiert und Oktober hat den Anfang danach geändert: November rückgängig lässt ihn stehen.
        await service.UndoAsync(november.BatchId);
        var afterNovemberUndo = (await new AccountService(db.Factory).GetAllAsync(false)).Single();
        Assert.Equal(new DateOnly(2026, 10, 1), afterNovemberUndo.OpeningDate);

        await service.UndoAsync(october.BatchId);
        var afterOctoberUndo = (await new AccountService(db.Factory).GetAllAsync(false)).Single();
        Assert.Equal((2200m, new DateOnly(2026, 11, 1)), (afterOctoberUndo.OpeningBalance, afterOctoberUndo.OpeningDate));
    }

    [Fact]
    public async Task UndoOfFirstImport_ResetsOpeningOfEmptyAccount()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = new ImportService(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());
        var (_, november) = await ImportAsync(service, November, giro);

        await service.UndoAsync(november.BatchId);

        var account = (await new AccountService(db.Factory).GetAllAsync(false)).Single();
        Assert.Equal((0m, new DateOnly(2026, 11, 17)), (account.OpeningBalance, account.OpeningDate));
    }

    [Theory]
    [InlineData(AccountType.CapitalFormingSavings, true, true)]
    [InlineData(AccountType.Checking, false, false)]
    public void CapitalFormingSavings_HasInterestAndMaturity(AccountType type, bool interest, bool maturity) =>
        Assert.Equal((interest, maturity, false), (type.HasInterest(), type.HasMaturity(), type.IsLiability()));
}
