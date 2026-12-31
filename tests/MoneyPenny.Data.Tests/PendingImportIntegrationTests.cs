using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

/// <summary>Beim Import bucht die Bankzeile die passende Vormerkung; „Rückgängig“ macht sie wieder zur Vormerkung.</summary>
public class PendingImportIntegrationTests
{
    private const string GiroIban = "DE89370400440532013000";
    private static readonly DateOnly PendingDay = new(2026, 11, 2);

    private static readonly byte[] IngGiro = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        03.11.2026;03.11.2026;Bäckerei Müller;Lastschrift;Kartenzahlung;1.480,00;EUR;-20,00;EUR
        01.11.2026;01.11.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt 11/2026;1.500,00;EUR;1.500,00;EUR
        """);

    private static ImportService Imports(TestDatabase db) => new(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());

    private static async Task<int> CreateGiroAsync(TestDatabase db)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        return await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, GiroIban, "EUR", 0m, new DateOnly(2026, 1, 1), null, null, null, null));
    }

    private static async Task<(int Id, int CategoryId)> CreatePendingAsync(TestDatabase db, int account, decimal amount, bool split = false)
    {
        await using var uow = db.Factory.Create();
        var categories = await uow.Categories.GetAllAsync();
        var categoryId = categories.First(c => c.Name == "Gehalt").Id;
        var pending = Transaction.Create(account, PendingDay, amount, "Bäckerei Müller", "Brötchen", categoryId);
        if (split)
        {
            pending.SetAmountAndSplits(amount, [new SplitLine(amount + 5m, categoryId), new SplitLine(-5m, null, "Kaffee")]);
        }
        pending.Notes = "Sonntag";
        pending.MarkPending();
        uow.Transactions.Add(pending);
        await uow.SaveChangesAsync();
        return (pending.Id, categoryId);
    }

    private static async Task<ImportPreview> PreviewAsync(TestDatabase db, int account)
    {
        var service = Imports(db);
        return await service.PreviewAsync("Umsatzanzeige.csv", IngGiro, (await service.DetectAsync(IngGiro)).Profile!.Id, account);
    }

    private static IReadOnlyList<ImportDecision> AcceptDefaults(ImportPreview preview, bool bookPending = true) =>
        preview.Rows.Where(r => r.SelectedByDefault)
            .Select(r => new ImportDecision(r.Index, r.SuggestedCategoryId, false, bookPending)).ToList();

    private static async Task<Transaction> FindAsync(TestDatabase db, int id)
    {
        await using var uow = db.Factory.Create();
        return (await uow.Transactions.FindAsync(id))!;
    }

    private static async Task<int> CountAsync(TestDatabase db, int account)
    {
        await using var uow = db.Factory.Create();
        return (await uow.Accounts.GetBalanceEntriesAsync(account)).Count;
    }

    [Fact]
    public async Task Preview_SuggestsPendingForMatchingRowOnly()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var (pendingId, _) = await CreatePendingAsync(db, giro, -20m);

        var preview = await PreviewAsync(db, giro);

        var bakery = preview.Rows.Single(r => r.Amount == -20m);
        Assert.Equal(ImportRowStatus.New, bakery.Status);
        Assert.Equal((pendingId, 0m), (bakery.Pending!.TransactionId, bakery.Pending.Deviation));
        Assert.Null(preview.Rows.Single(r => r.Amount == 1500m).Pending);
    }

    [Fact]
    public async Task Import_BooksPendingWithBankData_AndUndoRestoresIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var (pendingId, categoryId) = await CreatePendingAsync(db, giro, -20m);
        var service = Imports(db);
        var preview = await PreviewAsync(db, giro);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));

        Assert.Equal((2, 1), (result.Imported, result.PendingBooked));
        Assert.Contains(pendingId, result.TransactionIds);
        Assert.True(result.Reconciliation!.Value.IsBalanced);
        Assert.Equal(2, await CountAsync(db, giro));
        var booked = await FindAsync(db, pendingId);
        Assert.False(booked.IsPending);
        Assert.Equal((new DateOnly(2026, 11, 3), "Kartenzahlung", "Lastschrift"), (booked.BookingDate, booked.Purpose, booked.BookingText));
        Assert.NotNull(booked.ImportHash);
        Assert.Equal((categoryId, "Sonntag"), (booked.SingleCategoryId, booked.Notes));
        var history = Assert.Single(await service.GetHistoryAsync());
        Assert.Equal((2, 1), (history.RemainingTransactions, history.PendingBooked));

        Assert.Equal(new ImportUndoResult(1, 1), await service.UndoAsync(result.BatchId));

        var restored = await FindAsync(db, pendingId);
        Assert.True(restored.IsPending);
        Assert.Equal((PendingDay, "Brötchen", (string?)null, (string?)null), (restored.BookingDate, restored.Purpose, restored.BookingText, restored.ImportHash));
        Assert.Equal((categoryId, "Sonntag"), (restored.SingleCategoryId, restored.Notes));
        Assert.Equal(1, await CountAsync(db, giro));
        Assert.NotNull((await PreviewAsync(db, giro)).Rows.Single(r => r.Amount == -20m).Pending);
    }

    [Fact]
    public async Task Import_WithDeviation_AddsDifferenceLine_AndUndoRestoresSplits()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var (pendingId, categoryId) = await CreatePendingAsync(db, giro, -19m, split: true);
        var service = Imports(db);
        var preview = await PreviewAsync(db, giro);
        Assert.Equal(-1m, preview.Rows.Single(r => r.Amount == -20m).Pending!.Deviation);

        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, true));

        var booked = await FindAsync(db, pendingId);
        Assert.Equal(-20m, booked.Amount);
        Assert.Equal([-14m, -5m, -1m], booked.Splits.OrderBy(s => s.Id).Select(s => s.Amount));

        await service.UndoAsync(result.BatchId);

        var restored = await FindAsync(db, pendingId);
        Assert.Equal(-19m, restored.Amount);
        Assert.Equal([(-14m, (int?)categoryId), (-5m, null)], restored.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId)));
    }

    [Fact]
    public async Task Undo_KeepsABookingWithReceiptAsPending_AndTheNextImportBooksItAgain()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var service = Imports(db);
        var preview = await PreviewAsync(db, giro);
        var result = await service.ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(true, true));
        int bakery;
        await using (var uow = db.Factory.Create())
        {
            bakery = (await Task.WhenAll(result.TransactionIds.Select(id => uow.Transactions.FindAsync(id))))
                .Single(t => t!.Amount == -20m)!.Id;
            var receipt = Domain.Receipts.Receipt.Create("Bäckerei Müller", new DateOnly(2026, 11, 3), 20m);
            receipt.TransactionId = bakery;
            uow.Receipts.Add(receipt);
            await uow.SaveChangesAsync();
        }

        Assert.Equal(new ImportUndoResult(1, 0, 1), await service.UndoAsync(result.BatchId));

        var kept = await FindAsync(db, bakery);
        Assert.True(kept.IsPending);
        Assert.Null(kept.ImportHash);
        await using (var uow = db.Factory.Create())
        {
            Assert.True(await uow.Receipts.IsTransactionLinkedAsync(bakery));
        }
        Assert.Equal(bakery, (await PreviewAsync(db, giro)).Rows.Single(r => r.Amount == -20m).Pending!.TransactionId);
    }

    [Fact]
    public async Task Import_WithoutBookingPending_CreatesNewTransactionAndKeepsPending()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var (pendingId, _) = await CreatePendingAsync(db, giro, -20m);
        var preview = await PreviewAsync(db, giro);

        var result = await Imports(db).ImportAsync(preview, AcceptDefaults(preview, bookPending: false), new ImportOptions(false, true));

        Assert.Equal((2, 0), (result.Imported, result.PendingBooked));
        Assert.Equal(3, await CountAsync(db, giro));
        Assert.True((await FindAsync(db, pendingId)).IsPending);
    }

    [Fact]
    public async Task Import_FailsWhenPendingWasBookedMeanwhile()
    {
        await using var db = await TestDatabase.CreateAsync();
        var giro = await CreateGiroAsync(db);
        var (pendingId, _) = await CreatePendingAsync(db, giro, -20m);
        var preview = await PreviewAsync(db, giro);
        await using (var uow = db.Factory.Create())
        {
            (await uow.Transactions.FindAsync(pendingId))!.ConfirmBooked();
            await uow.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<DomainException>(() => Imports(db).ImportAsync(preview, AcceptDefaults(preview), new ImportOptions(false, true)));
        Assert.Equal(1, await CountAsync(db, giro));
    }
}
