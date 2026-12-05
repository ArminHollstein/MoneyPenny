using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

public class TextRepairIntegrationTests
{
    private const char X = '�';

    private static string Csv(string counterparty) =>
        "Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung\n" +
        $"16.01.2025;16.01.2025;{counterparty};Lastschrift;Einkauf;100,00;EUR;-20,00;EUR\n";

    private static readonly byte[] Damaged = Encoding.UTF8.GetBytes(Csv($"B{X}ckerei M{X}ller"));
    private static readonly byte[] Original = Encoding.UTF8.GetBytes(Csv("Bäckerei Müller"));

    private static ImportService Imports(TestDatabase db) => new(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());

    private static async Task<(int Giro, int ProfileId)> SetupAsync(TestDatabase db)
    {
        var giro = await db.CreateAccountAsync();
        var profileId = (await Imports(db).DetectAsync(Original)).Profile!.Id;
        return (giro, profileId);
    }

    private static IReadOnlyList<ImportDecision> All(ImportPreview p) =>
        p.Rows.Where(r => r.SelectedByDefault).Select(r => new ImportDecision(r.Index, null, false)).ToList();

    [Fact]
    public async Task DamagedImport_SuggestsFromOwnData_AndRememberedRepairAppliesToPreview()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, profileId) = await SetupAsync(db);
        var other = await db.CreateAccountAsync("Bargeld", 0m, AccountType.Cash);
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, other, new DateOnly(2025, 1, 2), null, -3m,
            "Bäckerei Müller", null, "Brötchen", null, null, [new SplitLine(-3m, null)], []));
        var service = Imports(db);

        var first = await service.PreviewAsync("a.csv", Damaged, profileId, giro);
        Assert.True(first.HasDamagedCharacters);
        Assert.Equal([($"B{X}ckerei", "Bäckerei"), ($"M{X}ller", "Müller")],
            first.DamagedWords.Select(w => (w.Word, w.Suggestion)).OrderBy(x => x.Word));

        await new TextRepairService(db.Factory).RememberAsync(first.DamagedWords.Select(w => new Replacement(w.Word, w.Suggestion!)).ToList());
        var repaired = await service.PreviewAsync("a.csv", Damaged, profileId, giro);

        Assert.Empty(repaired.DamagedWords);
        Assert.Equal("Bäckerei Müller", repaired.Rows.Single().Counterparty);
        await service.ImportAsync(repaired, All(repaired), new ImportOptions(false, false));
        var stored = (await new TransactionService(db.Factory).QueryAsync(new TransactionFilter { AccountId = giro })).Items.Single();
        Assert.Equal("Bäckerei Müller", stored.Counterparty);
    }

    [Fact]
    public async Task DamagedHeader_IsOfferedForRepair_AndShownRepaired_WithoutLosingConfirmation()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, profileId) = await SetupAsync(db);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // Ganze Datei (inkl. Kopfzeile) als ANSI erzeugt und im Editor als UTF-8 gespeichert.
        var fullyDamaged = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Encoding.GetEncoding(1252).GetBytes(Csv("Müller"))));
        var service = Imports(db);

        var first = await service.PreviewAsync("a.csv", fullyDamaged, profileId, giro);
        Assert.Equal($"Auftraggeber/Empf{X}nger", first.Mapping.DisplayHeader[2]);
        Assert.Contains(first.DamagedWords, w => w.Word == $"Empf{X}nger" && w.Suggestion == "Empfänger");
        await service.ImportAsync(first, All(first), new ImportOptions(false, false)); // bestätigt die Zuordnung

        await new TextRepairService(db.Factory).RememberAsync(first.DamagedWords.Select(w => new Replacement(w.Word, w.Suggestion!)).ToList());
        var second = await service.PreviewAsync("a.csv", fullyDamaged, profileId, giro);

        Assert.Equal("Auftraggeber/Empfänger", second.Mapping.DisplayHeader[2]);
        Assert.Equal($"Auftraggeber/Empf{X}nger", second.Mapping.Header[2]);
        Assert.True(second.Mapping.IsConfirmed);
        Assert.Empty(second.DamagedWords);
    }

    [Fact]
    public async Task OriginalFileAfterDamagedImport_IsRecognizedAsDuplicate()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, profileId) = await SetupAsync(db);
        var service = Imports(db);
        var damaged = await service.PreviewAsync("a.csv", Damaged, profileId, giro);
        await service.ImportAsync(damaged, All(damaged), new ImportOptions(false, false));

        var original = await service.PreviewAsync("b.csv", Original, profileId, giro);

        Assert.Equal(ImportRowStatus.Duplicate, original.Rows.Single().Status);
    }

    [Fact]
    public async Task BookingImportedWithLegacyFingerprint_IsStillRecognized()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, profileId) = await SetupAsync(db);
        var id = await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, giro, new DateOnly(2025, 1, 16), null, -20m,
            "Bäckerei Müller", null, "Einkauf", null, null, [new SplitLine(-20m, null)], [], ApplyRules: false));
        await using (var uow = db.Factory.Create())
        {
            var t = (await uow.Transactions.FindAsync(id))!;
            t.ImportHash = ImportFingerprint.ComputeAllLegacy(giro, [new FingerprintSource(t.BookingDate, t.Amount, t.Counterparty, t.Purpose)])[0];
            await uow.SaveChangesAsync();
        }

        var preview = await Imports(db).PreviewAsync("a.csv", Original, profileId, giro);

        Assert.Equal(ImportRowStatus.Duplicate, preview.Rows.Single().Status);
    }

    [Fact]
    public async Task RepairTransactions_FixesExistingBookingsAndRemembers()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (giro, profileId) = await SetupAsync(db);
        var service = Imports(db);
        var damaged = await service.PreviewAsync("a.csv", Damaged, profileId, giro);
        await service.ImportAsync(damaged, All(damaged), new ImportOptions(false, false));
        var repair = new TextRepairService(db.Factory);

        var words = await repair.FindDamagedWordsAsync();
        Assert.Equal(2, words.Count);
        Assert.All(words, w => Assert.NotNull(w.Suggestion)); // aus der Liste typischer Begriffe

        Assert.Equal(1, await repair.RepairTransactionsAsync(words.Select(w => new Replacement(w.Word, w.Suggestion!)).ToList(), remember: true));
        Assert.Empty(await repair.FindDamagedWordsAsync());
        Assert.Empty((await service.PreviewAsync("c.csv", Damaged, profileId, giro)).DamagedWords);
    }

    [Fact]
    public async Task SearchAndReplace_RespectsFieldsCaseAndScope()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await db.CreateAccountAsync();
        var transactions = new TransactionService(db.Factory);
        async Task<int> Add(string counterparty, string purpose) => await transactions.SaveAsync(new TransactionDraft(null, giro,
            new DateOnly(2025, 1, 1), null, -1m, counterparty, null, purpose, null, null, [new SplitLine(-1m, null)], [], ApplyRules: false));
        var a = await Add("VISA LIDL SAGT DANKE", "lidl Filiale");
        var b = await Add("VISA LIDL SAGT DANKE", "Einkauf");
        var repair = new TextRepairService(db.Factory);

        var counterpartyOnly = new TextReplaceRequest("VISA LIDL SAGT DANKE", "Lidl", TextFields.Counterparty, MatchCase: true, [a]);
        Assert.Equal(1, await repair.CountMatchesAsync(counterpartyOnly));
        Assert.Equal(1, await repair.ReplaceAsync(counterpartyOnly));

        Assert.Equal(1, await repair.ReplaceAsync(new TextReplaceRequest("LIDL", "Lidl", TextFields.Purpose, MatchCase: false, null)));
        Assert.Equal(0, await repair.CountMatchesAsync(new TextReplaceRequest("lidl", "x", TextFields.Purpose, MatchCase: true, null)));

        var items = (await transactions.QueryAsync(new TransactionFilter())).Items.ToDictionary(i => i.Id);
        Assert.Equal(("Lidl", "Lidl Filiale"), (items[a].Counterparty, items[a].Purpose));
        Assert.Equal("VISA LIDL SAGT DANKE", items[b].Counterparty);
    }
}
