using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

public class SearchCompletionServiceTests
{
    [Fact]
    public async Task Liefert_Kategorien_Tags_Konten_und_Gegenseiten_nach_Haeufigkeit()
    {
        await using var db = await TestDatabase.CreateAsync();
        var accountId = await db.CreateAccountAsync("Girokonto");
        await using (var uow = db.Factory.Create())
        {
            var hobby = new Category { Name = "Testhobby" };
            uow.Categories.Add(hobby);
            await uow.SaveChangesAsync();
            uow.Categories.Add(new Category { Name = "Gartenpflege", ParentId = hobby.Id });
            await uow.Tags.GetOrCreateAsync(["Urlaub", "Steuer"]);
            foreach (var counterparty in new[] { "Bäcker", "Markt", "Markt", "Markt", "Tankstelle", "Tankstelle", "" })
            {
                uow.Transactions.Add(Transaction.Create(accountId, new DateOnly(2026, 11, 5), -10m, counterparty, "", null));
            }
            await uow.SaveChangesAsync();
        }

        var data = await new SearchCompletionService(db.Factory).GetDataAsync(new DateOnly(2026, 12, 5));

        Assert.Equal(new DateOnly(2026, 12, 5), data.Today);
        Assert.Equal(["Markt", "Tankstelle", "Bäcker"], data.Counterparties);
        Assert.Contains("Girokonto", data.Accounts);
        Assert.Equal(["Steuer", "Urlaub"], data.Tags);
        var garten = Assert.Single(data.Categories, c => c.Value == "Gartenpflege");
        Assert.Equal("Testhobby › Gartenpflege", garten.Description);
        Assert.NotNull(garten.Color);
    }
}
