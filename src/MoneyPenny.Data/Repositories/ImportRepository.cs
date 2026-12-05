using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Repositories;

internal sealed class ImportRepository(MoneyPennyDbContext db) : IImportRepository
{
    public Task<List<ImportProfile>> GetProfilesAsync(CancellationToken ct = default) => db.ImportProfiles.ToListAsync(ct);

    public Task<ImportProfile?> FindProfileAsync(int id, CancellationToken ct = default) =>
        db.ImportProfiles.FirstOrDefaultAsync(p => p.Id == id, ct);

    public void AddProfile(ImportProfile profile) => db.ImportProfiles.Add(profile);

    public void RemoveProfile(ImportProfile profile) => db.ImportProfiles.Remove(profile);

    public Task<List<ImportBatchSummary>> GetBatchesAsync(CancellationToken ct = default) =>
        db.ImportBatches
            .Join(db.Accounts, b => b.AccountId, a => a.Id, (b, a) => new { Batch = b, AccountName = a.Name })
            .OrderByDescending(x => x.Batch.ImportedAt)
            .Select(x => new ImportBatchSummary(x.Batch.Id, x.Batch.FileName, x.Batch.ImportedAt, x.Batch.AccountId, x.AccountName,
                x.Batch.RowCount, db.Transactions.Count(t => t.ImportBatchId == x.Batch.Id),
                db.PendingRestorePoints.Count(p => p.ImportBatchId == x.Batch.Id)))
            .ToListAsync(ct);

    public Task<ImportBatch?> FindBatchAsync(int id, CancellationToken ct = default) =>
        db.ImportBatches.FirstOrDefaultAsync(b => b.Id == id, ct);

    public Task<bool> HasLaterOpeningChangeAsync(ImportBatch batch, CancellationToken ct = default) =>
        db.ImportBatches.AnyAsync(b => b.AccountId == batch.AccountId && b.Id > batch.Id && b.PreviousOpeningDate != null, ct);

    public Task<List<Transaction>> GetBatchTransactionsAsync(int batchId, CancellationToken ct = default) =>
        db.Transactions.Include(t => t.Splits).Where(t => t.ImportBatchId == batchId).ToListAsync(ct);

    public Task<List<BalanceCheckpoint>> GetBatchCheckpointsAsync(int batchId, CancellationToken ct = default) =>
        db.BalanceCheckpoints.Where(c => c.ImportBatchId == batchId).ToListAsync(ct);

    public void AddBatch(ImportBatch batch) => db.ImportBatches.Add(batch);

    public void AddPendingRestorePoint(PendingRestorePoint point) => db.PendingRestorePoints.Add(point);

    public async Task<Dictionary<int, PendingSnapshot>> GetPendingRestorePointsAsync(int batchId, CancellationToken ct = default) =>
        (await db.PendingRestorePoints.Where(p => p.ImportBatchId == batchId).ToListAsync(ct))
        .ToDictionary(p => p.TransactionId, p => p.Snapshot);

    public void RemoveBatch(ImportBatch batch) => db.ImportBatches.Remove(batch);

    public Task<List<TextReplacement>> GetReplacementsAsync(CancellationToken ct = default) => db.TextReplacements.ToListAsync(ct);

    public void AddReplacement(TextReplacement replacement) => db.TextReplacements.Add(replacement);
}
