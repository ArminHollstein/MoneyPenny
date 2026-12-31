using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Categories;

namespace MoneyPenny.App.Tests;

public class CategoryCleanupViewModelTests
{
    private static CategoryCleanupViewModel Create()
    {
        var editor = new CategoryCleanupViewModel(null!);
        editor.Initialize(
        [
            new UnusedCategory(1, "Supermarkt › Akzenta", 1),
            new UnusedCategory(2, "Supermarkt › Lidl › Apfel", 2),
            new UnusedCategory(3, "Supermarkt › Lidl › Apfel › Grün", 3),
            new UnusedCategory(4, "xxx", 0),
        ]);
        return editor;
    }

    private static bool[] Selection(CategoryCleanupViewModel editor) => [.. editor.Rows.Select(r => r.IsSelected)];

    [Fact]
    public void Initialize_SelectsAll_AndSplitsParentPathFromName()
    {
        var editor = Create();

        Assert.Equal([true, true, true, true], Selection(editor));
        Assert.Equal("4 von 4 ausgewählt", editor.SelectionText);
        Assert.Equal(("Supermarkt › Lidl › Apfel › ", "Grün"), (editor.Rows[2].ParentPath, editor.Rows[2].Name));
        Assert.Equal(("", "xxx"), (editor.Rows[3].ParentPath, editor.Rows[3].Name));
    }

    [Fact]
    public void DeselectingAChild_KeepsItsListedParents_ButNotUnrelatedRowsAbove()
    {
        var editor = Create();

        editor.Rows[2].IsSelected = false;

        Assert.Equal([true, false, false, true], Selection(editor));
        Assert.Equal("2 von 4 ausgewählt", editor.SelectionText);
    }

    [Fact]
    public void SelectingAParent_SelectsItsChildren()
    {
        var editor = Create();
        editor.SelectNoneCommand.Execute(null);

        editor.Rows[1].IsSelected = true;

        Assert.Equal([false, true, true, false], Selection(editor));
    }
}
