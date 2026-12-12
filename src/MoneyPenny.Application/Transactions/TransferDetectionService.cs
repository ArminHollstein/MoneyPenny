using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

/// <summary>Vorschlag: zwei unverknüpfte Buchungen, die wie eine Umbuchung zwischen eigenen Konten aussehen.</summary>
public sealed record TransferPairSuggestion(
    int OutgoingId,
    int IncomingId,
    DateOnly OutgoingDate,
    DateOnly IncomingDate,
    decimal Amount,
    string FromAccount,
    string ToAccount,
    string OutgoingText,
    string IncomingText);

/// <summary>
/// Vorschlag: Eine Buchung nennt per IBAN ein anderes eigenes Konto, dort fehlt aber die Gegenbuchung (z. B. Umbuchung auf einen
/// Sparbrief ohne eigenen Kontoauszug, importiert bevor es die IBAN-Erkennung gab). Beim Bestätigen wird sie angelegt.
/// </summary>
public sealed record MissingCounterpartSuggestion(
    int TransactionId,
    int TargetAccountId,
    DateOnly Date,
    decimal Amount,
    string Account,
    string TargetAccount,
    string Text);

/// <summary>
/// Findet Umbuchungen, die beim Import nicht erkannt wurden (z. B. weil das Gegenkonto erst später importiert wurde),
/// und verknüpft sie nach Bestätigung. Unverknüpft zählen beide Seiten in den Auswertungen als Einnahme bzw. Ausgabe.
/// </summary>
public sealed class TransferDetectionService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>Paare im Zeitraum; mit <paramref name="accountIds"/> nur solche, die eines dieser Konten berühren.</summary>
    public async Task<IReadOnlyList<TransferPairSuggestion>> FindAsync(DateRange range, IReadOnlySet<int>? accountIds = null,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var pairs = await FindPairsAsync(uow, range, accountIds, ct);
        if (pairs.Count == 0)
        {
            return [];
        }

        var ids = pairs.SelectMany(p => new[] { p.Outgoing.TransactionId, p.Incoming.TransactionId }).ToList();
        var transactions = (await uow.Transactions.GetManyAsync(ids, ct)).ToDictionary(t => t.Id);
        var accounts = (await uow.Accounts.GetAllAsync(includeArchived: true, ct)).ToDictionary(a => a.Id, a => a.Name);
        return pairs.Select(p => new TransferPairSuggestion(
                p.Outgoing.TransactionId, p.Incoming.TransactionId, p.Outgoing.BookingDate, p.Incoming.BookingDate, p.Incoming.Amount,
                accounts.GetValueOrDefault(p.Outgoing.AccountId, "?"), accounts.GetValueOrDefault(p.Incoming.AccountId, "?"),
                Describe(transactions.GetValueOrDefault(p.Outgoing.TransactionId)), Describe(transactions.GetValueOrDefault(p.Incoming.TransactionId))))
            .ToList();
    }

    /// <summary>Anzahl der Paare und fehlenden Gegenbuchungen im Zeitraum – für den Hinweis in den Auswertungen.</summary>
    public async Task<int> CountAsync(DateRange range, IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var pairs = await FindPairsAsync(uow, range, accountIds, ct);
        return pairs.Count + (await FindMissingCounterpartsAsync(uow, range, accountIds, pairs, ct)).Count;
    }

    /// <summary>
    /// Unverknüpfte Buchungen im Zeitraum, die per IBAN ein anderes eigenes Konto nennen und dort kein passendes Gegenstück
    /// haben. Buchungen, die schon als Paar vorgeschlagen werden, sind ausgenommen.
    /// </summary>
    public async Task<IReadOnlyList<MissingCounterpartSuggestion>> FindMissingCounterpartsAsync(DateRange range,
        IReadOnlySet<int>? accountIds = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var pairs = await FindPairsAsync(uow, range, accountIds, ct);
        return await FindMissingCounterpartsAsync(uow, range, accountIds, pairs, ct);
    }

    /// <summary>Legt die fehlenden Gegenbuchungen an und verknüpft sie; liefert die beteiligten Buchungen (beide Seiten).</summary>
    public async Task<IReadOnlyList<int>> CreateCounterpartsAsync(IReadOnlyCollection<int> transactionIds, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var accounts = await uow.Accounts.GetAllAsync(includeArchived: true, ct);
        var byId = accounts.ToDictionary(a => a.Id);
        var detector = new TransferTargetDetector(accounts);
        var transfers = new List<Transfer>();
        foreach (var transaction in await uow.Transactions.GetManyAsync(transactionIds, ct))
        {
            if (await uow.Transactions.FindTransferByTransactionAsync(transaction.Id, ct) is not null
                || detector.FindTarget(transaction.AccountId, transaction.CounterpartyIban, transaction.Purpose, transaction.Amount) is not { } targetId)
            {
                throw new DomainException("Eine der Buchungen wurde inzwischen geändert – bitte die Suche neu starten.");
            }
            var transfer = Transfer.CreateCounterpart(transaction, byId[transaction.AccountId], byId[targetId]);
            uow.Transactions.AddTransfer(transfer);
            transfers.Add(transfer);
        }
        await uow.SaveChangesAsync(ct);
        if (await PensionService.RefreshValuationsAsync(uow, transfers.Select(t => t.IncomingTransaction!.AccountId), ct))
        {
            await uow.SaveChangesAsync(ct);
        }
        return transfers.SelectMany(t => new[] { t.OutgoingTransaction!.Id, t.IncomingTransaction!.Id }).ToList();
    }

    private static async Task<IReadOnlyList<MissingCounterpartSuggestion>> FindMissingCounterpartsAsync(IUnitOfWork uow, DateRange range,
        IReadOnlySet<int>? accountIds, IReadOnlyList<TransferPair> pairs, CancellationToken ct)
    {
        var paired = pairs.SelectMany(p => new[] { p.Outgoing.TransactionId, p.Incoming.TransactionId }).ToHashSet();
        var candidates = (await uow.Transactions.GetUnlinkedTransferCandidatesAsync(excludeAccountId: 0, range, ct))
            .Where(c => !paired.Contains(c.TransactionId) && (accountIds is null || accountIds.Contains(c.AccountId)))
            .Select(c => c.TransactionId)
            .ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        var accounts = await uow.Accounts.GetAllAsync(includeArchived: true, ct);
        var names = accounts.ToDictionary(a => a.Id, a => a.Name);
        var detector = new TransferTargetDetector(accounts);
        return (await uow.Transactions.GetManyAsync(candidates, ct))
            .Where(t => t is { Kind: TransactionKind.Regular, IsPending: false } && t.Amount != 0)
            .Select(t => (Transaction: t, Target: detector.FindTarget(t.AccountId, t.CounterpartyIban, t.Purpose, t.Amount)))
            .Where(x => x.Target is not null)
            .OrderBy(x => x.Transaction.BookingDate).ThenBy(x => x.Transaction.Id)
            .Select(x => new MissingCounterpartSuggestion(x.Transaction.Id, x.Target!.Value, x.Transaction.BookingDate, x.Transaction.Amount,
                names.GetValueOrDefault(x.Transaction.AccountId, "?"), names.GetValueOrDefault(x.Target.Value, "?"), Describe(x.Transaction)))
            .ToList();
    }

    /// <summary>Verknüpft die bestätigten Paare als Umbuchungen; liefert die beteiligten Buchungen (beide Seiten).</summary>
    public async Task<IReadOnlyList<int>> LinkAsync(IReadOnlyCollection<(int OutgoingId, int IncomingId)> pairs, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var transactions = (await uow.Transactions.GetManyAsync(pairs.SelectMany(p => new[] { p.OutgoingId, p.IncomingId }).ToList(), ct))
            .ToDictionary(t => t.Id);
        var linked = new List<int>();
        foreach (var (outgoingId, incomingId) in pairs)
        {
            if (transactions.GetValueOrDefault(outgoingId) is not { } outgoing || transactions.GetValueOrDefault(incomingId) is not { } incoming
                || await uow.Transactions.FindTransferByTransactionAsync(outgoingId, ct) is not null
                || await uow.Transactions.FindTransferByTransactionAsync(incomingId, ct) is not null)
            {
                throw new DomainException("Eine der Buchungen wurde inzwischen geändert – bitte die Suche neu starten.");
            }
            uow.Transactions.AddTransfer(Transfer.Link(outgoing, incoming));
            linked.Add(outgoingId);
            linked.Add(incomingId);
        }
        await uow.SaveChangesAsync(ct);
        return linked;
    }

    private static async Task<IReadOnlyList<TransferPair>> FindPairsAsync(IUnitOfWork uow, DateRange range, IReadOnlySet<int>? accountIds,
        CancellationToken ct)
    {
        // Zeitraum um die Toleranz erweitern, damit Paare über den Rand hinweg gefunden werden.
        var wider = new DateRange(range.From?.AddDays(-TransferMatcher.MaxDaysApart), range.To?.AddDays(TransferMatcher.MaxDaysApart));
        var candidates = await uow.Transactions.GetUnlinkedTransferCandidatesAsync(excludeAccountId: 0, wider, ct);
        return TransferFinder.FindPairs(candidates)
            .Where(p => range.Contains(p.Outgoing.BookingDate) || range.Contains(p.Incoming.BookingDate))
            .Where(p => accountIds is null || accountIds.Contains(p.Outgoing.AccountId) || accountIds.Contains(p.Incoming.AccountId))
            .ToList();
    }

    private static string Describe(Transaction? t) =>
        t is null ? "" : string.Join(" · ", new[] { t.Counterparty, t.Purpose }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
