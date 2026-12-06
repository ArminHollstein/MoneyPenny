using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Lädt die Werte, die die Autovervollständigung im Suchfeld nach einer Kennung vorschlägt.</summary>
public sealed class SearchCompletionService(IUnitOfWorkFactory uowFactory)
{
    public async Task<SearchCompletionData> GetDataAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var hierarchy = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
        var accounts = await uow.Accounts.GetAllAsync(includeArchived: true, ct);
        var tags = await uow.Tags.GetAllAsync(ct);
        var batches = await uow.Imports.GetBatchesAsync(ct);
        return new SearchCompletionData(today)
        {
            Categories = hierarchy.Flatten()
                .Select(c => new SearchCompletionValue(c.Name, hierarchy.PathOf(c.Id), hierarchy.ColorOf(c.Id)))
                .ToList(),
            Tags = tags.Select(t => t.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
            Accounts = accounts.OrderBy(a => a.IsArchived).Select(a => a.Name).ToList(),
            ImportFiles = batches.OrderByDescending(b => b.ImportedAt).Select(b => b.FileName).ToList(),
            Counterparties = await uow.Transactions.GetCounterpartiesByFrequencyAsync(ct),
        };
    }
}
