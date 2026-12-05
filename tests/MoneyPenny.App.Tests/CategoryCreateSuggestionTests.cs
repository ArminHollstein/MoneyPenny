using MoneyPenny.App.Controls;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Categories;

namespace MoneyPenny.App.Tests;

public class CategoryCreateSuggestionTests
{
    private static readonly CategoryOption None = new(null, "Keine Kategorie", "Keine Kategorie", 0, null, null);
    private static readonly CategoryOption Wohnen = Option(1, "Wohnen", "Wohnen", 0);
    private static readonly CategoryOption Nebenkosten = Option(2, "Nebenkosten", "Wohnen › Nebenkosten", 1);
    private static readonly CategoryOption Auto = Option(3, "Auto", "Auto", 0);
    private static readonly CategoryOption AutoNebenkosten = Option(4, "Nebenkosten", "Auto › Nebenkosten", 1);
    private static readonly CategoryOption[] Options = [None, Wohnen, Nebenkosten, Auto, AutoNebenkosten];

    private static CategoryOption Option(int id, string name, string path, int depth) =>
        new(id, name, path, depth, CategoryDirection.Expense, null);

    [Fact]
    public void Without_text_the_highlighted_category_becomes_the_parent()
    {
        var suggestion = CategoryCreateSuggestion.From("", Wohnen, Options);

        Assert.Equal("", suggestion.Name);
        Assert.Equal(Wohnen, suggestion.Parent);
        Assert.Equal("Neue Kategorie in „Wohnen“ anlegen …", suggestion.Label);
    }

    [Fact]
    public void Without_text_and_without_real_category_there_is_no_parent()
    {
        var suggestion = CategoryCreateSuggestion.From("  ", None, Options);

        Assert.Null(suggestion.Parent);
        Assert.Equal("Neue Kategorie anlegen …", suggestion.Label);
    }

    [Fact]
    public void Plain_text_ignores_the_highlighted_match()
    {
        var suggestion = CategoryCreateSuggestion.From("Wasser", Wohnen, Options);

        Assert.Equal("Wasser", suggestion.Name);
        Assert.Null(suggestion.Parent);
        Assert.Equal("Neue Kategorie „Wasser“ anlegen …", suggestion.Label);
    }

    [Theory]
    [InlineData("Wohnen/Wasser")]
    [InlineData("wohnen / Wasser")]
    [InlineData("Wohnen › Wasser")]
    [InlineData("Wohnen>Wasser")]
    public void Path_splits_into_parent_and_name(string text)
    {
        var suggestion = CategoryCreateSuggestion.From(text, null, Options);

        Assert.Equal("Wasser", suggestion.Name);
        Assert.Equal(Wohnen, suggestion.Parent);
        Assert.Equal("„Wasser“ in „Wohnen“ anlegen …", suggestion.Label);
    }

    [Fact]
    public void Path_reaches_subcategories()
    {
        var suggestion = CategoryCreateSuggestion.From("Wohnen/Nebenkosten/Wasser", null, Options);

        Assert.Equal("Wasser", suggestion.Name);
        Assert.Equal(Nebenkosten, suggestion.Parent);
    }

    [Fact]
    public void Unique_subcategory_name_is_enough()
    {
        var options = new[] { Wohnen, Nebenkosten };

        var suggestion = CategoryCreateSuggestion.From("Nebenkosten/Wasser", null, options);

        Assert.Equal(Nebenkosten, suggestion.Parent);
    }

    [Fact]
    public void Ambiguous_name_keeps_the_whole_text_as_name()
    {
        var suggestion = CategoryCreateSuggestion.From("Nebenkosten/Wasser", null, Options);

        Assert.Equal("Nebenkosten/Wasser", suggestion.Name);
        Assert.Null(suggestion.Parent);
    }

    [Fact]
    public void Unknown_parent_keeps_the_whole_text_as_name()
    {
        var suggestion = CategoryCreateSuggestion.From("Hobby/Fotografie", null, Options);

        Assert.Equal("Hobby/Fotografie", suggestion.Name);
        Assert.Null(suggestion.Parent);
    }

    [Fact]
    public void Trailing_separator_only_picks_the_parent()
    {
        var suggestion = CategoryCreateSuggestion.From("Wohnen/", null, Options);

        Assert.Equal("", suggestion.Name);
        Assert.Equal(Wohnen, suggestion.Parent);
    }
}
