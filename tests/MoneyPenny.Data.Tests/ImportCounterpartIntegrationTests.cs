using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

/// <summary>
/// Umbuchung auf ein eigenes Konto ohne eigenen Kontoauszug (z. B. Sparbrief): Der Import erkennt das Zielkonto an der IBAN im
/// Verwendungszweck, legt dort die Gegenbuchung an und entfernt sie bei „Rückgängig“ wieder.
/// </summary>
public class ImportCounterpartIntegrationTests
{
    private const string ExtraIban = "DE89370400440532013000";
    private const string SavingsIban = "DE02120300000000202051";

    private static readonly byte[] IngExtra = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 30.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Extra-Konto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        30.11.2026;28.11.2026;Max Mustermann;Ueberweisung;DE89370400440532013000 an DE02120300000000202051;5.000,00;EUR;-10.000,00;EUR
        02.11.2026;02.11.2026;Musterfirma GmbH;Gutschrift;Bonus;15.000,00;EUR;15.000,00;EUR
        """);

    private static readonly byte[] IngRiesterContribution = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 30.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Extra-Konto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        30.11.2026;30.11.2026;Beispiel Lebensversicherung AG;Lastschrift;Riester-Beitrag Vertrag RV-2019-4471;900,00;EUR;-100,00;EUR
        """);

    private static ImportService Imports(TestDatabase db) => new(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());

    private static async Task<int> CreateAccountAsync(TestDatabase db, string name, AccountType type, string iban)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        return await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, name, bankId, type, iban, "EUR", 0m, new DateOnly(2026, 1, 1), null, null, null, null));
    }

    private static IReadOnlyList<ImportDecision> AcceptDefaults(ImportPreview preview, bool linkTransfers = true) =>
        preview.Rows.Where(r => r.SelectedByDefault)
            .Select(r => new ImportDecision(r.Index, r.SuggestedCategoryId,
                linkTransfers && (r.Transfer is not null || r.Counterpart is not null))).ToList();

    private static async Task<AccountSummary> SummaryAsync(TestDatabase db, int accountId) =>
        (await new AccountService(db.Factory).GetSummariesAsync(includeArchived: false)).Single(s => s.Account.Id == accountId);

    [Fact]
    public async Task OwnIbanInPurpose_CreatesCounterpartOnSavingsAndUndoRemovesIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var savings = await CreateAccountAsync(db, "Sparbrief", AccountType.FixedDeposit, SavingsIban);
        var service = Imports(db);
        var transactions = new TransactionService(db.Factory);

        var preview = await service.PreviewAsync("a.csv", IngExtra, (await service.DetectAsync(IngExtra)).Profile!.Id, extra);
        var row = preview.Rows.Single(r => r.Amount == -10_000m);
        Assert.Equal(new CounterpartSuggestion(savings, "Sparbrief"), row.Counterpart);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));

        Assert.Equal((2, 1, 1), (result.Imported, result.TransfersLinked, result.CounterpartsCreated));
        Assert.Equal(["Sparbrief"], result.CounterpartAccounts);
        Assert.True(result.Reconciliation!.Value.IsBalanced);
        Assert.Equal(3, result.TransactionIds.Count);

        var savingsSummary = await SummaryAsync(db, savings);
        Assert.Equal((10_000m, (DateOnly?)null), (savingsSummary.Balance, savingsSummary.ImportedUntil));
        Assert.Equal(5_000m, (await SummaryAsync(db, extra)).Balance);

        var all = await transactions.QueryAsync(new TransactionFilter());
        var counterpart = all.Items.Single(i => i.AccountId == savings);
        Assert.Equal((10_000m, TransactionKind.Transfer, new DateOnly(2026, 11, 30), "Extra-Konto"),
            (counterpart.Amount, counterpart.Kind, counterpart.BookingDate, counterpart.Counterparty));
        Assert.Equal((15_000m, 0m), (all.Summary.Income, all.Summary.Expenses));

        Assert.Equal(new ImportUndoResult(3, 0), await service.UndoAsync(result.BatchId));
        Assert.Empty((await transactions.QueryAsync(new TransactionFilter())).Items);
        Assert.Equal(0m, (await SummaryAsync(db, savings)).Balance);
    }

    /// <summary>
    /// Der Beitrag verkleinert die Wertentwicklung zur Standmitteilung; macht man den Import rückgängig, wächst sie wieder,
    /// und der Vertrag steht weiter auf dem mitgeteilten Wert.
    /// </summary>
    [Fact]
    public async Task UndoingImportedPensionContribution_RecalculatesTheValuation()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var riester = await new AccountService(db.Factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null,
            "EUR", 8000m, new DateOnly(2026, 1, 1), null, null, null, null, "RV-2019-4471"));
        var pension = new PensionService(db.Factory);
        await pension.RecordStatementAsync(riester, new DateOnly(2026, 12, 31), 8450m);
        var service = Imports(db);

        var preview = await service.PreviewAsync("r.csv", IngRiesterContribution,
            (await service.DetectAsync(IngRiesterContribution)).Profile!.Id, extra);
        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, true));

        Assert.Equal(1, result.CounterpartsCreated);
        Assert.Equal(350m, Assert.Single(await pension.GetStatementsAsync(riester)).Valuation);
        Assert.Equal(8450m, (await SummaryAsync(db, riester)).Balance);

        await service.UndoAsync(result.BatchId);

        Assert.Equal(450m, Assert.Single(await pension.GetStatementsAsync(riester)).Valuation);
        Assert.Equal(8450m, (await SummaryAsync(db, riester)).Balance);
    }

    /// <summary>
    /// Eine vorgemerkte Zusatzzahlung, die die Bank erst Wochen später abbucht: Die Vorschau bietet die Vormerkung ohne Haken an
    /// und erkennt das Vorsorgekonto. Mit Haken wird die Vormerkung gebucht und zur Umbuchung; „Rückgängig“ stellt sie wieder her.
    /// </summary>
    [Fact]
    public async Task LatePendingToOwnAccount_IsBookedAsTransfer_AndUndoRestoresThePending()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var riester = await new AccountService(db.Factory).SaveAsync(new AccountDraft(null, "Riester", null, AccountType.Riester, null,
            "EUR", 8000m, new DateOnly(2026, 1, 1), null, null, null, null, "RV-2019-4471"));
        int pendingId, categoryId;
        await using (var uow = db.Factory.Create())
        {
            categoryId = (await uow.Categories.GetAllAsync()).First().Id;
            var pending = Transaction.Create(extra, new DateOnly(2026, 11, 10), -100m, "Beispiel Lebensversicherung", "Zusatzzahlung", categoryId);
            pending.Notes = "Sonderzahlung";
            pending.MarkPending();
            uow.Transactions.Add(pending);
            await uow.SaveChangesAsync();
            pendingId = pending.Id;
        }
        var service = Imports(db);

        var preview = await service.PreviewAsync("r.csv", IngRiesterContribution,
            (await service.DetectAsync(IngRiesterContribution)).Profile!.Id, extra);
        var row = Assert.Single(preview.Rows);
        Assert.Equal((pendingId, true), (row.Pending!.TransactionId, row.Pending.IsLate));
        Assert.Equal(riester, row.Counterpart!.AccountId);

        var result = await service.ImportAsync(preview, [new ImportDecision(row.Index, null, true, true)], new ImportOptions(false, true));

        Assert.Equal((1, 1, 1, 1), (result.Imported, result.PendingBooked, result.TransfersLinked, result.CounterpartsCreated));
        var transactions = new TransactionService(db.Factory);
        var booked = (await transactions.GetAsync(pendingId))!;
        Assert.False(booked.Transaction.IsPending);
        Assert.Equal((TransactionKind.Transfer, (int?)null, "Sonderzahlung"),
            (booked.Transaction.Kind, booked.Transaction.SingleCategoryId, booked.Transaction.Notes));
        Assert.NotNull(booked.Transfer);
        Assert.Equal(0m, (await transactions.QueryAsync(new TransactionFilter())).Summary.Expenses);

        Assert.Equal(new ImportUndoResult(1, 1), await service.UndoAsync(result.BatchId));

        var restored = (await transactions.GetAsync(pendingId))!;
        Assert.True(restored.Transaction.IsPending);
        Assert.Equal((TransactionKind.Regular, (int?)categoryId), (restored.Transaction.Kind, restored.Transaction.SingleCategoryId));
        Assert.Null(restored.Transfer);
        Assert.Equal([pendingId], (await transactions.QueryAsync(new TransactionFilter())).Items.Select(i => i.Id));
    }

    [Fact]
    public async Task WithoutLinkTransfer_RowIsImportedAsRegularBookingWithoutCounterpart()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var savings = await CreateAccountAsync(db, "Sparbrief", AccountType.FixedDeposit, SavingsIban);
        var service = Imports(db);

        var preview = await service.PreviewAsync("a.csv", IngExtra, (await service.DetectAsync(IngExtra)).Profile!.Id, extra);
        var result = await service.ImportAsync(preview, AcceptDefaults(preview, linkTransfers: false), new ImportOptions(false, true));

        Assert.Equal((2, 0, 0), (result.Imported, result.TransfersLinked, result.CounterpartsCreated));
        Assert.Equal(0m, (await SummaryAsync(db, savings)).Balance);
        Assert.DoesNotContain((await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items,
            i => i.Kind == TransactionKind.Transfer);
    }

    private static readonly byte[] IngSavings = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 01.12.2026 18:00

        IBAN;DE02 1203 0000 0000 2020 51
        Kontoname;Sparbrief

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        30.11.2026;28.11.2026;Max Mustermann;Gutschrift;DE89370400440532013000 an DE02120300000000202051;10.000,00;EUR;10.000,00;EUR
        """);

    [Fact]
    public async Task ManualTransfer_IsCompletedByTheLaterBankRowInsteadOfDuplicated()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var savings = await CreateAccountAsync(db, "Sparbrief", AccountType.FixedDeposit, SavingsIban);
        var transactions = new TransactionService(db.Factory);
        var ids = await transactions.SaveTransferAsync(new TransferDraft(null, extra, savings, new DateOnly(2026, 11, 28), 10_000m, "Sparbrief"));
        var service = Imports(db);
        var profileId = (await service.DetectAsync(IngExtra)).Profile!.Id;

        var preview = await service.PreviewAsync("a.csv", IngExtra, profileId, extra);
        var row = preview.Rows.Single(r => r.Amount == -10_000m);
        Assert.Equal((ImportRowStatus.TransferSide, ids[0]), (row.Status, row.TransferSideId));
        Assert.Null(row.Counterpart);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));

        Assert.Equal((2, 1, 0), (result.Imported, result.TransferSidesCompleted, result.CounterpartsCreated));
        Assert.True(result.Reconciliation!.Value.IsBalanced);
        Assert.Equal((5_000m, 10_000m), ((await SummaryAsync(db, extra)).Balance, (await SummaryAsync(db, savings)).Balance));
        var outgoing = (await transactions.GetAsync(ids[0]))!;
        Assert.Equal((new DateOnly(2026, 11, 30), TransactionKind.Transfer), (outgoing.Transaction.BookingDate, outgoing.Transaction.Kind));
        Assert.NotNull(outgoing.Transfer);

        var again = await service.PreviewAsync("a.csv", IngExtra, profileId, extra);
        Assert.Equal(ImportRowStatus.Duplicate, again.Rows.Single(r => r.Amount == -10_000m).Status);

        Assert.Equal(new ImportUndoResult(1, 0), await service.UndoAsync(result.BatchId));
        var kept = (await transactions.GetAsync(ids[0]))!;
        Assert.Equal((TransactionKind.Transfer, (string?)null), (kept.Transaction.Kind, kept.Transaction.ImportHash));
        Assert.NotNull(kept.Transfer);
        Assert.Equal(10_000m, (await SummaryAsync(db, savings)).Balance);
    }

    [Fact]
    public async Task CreatedCounterpart_IsCompletedByALaterStatementOfTheTargetAccount()
    {
        await using var db = await TestDatabase.CreateAsync();
        var extra = await CreateAccountAsync(db, "Extra-Konto", AccountType.Savings, ExtraIban);
        var savings = await CreateAccountAsync(db, "Sparbrief", AccountType.FixedDeposit, SavingsIban);
        var service = Imports(db);
        var profileId = (await service.DetectAsync(IngExtra)).Profile!.Id;
        var first = await service.PreviewAsync("a.csv", IngExtra, profileId, extra);
        await service.ImportAsync(first, AcceptDefaults(first), new ImportOptions(true, true));

        var preview = await service.PreviewAsync("b.csv", IngSavings, profileId, savings);
        var row = Assert.Single(preview.Rows);
        Assert.Equal(ImportRowStatus.TransferSide, row.Status);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));

        Assert.Equal(1, result.TransferSidesCompleted);
        Assert.True(result.Reconciliation!.Value.IsBalanced);
        Assert.Equal(10_000m, (await SummaryAsync(db, savings)).Balance);
        Assert.Equal(new DateOnly(2026, 11, 30), (await SummaryAsync(db, savings)).ImportedUntil);
        Assert.Equal(3, (await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items.Count);
    }
}
