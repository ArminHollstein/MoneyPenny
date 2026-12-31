using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

public sealed record TransactionDraft(
    int? Id,
    int AccountId,
    DateOnly BookingDate,
    DateOnly? ValueDate,
    decimal Amount,
    string Counterparty,
    string? CounterpartyIban,
    string Purpose,
    string? BookingText,
    string? Notes,
    IReadOnlyList<SplitLine> Splits,
    IReadOnlyList<string> Tags,
    bool ApplyRules = true,
    bool IsPending = false);

public sealed record TransferDraft(int? TransactionId, int FromAccountId, int ToAccountId, DateOnly Date, decimal Amount, string Purpose);

public sealed record TransactionQueryResult(IReadOnlyList<TransactionListItem> Items, CashflowSummary Summary);

/// <summary>Bearbeitbare Sicht auf eine bestehende Buchung bzw. Umbuchung.</summary>
/// <param name="SecurityTransactionId">Gesetzt, wenn die Buchung zu einer Depot-Transaktion gehört und nur dort bearbeitet wird.</param>
public sealed record TransactionDetails(Transaction Transaction, TransferDraft? Transfer, int? SecurityTransactionId = null);

/// <summary>Ergebnis einer Mehrfach-Zuordnung: geänderte und übersprungene Buchungen.</summary>
public sealed record CategoryAssignmentResult(IReadOnlyList<int> AssignedIds, IReadOnlyList<int> SkippedIds);

/// <summary>Neuer Wert eines Feldes bei der Mehrfachbearbeitung; ohne <see cref="FieldChange{T}"/> (<c>null</c>) bleibt das Feld unverändert.</summary>
public sealed record FieldChange<T>(T Value);

/// <summary>Änderung für mehrere Buchungen: Kategorie und Notiz werden ersetzt, Tags nur hinzugefügt bzw. entfernt.</summary>
public sealed record TransactionBulkChange(
    FieldChange<int?>? Category = null,
    FieldChange<string?>? Notes = null,
    IReadOnlyList<string>? AddTags = null,
    IReadOnlyList<string>? RemoveTags = null);

/// <summary>Ergebnis der Mehrfachbearbeitung: Buchungen mit tatsächlicher Änderung und solche, die die Kategorie nicht erhalten konnten.</summary>
public sealed record TransactionBulkResult(IReadOnlyList<int> ChangedIds, IReadOnlyList<int> CategorySkippedIds);

