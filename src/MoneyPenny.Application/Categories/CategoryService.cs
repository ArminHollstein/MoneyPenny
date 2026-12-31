using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Application.Categories;

public sealed record CategoryDraft(int? Id, string Name, int? ParentId, CategoryDirection Direction, bool IsFixedCost, string? Color,
    bool IsTaxRelevant = false);

/// <summary>Kategorie, die weder selbst noch über Unterkategorien verwendet wird.</summary>
public sealed record UnusedCategory(int Id, string Path, int Depth);

public sealed class CategoryService(IUnitOfWorkFactory uowFactory)
{
    public async Task<CategoryHierarchy> GetHierarchyAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
    }

    /// <summary>
    /// Speichert eine Kategorie. Unterkategorien übernehmen die Richtung (Einnahme/Ausgabe) ihrer Hauptkategorie,
    /// eine Richtungsänderung an der Hauptkategorie wird an den ganzen Teilbaum weitergegeben.
    /// </summary>
    public async Task<int> SaveAsync(CategoryDraft draft, CancellationToken ct = default)
    {
        var name = draft.Name.Trim();
        if (name.Length == 0)
        {
            throw new DomainException("Bitte einen Namen angeben.");
        }

        await using var uow = uowFactory.Create();
        var all = await uow.Categories.GetAllAsync(ct);
        var hierarchy = new CategoryHierarchy(all);

        var category = draft.Id is { } id
            ? hierarchy.Find(id) ?? throw new DomainException("Die Kategorie existiert nicht mehr.")
            : new Category { SortOrder = int.MaxValue };

        if (draft.Id is not null && !hierarchy.CanMove(category.Id, draft.ParentId))
        {
            throw new DomainException("Eine Kategorie kann nicht unter sich selbst oder eine ihrer Unterkategorien verschoben werden.");
        }
        if (all.Any(c => c.Id != category.Id && c.ParentId == draft.ParentId
                         && c.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new DomainException($"Auf dieser Ebene gibt es bereits eine Kategorie „{name}“.");
        }

        var direction = draft.ParentId is { } parentId
            ? hierarchy.RootOf(parentId).Direction
            : draft.Direction;

        category.Name = name;
        category.ParentId = draft.ParentId;
        category.IsFixedCost = draft.IsFixedCost;
        category.IsTaxRelevant = draft.IsTaxRelevant;
        category.Color = draft.Color;
        category.Direction = direction;

        if (draft.Id is null)
        {
            uow.Categories.Add(category);
        }
        else
        {
            foreach (var descendantId in hierarchy.SelfAndDescendantIds(category.Id))
            {
                hierarchy.Find(descendantId)!.Direction = direction;
            }
        }

        await uow.SaveChangesAsync(ct);
        return category.Id;
    }

    public async Task<CategoryUsage> GetUsageAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var hierarchy = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
        return await uow.Categories.GetUsageAsync([.. hierarchy.SelfAndDescendantIds(id)], ct);
    }

    /// <summary>
    /// Alle Kategorien ohne Buchungsanteile, Regeln, Budgets, Artikel und Daueraufträge – auch in keiner Unterkategorie.
    /// Systemkategorien (und Kategorien darüber) bleiben außen vor. Reihenfolge wie im Kategorienbaum.
    /// </summary>
    public async Task<IReadOnlyList<UnusedCategory>> GetUnusedAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var hierarchy = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
        var unused = UnusedIds(hierarchy, await uow.Categories.GetReferencedIdsAsync(ct));
        return [.. hierarchy.Flatten()
            .Where(c => unused.Contains(c.Id))
            .Select(c => new UnusedCategory(c.Id, hierarchy.PathOf(c.Id), hierarchy.DepthOf(c.Id)))];
    }

    /// <summary>
    /// Löscht die angegebenen Kategorien, sofern sie beim Löschen noch unbenutzt sind. Eine Kategorie, deren Unterkategorien nicht
    /// alle mitgelöscht werden, bleibt stehen. Liefert die Anzahl gelöschter Kategorien.
    /// </summary>
    public async Task<int> DeleteUnusedAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var hierarchy = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
        var unused = UnusedIds(hierarchy, await uow.Categories.GetReferencedIdsAsync(ct));
        var requested = ids.ToHashSet();
        var deletable = requested
            .Where(id => unused.Contains(id) && hierarchy.SelfAndDescendantIds(id).All(requested.Contains))
            .ToList();

        foreach (var id in deletable.OrderByDescending(hierarchy.DepthOf))
        {
            uow.Categories.Remove(hierarchy.Find(id)!);
        }
        await uow.SaveChangesAsync(ct);
        return deletable.Count;
    }

    private static HashSet<int> UnusedIds(CategoryHierarchy hierarchy, IReadOnlySet<int> referenced) =>
        [.. hierarchy.All
            .Where(c => hierarchy.SelfAndDescendantIds(c.Id).All(id => !referenced.Contains(id) && !hierarchy.Find(id)!.IsSystem))
            .Select(c => c.Id)];

    /// <summary>Löscht eine Kategorie samt Unterkategorien und hängt deren Verwendungen auf <paramref name="reassignToId"/> um.</summary>
    public async Task DeleteAsync(int id, int? reassignToId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var hierarchy = new CategoryHierarchy(await uow.Categories.GetAllAsync(ct));
        var category = hierarchy.Find(id);
        if (category is null)
        {
            return;
        }

        var subtree = hierarchy.SelfAndDescendantIds(id);
        if (subtree.Any(c => hierarchy.Find(c)!.IsSystem))
        {
            throw new DomainException("Systemkategorien (z. B. Dividenden) können umbenannt, aber nicht gelöscht werden.");
        }
        if (reassignToId is { } target && subtree.Contains(target))
        {
            throw new DomainException("Die Ersatzkategorie darf nicht zu den gelöschten Kategorien gehören.");
        }

        await uow.Categories.ReassignAsync([.. subtree], reassignToId, ct);
        foreach (var categoryId in subtree.OrderByDescending(hierarchy.DepthOf))
        {
            uow.Categories.Remove(hierarchy.Find(categoryId)!);
        }
        await uow.SaveChangesAsync(ct);
    }
}
