using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Tools;

namespace MoneyPenny.Mcp.Tests;

/// <summary><c>article_spending</c> gegen eine echte, verschlüsselte Datenbank mit erfundenen Bons.</summary>
public sealed class ArticleToolsTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 11, 29);

    private McpTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await McpTestDatabase.CreateAsync();
        var factory = _database.Writer.GetRequiredService<IUnitOfWorkFactory>();
        var all = (await new CategoryService(factory).GetHierarchyAsync()).All;
        var food = all.First(c => c.Name == "Lebensmittel").Id;
        var drugstore = all.First(c => c.Name == "Drogerie").Id;

        await using var uow = factory.Create();
        var coffee = Article.Create("Kaffee gemahlen 500g", "MUSTERMARKT GMBH", food);
        var soap = Article.Create("Seife", "MUSTERMARKT GMBH", drugstore);
        var milk = Article.Create("Milch Kd-Nr 123456789", null, food);
        foreach (var article in new[] { coffee, soap, milk })
        {
            uow.Receipts.AddArticle(article);
        }
        void Receipt(string merchant, DateOnly date, params (Article Article, decimal Amount)[] items)
        {
            var receipt = Domain.Receipts.Receipt.Create(merchant, date, items.Sum(i => i.Amount));
            foreach (var (article, amount) in items)
            {
                receipt.AddItem(article.Name, amount, article);
            }
            uow.Receipts.Add(receipt);
        }
        Receipt("Mustermarkt GmbH", Today.AddMonths(-3), (coffee, 4.99m), (soap, 1.20m));
        Receipt("Mustermarkt GmbH", Today.AddMonths(-1), (coffee, 5.49m));
        Receipt("Erika Musterfrau", Today.AddDays(-2), (milk, 1.09m));
        Receipt("Mustermarkt GmbH", Today.AddYears(-2), (coffee, 3.99m)); // außerhalb der zwölf Monate
        await uow.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    private ArticleTools CreateTools()
    {
        var (access, services) = _database.CreateAccess();
        return new ArticleTools(access, services.GetRequiredService<ArticleService>(), services.GetRequiredService<CategoryService>(),
            new TransactionMasker(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry()), new FixedTimeProvider(Today));
    }

    [Fact]
    public async Task Default_LastTwelveMonths_SortedBySpending_WithPricesAndHistory()
    {
        var result = await CreateTools().ArticleSpending();

        Assert.Equal((3, 12.77m, false), (result.Count, result.TotalSpent, result.Truncated));
        var coffee = result.Articles[0];
        Assert.Equal(("Kaffee gemahlen 500g", "Lebensmittel", 2, 10.48m), (coffee.Article, coffee.Category, coffee.Purchases, coffee.Spent));
        Assert.Equal((4.99m, 5.49m, 5.24m), (coffee.FirstUnitPrice, coffee.LastUnitPrice, coffee.AverageUnitPrice));
        Assert.Equal([4.99m, 5.49m], coffee.PriceHistory!.Select(p => p.UnitPrice));
        Assert.Equal(["Mustermarkt GmbH"], coffee.Merchants);
    }

    [Fact]
    public async Task FiltersByCategoryAndText_AndKeepsLongerPeriods()
    {
        var tools = CreateTools();

        var drugstore = await tools.ArticleSpending(category: "Drogerie");
        var coffee = await tools.ArticleSpending(from: Today.AddYears(-3), text: "KAFFEE");

        Assert.Equal(["Seife"], drugstore.Articles.Select(a => a.Article));
        Assert.Equal((3, 14.47m), (Assert.Single(coffee.Articles).Purchases, coffee.TotalSpent));
    }

    [Fact]
    public async Task PrivateMerchantsAndNumbersInNames_AreMasked()
    {
        var result = await CreateTools().ArticleSpending(text: "milch");
        var json = JsonSerializer.Serialize(result);

        Assert.DoesNotContain("Musterfrau", json);
        Assert.DoesNotContain("123456789", json);
        Assert.StartsWith("Gegenseite #", Assert.Single(Assert.Single(result.Articles).Merchants));
    }

    [Fact]
    public async Task InvalidLimit_IsRejected()
    {
        await Assert.ThrowsAsync<McpException>(() => CreateTools().ArticleSpending(limit: 0));
    }
}
