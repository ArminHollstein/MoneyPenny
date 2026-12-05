using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Categories;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

public sealed class CategoryToolsTests : IAsyncLifetime
{
    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync() => _database = await McpTestDatabase.CreateAsync();

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private CategoryTools CreateTools(FakeHelloVault? hello = null)
    {
        var (access, services) = _database.CreateAccess(hello);
        return new CategoryTools(access, services.GetRequiredService<CategoryService>());
    }

    [Fact]
    public async Task ListCategories_ReturnsTheTreeWithFullPaths()
    {
        var result = await CreateTools().ListCategories();

        var strom = Assert.Single(result, c => c.Path == "Wohnen › Strom");
        Assert.Equal("Strom", strom.Name);
        Assert.Equal("Expense", strom.Direction);
        Assert.True(strom.IsFixedCost);
        Assert.Contains(result, c => c.Path == "Wohnen" && !c.IsFixedCost);
        Assert.Contains(result, c => c.Path == "Gehalt" && c.Direction == "Income");
    }

    [Fact]
    public async Task ListCategories_ParentsComeBeforeTheirChildren()
    {
        var paths = (await CreateTools().ListCategories()).Select(c => c.Path).ToList();

        Assert.True(paths.IndexOf("Wohnen") < paths.IndexOf("Wohnen › Strom"));
    }

    [Fact]
    public async Task ListCategories_OffersNoColorsOrIds()
    {
        var properties = typeof(CategoryOverview).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(["Direction", "IsFixedCost", "IsTaxRelevant", "Name", "Path"], properties);
        Assert.NotEmpty(await CreateTools().ListCategories());
    }

    [Fact]
    public async Task ListCategories_WhenHelloIsCancelled_FailsWithMessage()
    {
        var hello = new FakeHelloVault().Returns(new MoneyPenny.Platform.Security.HelloUnlockResult(MoneyPenny.Platform.Security.HelloUnlockStatus.Cancelled));

        await Assert.ThrowsAsync<DatabaseUnavailableException>(() => CreateTools(hello).ListCategories());
    }
}
