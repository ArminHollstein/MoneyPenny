using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

public class CategoryTrendViewModelTests
{
    private const int Wohnen = 1, Miete = 2, Strom = 3, Lebensmittel = 4, Gehalt = 5;

    private static readonly CategoryHierarchy Hierarchy = new(
    [
        new Category { Id = Wohnen, Name = "Wohnen" },
        new Category { Id = Miete, Name = "Miete", ParentId = Wohnen },
        new Category { Id = Strom, Name = "Strom", ParentId = Wohnen },
        new Category { Id = Lebensmittel, Name = "Lebensmittel" },
        new Category { Id = Gehalt, Name = "Gehalt", Direction = CategoryDirection.Income },
    ]);

    [Fact]
    public void Options_ContainAllCategoriesOfTheDirection_IncludingSingleOnes()
    {
        var expenses = CategoryTrendViewModel.OptionsFor(Hierarchy, CategoryDirection.Expense);
        var income = CategoryTrendViewModel.OptionsFor(Hierarchy, CategoryDirection.Income);

        Assert.Equal([null, Lebensmittel, Wohnen, Miete, Strom], expenses.Select(o => o.Id));
        Assert.Same(LookupService.AllCategories, expenses[0]);
        Assert.Equal([null, Gehalt], income.Select(o => o.Id));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(Wohnen, Wohnen)] // mit Unterkategorien: der Ring klappt sie auf
    [InlineData(Strom, Wohnen)] // ohne: der Ring zeigt sie neben ihren Geschwistern
    [InlineData(Lebensmittel, null)]
    public void LevelOfRing_IsTheCategory_OrItsParentWithoutChildren(int? selected, int? expected)
    {
        Assert.Equal(expected, CategoryTrendViewModel.LevelOf(Hierarchy, selected));
    }

    [Fact]
    public void AverageLabel_NamesTheGranularity()
    {
        Assert.Equal($"Ø je Monat: {MoneyFormat.Format(92.4m)}", CategoryTrendViewModel.AverageLabel(92.4m, TimeGranularity.Month));
        Assert.StartsWith("Ø je Woche: ", CategoryTrendViewModel.AverageLabel(10m, TimeGranularity.Week));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(Wohnen, false)] // mit Unterkategorien: je Kind ein Segment, Legende bleibt
    [InlineData(Strom, true)]
    [InlineData(Lebensmittel, true)]
    [InlineData(99, false)] // gelöscht
    public void IsSingle_ForASelectedCategoryWithoutChildren(int? selected, bool expected)
    {
        Assert.Equal(expected, CategoryTrendViewModel.IsSingle(Hierarchy, selected));
    }

    [Fact]
    public void AmountLabel_MarksRefunds_AndListsCategoriesOfOther()
    {
        var single = Segment(isOther: false);
        var other = Segment(isOther: true, "Kino", "Bücher", "Sport");

        Assert.Equal(MoneyFormat.Format(12.5m), CategoryTrendViewModel.AmountLabel(single, 12.5m, 2));
        Assert.Equal($"{MoneyFormat.Format(-4m)} (Erstattung)", CategoryTrendViewModel.AmountLabel(single, -4m, 2));
        Assert.Equal($"{MoneyFormat.Format(30m)} (Kino, Bücher und 1 weitere)", CategoryTrendViewModel.AmountLabel(other, 30m, 2));
        Assert.Equal($"{MoneyFormat.Format(30m)} (Kino, Bücher, Sport)", CategoryTrendViewModel.AmountLabel(other, 30m, 3));
    }

    [Theory]
    [InlineData(Lebensmittel, false, false, false, true)]
    [InlineData(null, false, false, false, false)] // Ohne Kategorie
    [InlineData(null, false, true, false, false)] // Weitere
    [InlineData(Wohnen, true, false, false, false)] // direkt in der Elternkategorie
    [InlineData(Strom, true, false, true, true)] // einzelne Kategorie: Klick hebt die Auswahl auf
    public void CanSelect_OnlyRealCategories(int? categoryId, bool isDirect, bool isOther, bool isSingle, bool expected)
    {
        var segment = new CategoryTrendSegment(categoryId, "x", null, isDirect, isOther, [0m], null);

        Assert.Equal(expected, CategoryTrendViewModel.CanSelect(segment, isSingle));
    }

    [Fact]
    public void PeriodHeader_NamesPeriodAndTotal()
    {
        Assert.Equal($"Jan 26 · gesamt {MoneyFormat.Format(980m)}", CategoryTrendViewModel.PeriodHeader(["Jan 26"], [980m], 0));
        Assert.Equal("", CategoryTrendViewModel.PeriodHeader(["Jan 26"], [980m], 1));
    }

    private static CategoryTrendSegment Segment(bool isOther, params string[] otherNames) =>
        new(isOther ? null : Lebensmittel, isOther ? CategoryTrend.OtherName : "Lebensmittel", null, IsDirect: false, isOther, [0m],
            isOther ? otherNames : null);
}
