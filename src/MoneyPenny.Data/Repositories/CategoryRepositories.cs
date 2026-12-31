using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Repositories;

internal sealed class CategoryRepository(MoneyPennyDbContext db) : ICategoryRepository
{
    public Task<List<Category>> GetAllAsync(CancellationToken ct = default) => db.Categories.ToListAsync(ct);

    public Task<Category?> FindAsync(int id, CancellationToken ct = default) =>
        db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<CategoryUsage> GetUsageAsync(IReadOnlyCollection<int> categoryIds, CancellationToken ct = default) => new(
        await db.TransactionSplits.CountAsync(s => s.CategoryId != null && categoryIds.Contains(s.CategoryId.Value), ct),
        await db.CategoryRules.CountAsync(r => categoryIds.Contains(r.CategoryId), ct),
        await db.Budgets.CountAsync(b => categoryIds.Contains(b.CategoryId), ct),
        await db.Articles.CountAsync(a => a.CategoryId != null && categoryIds.Contains(a.CategoryId.Value), ct));

    public async Task<HashSet<int>> GetReferencedIdsAsync(CancellationToken ct = default)
    {
        var ids = new HashSet<int>();
        ids.UnionWith(await db.TransactionSplits.Where(s => s.CategoryId != null).Select(s => s.CategoryId!.Value).Distinct().ToListAsync(ct));
        ids.UnionWith(await db.CategoryRules.Select(r => r.CategoryId).Distinct().ToListAsync(ct));
        ids.UnionWith(await db.Budgets.Select(b => b.CategoryId).Distinct().ToListAsync(ct));
        ids.UnionWith(await db.Articles.Where(a => a.CategoryId != null).Select(a => a.CategoryId!.Value).Distinct().ToListAsync(ct));
        ids.UnionWith(await db.RecurringTransactions.Where(r => r.CategoryId != null).Select(r => r.CategoryId!.Value).Distinct().ToListAsync(ct));
        return ids;
    }

    public async Task ReassignAsync(IReadOnlyCollection<int> fromIds, int? toId, CancellationToken ct = default)
    {
        // Über die Change-Tracker-Entitäten statt ExecuteUpdate, damit alles in einem SaveChanges landet.
        var splits = await db.TransactionSplits.Where(s => s.CategoryId != null && fromIds.Contains(s.CategoryId.Value)).ToListAsync(ct);
        splits.ForEach(s => s.CategoryId = toId);

        var rules = await db.CategoryRules.Where(r => fromIds.Contains(r.CategoryId)).ToListAsync(ct);
        if (toId is { } target)
        {
            rules.ForEach(r => r.CategoryId = target);
        }
        else
        {
            db.CategoryRules.RemoveRange(rules);
        }

        var budgets = await db.Budgets.Where(b => fromIds.Contains(b.CategoryId)).ToListAsync(ct);
        db.Budgets.RemoveRange(budgets);

        var articles = await db.Articles.Where(a => a.CategoryId != null && fromIds.Contains(a.CategoryId.Value)).ToListAsync(ct);
        articles.ForEach(a => a.CategoryId = toId);
    }

    public void Add(Category category) => db.Categories.Add(category);

    public void Remove(Category category) => db.Categories.Remove(category);
}

internal sealed class RuleRepository(MoneyPennyDbContext db) : IRuleRepository
{
    public Task<List<CategoryRule>> GetAllAsync(CancellationToken ct = default) =>
        db.CategoryRules.Include(r => r.Conditions).Include(r => r.Category).ToListAsync(ct);

    public Task<CategoryRule?> FindAsync(int id, CancellationToken ct = default) =>
        db.CategoryRules.Include(r => r.Conditions).FirstOrDefaultAsync(r => r.Id == id, ct);

    public void Add(CategoryRule rule) => db.CategoryRules.Add(rule);

    public void Remove(CategoryRule rule) => db.CategoryRules.Remove(rule);
}

internal sealed class TagRepository(MoneyPennyDbContext db) : ITagRepository
{
    public Task<List<Tag>> GetAllAsync(CancellationToken ct = default) => db.Tags.ToListAsync(ct);

    public async Task<List<Tag>> GetOrCreateAsync(IEnumerable<string> names, CancellationToken ct = default)
    {
        var wanted = names.Select(n => n.Trim()).Where(n => n.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var existing = await db.Tags.ToListAsync(ct);
        return wanted.Select(name =>
        {
            var tag = existing.FirstOrDefault(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
            if (tag is null)
            {
                tag = new Tag { Name = name };
                db.Tags.Add(tag);
            }
            return tag;
        }).ToList();
    }
}
