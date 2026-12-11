using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Domain.Tests;

public class CategoryHierarchyTests
{
    private static CategoryHierarchy CreateHierarchy() => new(
    [
        new Category { Id = 1, Name = "Wohnen" },
        new Category { Id = 2, Name = "Strom", ParentId = 1 },
        new Category { Id = 3, Name = "Miete", ParentId = 1 },
        new Category { Id = 4, Name = "Ökostrom-Bonus", ParentId = 2 },
        new Category { Id = 5, Name = "Lebensmittel" },
    ]);

    [Fact]
    public void PathOf_JoinsAncestorNames()
    {
        Assert.Equal("Wohnen › Strom › Ökostrom-Bonus", CreateHierarchy().PathOf(4));
    }

    [Fact]
    public void DepthOf_CountsAncestors()
    {
        var h = CreateHierarchy();

        Assert.Equal([0, 1, 2], new[] { 1, 2, 4 }.Select(h.DepthOf));
    }

    [Fact]
    public void SelfAndDescendantIds_ContainsWholeSubtree()
    {
        Assert.Equal(new HashSet<int> { 1, 2, 3, 4 }, CreateHierarchy().SelfAndDescendantIds(1));
    }

    [Theory]
    [InlineData(1, 4, false)]
    [InlineData(1, 1, false)]
    [InlineData(2, 5, true)]
    [InlineData(4, null, true)]
    public void CanMove_PreventsCycles(int category, int? newParent, bool expected)
    {
        Assert.Equal(expected, CreateHierarchy().CanMove(category, newParent));
    }

    [Fact]
    public void Flatten_ListsParentsBeforeChildrenSortedByName()
    {
        var names = CreateHierarchy().Flatten().Select(c => c.Name);

        Assert.Equal(["Lebensmittel", "Wohnen", "Miete", "Strom", "Ökostrom-Bonus"], names);
    }

    [Fact]
    public void RootOf_ReturnsTopLevelCategory()
    {
        Assert.Equal(1, CreateHierarchy().RootOf(4).Id);
    }

    [Fact]
    public void ColorOf_RootKeepsItsColor_ChildrenGetDistinctShadesOfIt()
    {
        var hierarchy = new CategoryHierarchy(
        [
            new Category { Id = 1, Name = "Lebensmittel", Color = "#22C55E" },
            new Category { Id = 2, Name = "Supermarkt", ParentId = 1, SortOrder = 0 },
            new Category { Id = 3, Name = "Bäckerei", ParentId = 1, SortOrder = 1 },
            new Category { Id = 4, Name = "Getränke", ParentId = 1, SortOrder = 2 },
            new Category { Id = 5, Name = "Aldi", ParentId = 2 },
            new Category { Id = 6, Name = "Edeka", ParentId = 2 },
            new Category { Id = 7, Name = "Lidl", ParentId = 2 },
        ]);

        Assert.Equal("#22C55E", hierarchy.ColorOf(1));
        var all = Enumerable.Range(1, 7).Select(hierarchy.ColorOf).ToList();
        Assert.Equal(7, all.Distinct().Count());
        // Dieselbe Farbfamilie: Grün bleibt der stärkste Anteil.
        Assert.All(all, color => Assert.True(Channel(color, 1) >= Channel(color, 0) && Channel(color, 1) >= Channel(color, 2), color));
        // Geschwister in Reihenfolge von dunkler zu heller.
        Assert.True(Brightness(hierarchy.ColorOf(2)) < Brightness(hierarchy.ColorOf(4)));
    }

    [Fact]
    public void ColorOf_SingleChild_DiffersFromParent_AndRootWithoutColorFallsBack()
    {
        var hierarchy = new CategoryHierarchy(
        [
            new Category { Id = 1, Name = "Wohnen", Color = "#3B82F6" },
            new Category { Id = 2, Name = "Miete", ParentId = 1 },
            new Category { Id = 3, Name = "Sonstiges" },
        ]);

        Assert.NotEqual(hierarchy.ColorOf(1), hierarchy.ColorOf(2));
        Assert.Equal(CategoryColors.Fallback, hierarchy.ColorOf(3));
    }

    [Theory]
    [InlineData("Lebensmittel", null, "Lebensmittel")]
    [InlineData("Lebensmittel › Supermarkt", "Lebensmittel", "Supermarkt")]
    [InlineData("Wohnen › Nebenkosten › Strom", "Wohnen › Nebenkosten", "Strom")]
    [InlineData("Aufgeteilt (2)", null, "Aufgeteilt (2)")]
    [InlineData("", null, "")]
    public void SplitPath_SeparatesParentsFromName(string path, string? parents, string name)
    {
        Assert.Equal((parents, name), CategoryHierarchy.SplitPath(path));
    }

    private static int Channel(string hex, int index) => Convert.ToInt32(hex.Substring(1 + index * 2, 2), 16);

    private static int Brightness(string hex) => Channel(hex, 0) + Channel(hex, 1) + Channel(hex, 2);
}
