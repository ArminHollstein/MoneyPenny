namespace MoneyPenny.Domain.Categories;

/// <summary>Hilfsfunktionen auf einer flachen Kategorienliste (Pfade, Nachfahren, Verschieben ohne Zyklen).</summary>
public sealed class CategoryHierarchy
{
    public const string PathSeparator = " › ";

    private readonly Dictionary<int, Category> _byId;
    private readonly ILookup<int?, Category> _byParent;
    private Dictionary<int, string>? _colors;

    public CategoryHierarchy(IEnumerable<Category> categories)
    {
        _byId = categories.ToDictionary(c => c.Id);
        _byParent = _byId.Values.ToLookup(c => c.ParentId);
    }

    public IReadOnlyCollection<Category> All => _byId.Values;

    public Category? Find(int id) => _byId.GetValueOrDefault(id);

    public IEnumerable<Category> ChildrenOf(int? parentId) =>
        _byParent[parentId].OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase);

    public string PathOf(int id) => string.Join(PathSeparator, AncestorsAndSelf(id).Reverse().Select(c => c.Name));

    /// <summary>Teilt einen Pfad in die übergeordneten Kategorien (<c>null</c> bei einer Hauptkategorie) und die Endkategorie.</summary>
    public static (string? Parents, string Name) SplitPath(string path)
    {
        var end = path.LastIndexOf(PathSeparator, StringComparison.Ordinal);
        return end < 0 ? (null, path) : (path[..end], path[(end + PathSeparator.Length)..]);
    }

    public int DepthOf(int id) => AncestorsAndSelf(id).Count() - 1;

    public Category RootOf(int id) => AncestorsAndSelf(id).Last();

    /// <summary>
    /// Anzeigefarbe: Hauptkategorien ihre gewählte Farbe, Unterkategorien eine automatische Abstufung der Elternfarbe
    /// (siehe <see cref="CategoryColors"/>).
    /// </summary>
    public string ColorOf(int id)
    {
        _colors ??= ComputeColors();
        return _colors.GetValueOrDefault(id, CategoryColors.Fallback);
    }

    private Dictionary<int, string> ComputeColors()
    {
        var colors = new Dictionary<int, string>();
        foreach (var root in ChildrenOf(null))
        {
            colors[root.Id] = string.IsNullOrWhiteSpace(root.Color) ? CategoryColors.Fallback : root.Color;
            AssignChildColors(root.Id, colors, depth: 1);
        }
        return colors;
    }

    private void AssignChildColors(int parentId, Dictionary<int, string> colors, int depth)
    {
        var children = ChildrenOf(parentId).ToList();
        for (var i = 0; i < children.Count; i++)
        {
            colors[children[i].Id] = CategoryColors.Variant(colors[parentId], i, children.Count, depth);
            AssignChildColors(children[i].Id, colors, depth + 1);
        }
    }

    public IReadOnlySet<int> SelfAndDescendantIds(int id)
    {
        var result = new HashSet<int>();
        var stack = new Stack<int>([id]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!result.Add(current))
            {
                continue;
            }
            foreach (var child in _byParent[current])
            {
                stack.Push(child.Id);
            }
        }
        return result;
    }

    public bool CanMove(int categoryId, int? newParentId) =>
        newParentId is null || !SelfAndDescendantIds(categoryId).Contains(newParentId.Value);

    /// <summary>Alle Kategorien in Baumreihenfolge (Eltern vor Kindern), z. B. für Auswahllisten.</summary>
    public IEnumerable<Category> Flatten() => ChildrenOf(null).SelectMany(FlattenFrom);

    private IEnumerable<Category> FlattenFrom(Category category) =>
        new[] { category }.Concat(ChildrenOf(category.Id).SelectMany(FlattenFrom));

    /// <summary>Die Kategorie selbst und alle Vorfahren, von innen nach außen.</summary>
    public IEnumerable<Category> AncestorsAndSelf(int id)
    {
        var visited = new HashSet<int>();
        var current = Find(id);
        while (current is not null && visited.Add(current.Id))
        {
            yield return current;
            current = current.ParentId is { } parentId ? Find(parentId) : null;
        }
    }
}