public sealed class TransactionService(IUnitOfWorkFactory uowFactory)
{
    public async Task<TransactionQueryResult> QueryAsync(TransactionFilter filter, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var categories = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));

        // Für den laufenden Saldo werden alle Buchungen des Kontos gebraucht, nicht nur der gefilterte Ausschnitt.
        var dbRange = filter.AccountId is null ? filter.Range : DateRange.All;
        var transactions = await uow.Transactions.QueryAsync(filter.AccountId, dbRange, ct);
        var runningBalances = filter.AccountId is { } accountId
            ? await GetRunningBalancesAsync(uow, accountId, transactions, ct)
            : new Dictionary<int, decimal>();

        var receiptArticles = TransactionFilterEvaluator.NeedsReceipts(filter) ? await uow.Receipts.GetArticlesByTransactionAsync(ct) : null;
        var evaluator = new TransactionFilterEvaluator(filter, categories, receiptArticles);
        var mapper = new TransactionListItemMapper(categories);
        var matching = (filter.ChangedSince is null
                ? transactions.Where(evaluator.Matches).OrderByDescending(t => t.BookingDate)
                : transactions.Where(evaluator.Matches).OrderByDescending(t => t.LastChangedAt))
            .ThenByDescending(t => t.Id)
            .ToList();

        var items = matching
            .Select(t => mapper.Map(t, runningBalances.TryGetValue(t.Id, out var b) ? b : null))
            .ToList();
        return new TransactionQueryResult(items, Summarize(matching, categories));
    }

    public async Task<IReadOnlyList<TransactionListItem>> GetRecentAsync(int count, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var mapper = new TransactionListItemMapper(new CategoryHierarchy(await uow.Categories.GetAllAsync(ct)));
        return (await uow.Transactions.GetRecentAsync(count, ct)).Select(t => mapper.Map(t)).ToList();
    }

    public async Task<TransactionDetails?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var transaction = await uow.Transactions.FindAsync(id, ct);
        if (transaction is null)
        {
            return null;
        }

        TransferDraft? transfer = null;
        if (transaction.Kind == TransactionKind.Transfer
            && await uow.Transactions.FindTransferByTransactionAsync(id, ct) is { } t)
        {
            transfer = new TransferDraft(id, t.OutgoingTransaction!.AccountId, t.IncomingTransaction!.AccountId,
                t.IncomingTransaction.BookingDate, t.IncomingTransaction.Amount, t.IncomingTransaction.Purpose);
        }
        var securityTransaction = await uow.Investments.FindByCashTransactionAsync(id, ct);
        return new TransactionDetails(transaction, transfer, securityTransaction?.Id);
    }

    public async Task<IReadOnlyList<string>> GetTagNamesAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Tags.GetAllAsync(ct)).Select(t => t.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<int> SaveAsync(TransactionDraft draft, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        _ = await uow.Accounts.FindAsync(draft.AccountId, ct) ?? throw new DomainException("Bitte ein Konto auswählen.");

        Transaction transaction;
        if (draft.Id is { } id)
        {
            transaction = await uow.Transactions.FindAsync(id, ct) ?? throw new DomainException("Die Buchung existiert nicht mehr.");
            if (transaction.Kind != TransactionKind.Regular || await uow.Investments.FindByCashTransactionAsync(id, ct) is not null)
            {
                throw new DomainException("Umbuchungen und Wertpapierbuchungen werden über ihren eigenen Dialog bearbeitet.");
            }
        }
        else
        {
            transaction = Transaction.Create(draft.AccountId, draft.BookingDate, draft.Amount, "", "");
            uow.Transactions.Add(transaction);
        }

        transaction.AccountId = draft.AccountId;
        transaction.BookingDate = draft.BookingDate;
        transaction.ValueDate = draft.ValueDate;
        transaction.Counterparty = draft.Counterparty.Trim();
        transaction.CounterpartyIban = NormalizeOptionalIban(draft.CounterpartyIban);
        transaction.Purpose = draft.Purpose.Trim();
        transaction.BookingText = NullIfEmpty(draft.BookingText);
        transaction.Notes = NullIfEmpty(draft.Notes);
        if (draft.Id is not null && await uow.Receipts.FindByTransactionAsync(transaction.Id, ct) is { } receipt)
        {
            // Betrag und Aufteilung kommen aus dem Bon – der Dialog sperrt sie, eine Zeile je Bon-Position bleibt so erhalten.
            transaction.SetAmountAndSplits(transaction.Amount, ReceiptSplitting.Splits(receipt, transaction.Amount));
        }
        else
        {
            transaction.SetAmountAndSplits(draft.Amount, draft.Splits);
        }
        transaction.Tags = await uow.Tags.GetOrCreateAsync(draft.Tags, ct);
        SetPending(transaction, draft.IsPending);

        if (draft.ApplyRules)
        {
            new CategoryRuleEngine(await uow.Rules.GetAllAsync(ct)).TryCategorize(transaction);
        }

        await uow.SaveChangesAsync(ct);
        return transaction.Id;
    }

    private static void SetPending(Transaction transaction, bool pending)
    {
        if (pending)
        {
            transaction.MarkPending();
        }
        else
        {
            transaction.ConfirmBooked();
        }
    }

    /// <summary>
    /// Vormerkungen, die ein späterer Import längst hätte buchen müssen (<see cref="PendingMatcher.IsOverdue"/>) –
    /// für den Hinweis „nicht gebucht“. Konten ohne Import zählen nicht: Dort bucht niemand automatisch.
    /// </summary>
    public async Task<IReadOnlyList<int>> GetOverduePendingIdsAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var matcher = new PendingMatcher();
        var result = new List<int>();
        foreach (var (accountId, importedUntil) in await uow.Accounts.GetLastImportedBookingDatesAsync(ct))
        {
            result.AddRange((await uow.Transactions.GetPendingCandidatesAsync(accountId, ct))
                .Where(p => matcher.IsOverdue(p.BookingDate, importedUntil))
                .Select(p => p.TransactionId));
        }
        return result;
    }

    /// <summary>Speichert die Umbuchung; liefert die Ids von Ab- und Zugangsbuchung.</summary>
    public async Task<IReadOnlyList<int>> SaveTransferAsync(TransferDraft draft, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var from = await uow.Accounts.FindAsync(draft.FromAccountId, ct) ?? throw new DomainException("Bitte ein Quellkonto auswählen.");
        var to = await uow.Accounts.FindAsync(draft.ToAccountId, ct) ?? throw new DomainException("Bitte ein Zielkonto auswählen.");
        var purpose = draft.Purpose.Trim();

        Transfer transfer;
        var touched = new List<int> { from.Id, to.Id };
        if (draft.TransactionId is { } id)
        {
            transfer = await uow.Transactions.FindTransferByTransactionAsync(id, ct)
                       ?? throw new DomainException("Die Umbuchung existiert nicht mehr.");
            touched.AddRange([transfer.OutgoingTransaction!.AccountId, transfer.IncomingTransaction!.AccountId]);
            transfer.Update(from, to, draft.Date, draft.Amount, purpose);
        }
        else
        {
            transfer = Transfer.Create(from, to, draft.Date, draft.Amount, purpose);
            uow.Transactions.AddTransfer(transfer);
        }
        await SaveAndRefreshPensionsAsync(uow, touched, ct);
        return [transfer.OutgoingTransaction!.Id, transfer.IncomingTransaction!.Id];
    }

    /// <summary>Speichert und rechnet die Wertentwicklung berührter Vorsorgeverträge neu – ein Beitrag hat sich geändert.</summary>
    private static async Task SaveAndRefreshPensionsAsync(IUnitOfWork uow, IEnumerable<int> accountIds, CancellationToken ct)
    {
        await uow.SaveChangesAsync(ct);
        if (await PensionService.RefreshValuationsAsync(uow, accountIds, ct))
        {
            await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// Löscht eine Buchung; bei Umbuchungen auch die Gegenbuchung. Ein verknüpfter Kassenbon wird mit gelöscht – einen Bon ohne
    /// Buchung gibt es nicht –, Artikel, die danach auf keinem Bon mehr stehen, ebenso.
    /// </summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindByCashTransactionAsync(id, ct) is not null)
        {
            throw new DomainException("Diese Buchung gehört zu einer Depot-Transaktion und wird mit ihr im Depot gelöscht.");
        }
        if (await uow.Transactions.FindAsync(id, ct) is { Kind: TransactionKind.Valuation })
        {
            throw new DomainException("Eine Wertentwicklung ergibt sich aus der Standmitteilung – dort ändern oder löschen.");
        }
        var touched = new List<int>();
        if (await uow.Transactions.FindTransferByTransactionAsync(id, ct) is { } transfer)
        {
            touched.AddRange([transfer.OutgoingTransaction!.AccountId, transfer.IncomingTransaction!.AccountId]);
            uow.Transactions.RemoveTransfer(transfer);
            uow.Transactions.Remove(transfer.OutgoingTransaction!);
            uow.Transactions.Remove(transfer.IncomingTransaction!);
        }
        else if (await uow.Transactions.FindAsync(id, ct) is { } transaction)
        {
            touched.Add(transaction.AccountId);
            uow.Transactions.Remove(transaction);
        }
        var receipt = await uow.Receipts.FindByTransactionAsync(id, ct);
        if (receipt is not null)
        {
            uow.Receipts.Remove(receipt);
        }
        await SaveAndRefreshPensionsAsync(uow, touched, ct);
        if (receipt is not null)
        {
            await UnusedArticles.RemoveAsync(uow, ReceiptService.ArticleIdsOf(receipt), ct);
        }
    }

    /// <summary>Wendet die Regeln auf alle unkategorisierten Buchungen an und liefert die kategorisierten Buchungen.</summary>
    public async Task<IReadOnlyList<int>> ApplyRulesToUncategorizedAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var engine = new CategoryRuleEngine(await uow.Rules.GetAllAsync(ct));
        var categorized = (await uow.Transactions.GetUncategorizedRegularAsync(ct)).Where(engine.TryCategorize).ToList();
        await uow.SaveChangesAsync(ct);
        return categorized.Select(t => t.Id).ToList();
    }

    /// <summary>Ordnet allen übergebenen Buchungen dieselbe Kategorie zu (<c>null</c> entfernt sie); aufgeteilte, Umbuchungen und Depot-Buchungen bleiben unberührt.</summary>
    public async Task<CategoryAssignmentResult> AssignCategoryAsync(IReadOnlyCollection<int> ids, int? categoryId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (categoryId is { } id && await uow.Categories.FindAsync(id, ct) is null)
        {
            throw new DomainException("Die Kategorie existiert nicht mehr.");
        }

        var assigned = new List<int>();
        var skipped = new List<int>();
        foreach (var transaction in await uow.Transactions.GetManyAsync(ids, ct))
        {
            if (await CanAssignCategoryAsync(uow, transaction, ct))
            {
                transaction.AssignCategory(categoryId);
                assigned.Add(transaction.Id);
            }
            else
            {
                skipped.Add(transaction.Id);
            }
        }

        await uow.SaveChangesAsync(ct);
        return new CategoryAssignmentResult(assigned, skipped);
    }

    /// <summary>Gemeinsame Werte der Buchungen als Ausgangslage für den Mehrfach-Dialog.</summary>
    public async Task<TransactionBulkSummary> GetBulkSummaryAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var transactions = await uow.Transactions.GetManyAsync(ids, ct);
        var categorizable = new HashSet<int>();
        foreach (var transaction in transactions)
        {
            if (await CanAssignCategoryAsync(uow, transaction, ct))
            {
                categorizable.Add(transaction.Id);
            }
        }
        return TransactionBulkSummary.Of(transactions, categorizable);
    }

    /// <summary>
    /// Wendet nur die gesetzten Felder auf alle Buchungen an. Die Kategorie erhalten nur einfache Buchungen (Rest in
    /// <see cref="TransactionBulkResult.CategorySkippedIds"/>); Tags und Notiz gelten für alle.
    /// </summary>
    public async Task<TransactionBulkResult> BulkUpdateAsync(IReadOnlyCollection<int> ids, TransactionBulkChange change, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (change.Category?.Value is { } categoryId && await uow.Categories.FindAsync(categoryId, ct) is null)
        {
            throw new DomainException("Die Kategorie existiert nicht mehr.");
        }

        var tagsToAdd = await uow.Tags.GetOrCreateAsync(change.AddTags ?? [], ct);
        var changed = new List<int>();
        var categorySkipped = new List<int>();
        foreach (var transaction in await uow.Transactions.GetManyAsync(ids, ct))
        {
            var modified = false;
            if (change.Category is { } category)
            {
                if (await CanAssignCategoryAsync(uow, transaction, ct))
                {
                    modified |= ApplyCategory(transaction, category.Value);
                }
                else
                {
                    categorySkipped.Add(transaction.Id);
                }
            }
            if (change.Notes is { } notes)
            {
                modified |= ApplyNotes(transaction, notes.Value);
            }
            modified |= ApplyTags(transaction, tagsToAdd, change.RemoveTags ?? []);

            if (modified)
            {
                // Änderungen nur an den Tags (Verknüpfungstabelle) markiert EF an der Buchung selbst nicht als geändert.
                transaction.ModifiedAt = DateTime.Now;
                changed.Add(transaction.Id);
            }
        }

        await uow.SaveChangesAsync(ct);
        return new TransactionBulkResult(changed, categorySkipped);
    }

    private static bool ApplyCategory(Transaction transaction, int? categoryId)
    {
        if (transaction.SingleCategoryId == categoryId)
        {
            return false;
        }
        transaction.AssignCategory(categoryId);
        return true;
    }

    private static bool ApplyNotes(Transaction transaction, string? notes)
    {
        var normalized = NullIfEmpty(notes);
        if (transaction.Notes == normalized)
        {
            return false;
        }
        transaction.Notes = normalized;
        return true;
    }

    private static bool ApplyTags(Transaction transaction, IReadOnlyList<Tag> toAdd, IReadOnlyList<string> toRemove)
    {
        var removed = transaction.Tags.RemoveAll(tag => toRemove.Contains(tag.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)) > 0;
        var missing = toAdd.Where(tag => !transaction.Tags.Any(t => t.Name.Equals(tag.Name, StringComparison.CurrentCultureIgnoreCase))).ToList();
        transaction.Tags.AddRange(missing);
        return removed || missing.Count > 0;
    }

    private static async Task<bool> CanAssignCategoryAsync(IUnitOfWork uow, Transaction transaction, CancellationToken ct) =>
        transaction is { Kind: TransactionKind.Regular, IsSplit: false }
        && await uow.Investments.FindByCashTransactionAsync(transaction.Id, ct) is null;

    private static async Task<Dictionary<int, decimal>> GetRunningBalancesAsync(IUnitOfWork uow, int accountId,
        IEnumerable<Transaction> transactions, CancellationToken ct)
    {
        var account = await uow.Accounts.FindAsync(accountId, ct);
        if (account is null)
        {
            return [];
        }
        var entries = transactions.Select(t => new BalanceEntry(t.Id, t.BookingDate, t.Amount));
        return BalanceCalculator.RunningBalances(account, entries).ToDictionary(r => r.TransactionId, r => r.Balance);
    }

    private static CashflowSummary Summarize(IEnumerable<Transaction> transactions, CategoryHierarchy categories) =>
        CashflowCalculator.Summarize(transactions
            .Where(t => t.CountsAsIncomeOrExpense)
            .SelectMany(t => t.Splits)
            .Select(s => new CashflowItem(s.Amount, s.CategoryId is { } id ? categories.Find(id)?.Direction : null)));

    private static string? NormalizeOptionalIban(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            return null;
        }
        // Fremde IBANs werden nicht abgelehnt – Kontoauszüge enthalten auch Kontonummern o. Ä.
        return Iban.TryNormalize(iban, out var normalized) ? normalized : iban.Trim();
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
