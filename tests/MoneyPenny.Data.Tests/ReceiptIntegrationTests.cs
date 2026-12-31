using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Tests;

/// <summary>Kassenbons mit Positionen, Artikeln und Bild werden gespeichert; Löschen von Buchung oder Kategorie lässt sie bestehen.</summary>
public class ReceiptIntegrationTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0x01, 0x02];

    private static async Task<int> CategoryAsync(TestDatabase db, string name) =>
        (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Name == name).Id;

    private static async Task<(int ReceiptId, int TransactionId)> SaveAsync(TestDatabase db, int categoryId)
    {
        var account = await db.CreateAccountAsync();
        await using var uow = db.Factory.Create();
        var transaction = Transaction.Create(account, Day, -3.22m, "Musterladen", "Einkauf");
        uow.Transactions.Add(transaction);
        await uow.SaveChangesAsync();

        var milk = Article.Create("H-Milch 1,5% 1L", "MUSTERLADEN", categoryId);
        uow.Receipts.AddArticle(milk);
        var receipt = Receipt.Create("Musterladen", Day, 3.22m);
        receipt.TransactionId = transaction.Id;
        receipt.AddItem("H-MILCH 1,5% 1L", 1.09m, milk, quantity: 0.512m, unitPrice: 1.09m);
        receipt.AddItem("Bananen", 2.38m);
        receipt.AddItem("Pfand", -0.25m);
        receipt.AddImage(Image, "image/jpeg");
        uow.Receipts.Add(receipt);
        await uow.SaveChangesAsync();
        return (receipt.Id, transaction.Id);
    }

    [Fact]
    public async Task Receipt_IsStoredWithItemsArticlesAndSeparateImage()
    {
        await using var db = await TestDatabase.CreateAsync();
        var category = await CategoryAsync(db, "Gehalt");
        var (receiptId, transactionId) = await SaveAsync(db, category);

        await using var uow = db.Factory.Create();
        var receipt = (await uow.Receipts.FindAsync(receiptId))!;
        Assert.Equal(("Musterladen", Day, 3.22m, (int?)transactionId), (receipt.Merchant, receipt.PurchaseDate, receipt.Total, receipt.TransactionId));
        Assert.Equal(["H-MILCH 1,5% 1L", "Bananen", "Pfand"], receipt.Items.Select(i => i.Text));
        Assert.Equal([1.09m, 2.38m, -0.25m], receipt.Items.Select(i => i.Amount));
        Assert.Equal((0.512m, (decimal?)1.09m), (receipt.Items[0].Quantity, receipt.Items[0].UnitPrice));
        Assert.Equal(("H MILCH 1,5%", (int?)category), (receipt.Items[0].Article!.Key, receipt.Items[0].Article!.CategoryId));
        Assert.Equal(0m, receipt.Difference);
        Assert.Empty(receipt.Images);

        var image = Assert.Single(await uow.Receipts.GetImagesAsync(receiptId));
        Assert.Equal("image/jpeg", image.MediaType);
        Assert.Equal(Image, image.Data);
    }

    [Fact]
    public async Task DeletingTheTransaction_DeletesTheReceiptInTheDatabase()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (receiptId, transactionId) = await SaveAsync(db, await CategoryAsync(db, "Gehalt"));

        // Direkt über die Datenbank, ohne Dienst: Auch ein Löschweg, der den Bon nicht kennt (z. B. ein Konto samt Buchungen),
        // hinterlässt keinen Bon ohne Buchung.
        await using (var uow = db.Factory.Create())
        {
            uow.Transactions.Remove((await uow.Transactions.FindAsync(transactionId))!);
            await uow.SaveChangesAsync();
        }

        await using var check = db.Factory.Create();
        Assert.Null(await check.Receipts.FindAsync(receiptId));
        Assert.Empty(await check.Receipts.GetUnlinkedAsync());
    }

    [Fact]
    public async Task MergingOrDeletingACategory_MovesOrClearsArticleCategory()
    {
        await using var db = await TestDatabase.CreateAsync();
        var from = await CategoryAsync(db, "Gehalt");
        var to = (await new CategoryService(db.Factory).GetHierarchyAsync()).All.First(c => c.Id != from).Id;
        await SaveAsync(db, from);

        await using (var uow = db.Factory.Create())
        {
            await uow.Categories.ReassignAsync([from], to);
            await uow.SaveChangesAsync();
        }
        await using (var uow = db.Factory.Create())
        {
            Assert.Equal(to, Assert.Single(await uow.Receipts.GetArticlesAsync()).CategoryId);
            await uow.Categories.ReassignAsync([to], null);
            await uow.SaveChangesAsync();
        }

        await using var check = db.Factory.Create();
        Assert.Null(Assert.Single(await check.Receipts.GetArticlesAsync()).CategoryId);
    }
}
