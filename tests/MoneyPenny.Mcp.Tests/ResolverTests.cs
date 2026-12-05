using ModelContextProtocol;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen sind erfunden.</summary>
public sealed class ResolverTests
{
    private static readonly List<Account> Accounts =
    [
        new() { Id = 1, Name = "Girokonto" },
        new() { Id = 2, Name = "Tagesgeld" },
    ];

    private static CategoryHierarchy Hierarchy() => new(
    [
        new Category { Id = 1, Name = "Wohnen" },
        new Category { Id = 2, Name = "Strom", ParentId = 1 },
        new Category { Id = 3, Name = "Miete", ParentId = 1 },
        new Category { Id = 4, Name = "Freizeit" },
        new Category { Id = 5, Name = "Sonstiges", ParentId = 1 },
        new Category { Id = 6, Name = "Sonstiges", ParentId = 4 },
    ]);

    [Theory]
    [InlineData("Girokonto")]
    [InlineData("girokonto")]
    [InlineData("  GIROKONTO ")]
    public void Account_IsFoundIgnoringCaseAndWhitespace(string name) => Assert.Equal(1, AccountResolver.Resolve(Accounts, name).Id);

    [Fact]
    public void UnknownAccount_NamesTheExistingOnes()
    {
        var error = Assert.Throws<McpException>(() => AccountResolver.Resolve(Accounts, "Sparbuch"));

        Assert.Contains("Girokonto", error.Message);
        Assert.Contains("Tagesgeld", error.Message);
    }

    [Fact]
    public void AmbiguousAccountName_IsReported()
    {
        List<Account> twins = [new() { Id = 1, Name = "Konto" }, new() { Id = 2, Name = "konto" }];

        Assert.Contains("nicht eindeutig", Assert.Throws<McpException>(() => AccountResolver.Resolve(twins, "Konto")).Message);
    }

    [Theory]
    [InlineData("Wohnen › Strom", 2)]
    [InlineData("wohnen › strom", 2)]
    [InlineData("Wohnen > Strom", 2)]
    [InlineData("Wohnen/Strom", 2)]
    [InlineData("  Wohnen  ›  Strom ", 2)]
    [InlineData("Strom", 2)]
    [InlineData("Wohnen", 1)]
    [InlineData("Freizeit › Sonstiges", 6)]
    public void Category_IsFoundByPathOrUniqueName(string input, int expectedId) =>
        Assert.Equal(expectedId, CategoryResolver.Resolve(Hierarchy(), input).Id);

    [Fact]
    public void AmbiguousLeafName_ListsTheFullPaths()
    {
        var error = Assert.Throws<McpException>(() => CategoryResolver.Resolve(Hierarchy(), "Sonstiges"));

        Assert.Contains("nicht eindeutig", error.Message);
        Assert.Contains("Wohnen › Sonstiges", error.Message);
        Assert.Contains("Freizeit › Sonstiges", error.Message);
    }

    [Fact]
    public void UnknownCategory_SuggestsSimilarPaths()
    {
        var error = Assert.Throws<McpException>(() => CategoryResolver.Resolve(Hierarchy(), "Wohn"));

        Assert.Contains("nicht gefunden", error.Message);
        Assert.Contains("Wohnen › Strom", error.Message);
    }

    [Fact]
    public void UnknownCategoryWithoutSimilarOnes_PointsToListCategories()
    {
        var error = Assert.Throws<McpException>(() => CategoryResolver.Resolve(Hierarchy(), "Raumfahrt"));

        Assert.Contains("list_categories", error.Message);
    }
}
