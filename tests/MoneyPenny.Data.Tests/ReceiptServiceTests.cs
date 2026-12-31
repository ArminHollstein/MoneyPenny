using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.Data.Tests;

/// <summary>Bon erkennen, Artikel zuordnen, Buchung finden und aufteilen – mit erfundenen Bons und Buchungen.</summary>
public class ReceiptServiceTests
{
    private static readonly DateOnly Day = new(2026, 11, 28);
    private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0x01];

    private sealed class FakeReader(params string[] lines) : IReceiptTextReader
    {
        public Task<ReceiptText> ReadAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult(new ReceiptText(lines.Select(l => l.Replace("|", TextLineBuilder.ColumnGap)).ToList(), ReceiptTextSource.Ocr));

        public Task<IReadOnlyList<ReceiptText>> ReadOcrVariantsAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReceiptText>>([]);
    }

    private sealed class FakeImages : IReceiptImagePreparer
    {
        public Task<PreparedImage> PrepareAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult(new PreparedImage(content, "image/jpeg"));
    }

    /// <summary>Musterladen-Bon: Milch, Zahnpasta, Bananen – Summe 6,52 €.</summary>
    private static ReceiptService Service(TestDatabase db) => new(db.Factory,
        new ReceiptRecognizer(new FakeReader("Musterladen", "Milch 1,5%|1,09 A", "Zahnpasta|2,95 B", "Bananen|2,48 A", "SUMME|6,52",
            "28.11.2026 14:23"), new ReceiptParser()), new FakeImages());

    private static async Task<(int Food, int Drugstore)> CategoriesAsync(TestDatabase db)
    {
        var all = (await new CategoryService(db.Factory).GetHierarchyAsync()).All;
        return (all.First(c => c.Name == "Lebensmittel").Id, all.First(c => c.Name == "Drogerie").Id);
    }

    private static async Task<int> BookAsync(TestDatabase db, int account, DateOnly date, decimal amount, string counterparty,
        int? category = null) =>
        await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, account, date, null, amount, counterparty, null,
            "Kartenzahlung", null, null, [new SplitLine(amount, category)], [], ApplyRules: false));

    private static async Task AddArticleAsync(TestDatabase db, string text, string? merchantKey, int? category)
    {
        await using var uow = db.Factory.Create();
        uow.Receipts.AddArticle(Article.Create(text, merchantKey, category));
        await uow.SaveChangesAsync();
    }

    /// <summary>Ein neuer Bon braucht eine Buchung – ohne passende Bankbuchung eine Vormerkung auf einem eigenen Konto.</summary>
    private static async Task<ReceiptTarget> PendingTargetAsync(TestDatabase db) =>
        new ReceiptTarget.CreatePending(await db.CreateAccountAsync(name: $"Giro {Guid.NewGuid():N}"));

    /// <summary>Bon ohne Buchung, wie ihn ältere Versionen hinterlassen konnten (abgelegt, gelöst oder Buchung gelöscht).</summary>
    private static async Task<int> AddUnlinkedReceiptAsync(TestDatabase db, string article)
    {
        await using var uow = db.Factory.Create();
        var receipt = Receipt.Create("Musterladen", Day, 2.19m);
        receipt.AddItem(article, 2.19m, Article.Create(article, "MUSTERLADEN", null));
        uow.Receipts.Add(receipt);
        await uow.SaveChangesAsync();
        return receipt.Id;
    }

    private static ReceiptInput Input(ReceiptProposal proposal, ReceiptTarget target) => new(
        proposal.Draft.Merchant, proposal.Draft.PurchaseDate!.Value, proposal.Draft.Total!.Value,
        proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList(),
        target);

    [Fact]
    public async Task Prepare_MatchesArticlesAndSuggestsCategoriesInOrder()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync();
        await AddArticleAsync(db, "MILCH 1,5% 1L", "MUSTERLADEN", food);   // bekannt bei diesem Händler
        await AddArticleAsync(db, "Zahnpasta", "ANDERER MARKT", drugstore); // nur woanders bekannt
        await BookAsync(db, account, Day.AddDays(-30), -20m, "Musterladen", food);
        await BookAsync(db, account, Day.AddDays(-20), -15m, "MUSTERLADEN SAGT DANKE", food);

        var proposal = await Service(db).PrepareAsync(Photo);

        Assert.Equal("MUSTERLADEN", proposal.MerchantKey);
        Assert.Equal(
            [(ArticleMatch.Existing, (int?)food), (ArticleMatch.SameTextOtherMerchant, drugstore), (ArticleMatch.MerchantHistory, food)],
            proposal.Items.Select(i => (i.Match, i.CategoryId)));
        Assert.NotNull(proposal.Items[0].ArticleId);
        Assert.Null(proposal.Items[1].ArticleId);
    }

    [Fact]
    public async Task Prepare_WithoutHistory_LeavesCategoryEmpty()
    {
        await using var db = await TestDatabase.CreateAsync();

        var proposal = await Service(db).PrepareAsync(Photo);

        Assert.All(proposal.Items, i => Assert.Equal((ArticleMatch.None, (int?)null), (i.Match, i.CategoryId)));
    }

    [Fact]
    public async Task Prepare_FindsMatchingTransactions_SameMerchantFirst_WithoutLinkedOrDistantOnes()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var other = await BookAsync(db, account, Day, -6.52m, "PAYPAL EUROPE");
        var merchant = await BookAsync(db, account, Day.AddDays(2), -6.52m, "MUSTERLADEN SAGT DANKE 4711");
        await BookAsync(db, account, Day.AddDays(9), -6.52m, "Musterladen");   // zu spät
        await BookAsync(db, account, Day, -6.53m - 0.01m, "Musterladen");      // anderer Betrag
        var linked = await BookAsync(db, account, Day, -6.52m, "Musterladen");
        await using (var uow = db.Factory.Create())
        {
            var receipt = Receipt.Create("Musterladen", Day, 6.52m);
            receipt.TransactionId = linked;
            uow.Receipts.Add(receipt);
            await uow.SaveChangesAsync();
        }

        var proposal = await Service(db).PrepareAsync(Photo);

        Assert.Equal([(merchant, true), (other, false)], proposal.Candidates.Select(c => (c.TransactionId, c.SameMerchant)));
    }

    [Fact]
    public async Task MergedArticle_RecognizesTheReceiptTextOfTheMergedSource_InProposalAndOnSave()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        await AddArticleAsync(db, "Frische Milch", "MUSTERLADEN", food);
        await AddArticleAsync(db, "MILCH 1,5% 1L", "MUSTERLADEN", null);
        int target, source;
        await using (var uow = db.Factory.Create())
        {
            var articles = await uow.Receipts.GetArticlesAsync();
            (target, source) = (articles.Single(a => a.Name == "Frische Milch").Id, articles.Single(a => a.Name == "MILCH 1,5% 1L").Id);
        }
        await new ArticleService(db.Factory).MergeManyAsync([source], target, "Milch", resplitLinked: false);

        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        Assert.Equal((target, "Milch", (int?)food), (proposal.Items[0].ArticleId, proposal.Items[0].ArticleName, proposal.Items[0].CategoryId));

        // Auch ohne Vorschlag (Position ohne Artikel-Id) landet der Bontext beim zusammengeführten Artikel statt bei einem neuen.
        var input = Input(proposal, await PendingTargetAsync(db)) with
        {
            Items = [new("Milch 1,5%", 1.09m, null, "Milch 1,5%", food), new("Bananen", 5.43m, null, "Bananen", food)],
        };
        var saved = await service.SaveAsync(input, Photo);

        await using var check = db.Factory.Create();
        Assert.Equal(target, (await check.Receipts.FindAsync(saved.ReceiptId))!.Items[0].ArticleId);
        Assert.Equal(["Bananen", "Milch"], (await check.Receipts.GetArticlesAsync()).Select(a => a.Name));
    }

    [Fact]
    public async Task Save_LinkedTransaction_IsSplitPerPosition_AndArticlesAreCreated()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync();
        var transactionId = await BookAsync(db, account, Day.AddDays(1), -6.52m, "MUSTERLADEN SAGT DANKE");
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var input = Input(proposal, new ReceiptTarget.LinkTransaction(transactionId)) with
        {
            Items =
            [
                new("Milch 1,5%", 1.09m, null, "Milch 1,5%", food),
                new("Zahnpasta", 2.95m, null, "Zahnpasta", drugstore),
                new("Bananen", 2.48m, null, "Bananen", food),
            ],
        };

        var result = await service.SaveAsync(input, Photo);

        await using var uow = db.Factory.Create();
        var transaction = (await uow.Transactions.FindAsync(transactionId))!;
        Assert.Equal([(-1.09m, (int?)food), (-2.95m, drugstore), (-2.48m, food)], transaction.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId)));
        var receipt = (await uow.Receipts.FindAsync(result.ReceiptId))!;
        Assert.Equal((transactionId, 3), (receipt.TransactionId!.Value, receipt.Items.Count));
        Assert.All(receipt.Items, i => Assert.Equal("MUSTERLADEN", i.Article!.MerchantKey));
        Assert.Equal(Photo, Assert.Single(await uow.Receipts.GetImagesAsync(result.ReceiptId)).Data);
        Assert.Equal(3, (await uow.Receipts.GetArticlesAsync()).Count);

        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(input, Photo));
    }

    [Fact]
    public async Task Discount_IsStoredWithoutArticle_AndSplitIntoTheCategoryOfThePositionAbove()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync();
        var transactionId = await BookAsync(db, account, Day, -4.24m, "Musterladen");
        var service = new ReceiptService(db.Factory, new ReceiptRecognizer(new FakeReader(
            "Musterladen", "Zahnpasta|2,95 B", "Feta|1,99 A", "Preisvorteil|-0,70", "SUMME|4,24", "28.11.2026 14:23"), new ReceiptParser()),
            new FakeImages());
        var proposal = await service.PrepareAsync(Photo);
        Assert.Equal((DraftItemKind.Discount, (int?)null, (int?)null),
            (proposal.Items[2].Draft.Kind, proposal.Items[2].ArticleId, proposal.Items[2].CategoryId));

        var input = Input(proposal, new ReceiptTarget.LinkTransaction(transactionId)) with
        {
            Items =
            [
                new("Zahnpasta", 2.95m, null, "Zahnpasta", drugstore),
                new("Feta", 1.99m, null, "Feta", food),
                new("Preisvorteil", -0.70m, null, "", drugstore, IsDiscount: true),
            ],
        };
        var saved = await service.SaveAsync(input, Photo);

        Assert.Equal([(-2.95m, (int?)drugstore), (-1.99m, food), (0.70m, food)], await SplitsAsync(db, transactionId));
        Assert.Equal([new ReceiptSplitPosition("Zahnpasta", false), new("Feta", false), new("Preisvorteil", true)],
            await service.GetSplitArticlesAsync(transactionId));
        await using (var uow = db.Factory.Create())
        {
            Assert.Equal(["Feta", "Zahnpasta"], (await uow.Receipts.GetArticlesAsync()).Select(a => a.Name).Order());
        }
        var loaded = (await service.LoadAsync(saved.ReceiptId)).Proposal.Items[2];
        Assert.Equal((DraftItemKind.Discount, -0.70m, (int?)null), (loaded.Draft.Kind, loaded.Draft.Amount, loaded.ArticleId));

        // Ausgaben je Artikel nach Rabatt, der Preisverlauf mit dem regulären Preis.
        var feta = (await new ArticleService(db.Factory).GetOverviewAsync()).Single(a => a.Name == "Feta");
        Assert.Equal((1, 1.29m, (decimal?)1.99m), (feta.Purchases, feta.Spent, feta.LastUnitPrice));
        var purchase = Assert.Single(await new ArticleService(db.Factory).GetPurchasesAsync(feta.Id));
        Assert.Equal((1.29m, -0.70m, 1.99m, 4.24m), (purchase.Amount, purchase.Discount, purchase.UnitPrice, purchase.ReceiptTotal));

        // Ansicht auf der Artikelseite: Positionen wie gedruckt, Rabatt ohne Artikel, das Bild.
        var view = await service.GetViewAsync(saved.ReceiptId);
        Assert.Equal(("Musterladen", Day, 4.24m), (view.Merchant, view.PurchaseDate, view.Total));
        Assert.Equal([("Zahnpasta", false, 2.95m), ("Feta", false, 1.99m), ("Preisvorteil", true, -0.70m)],
            view.Lines.Select(l => (l.Text, l.IsDiscount, l.Amount)));
        Assert.Equal((feta.Id, "Feta"), (view.Lines[1].ArticleId, view.Lines[1].ArticleName));
        Assert.Null(view.Lines[2].ArticleId);
        Assert.Equal(Photo, view.Image?.Data);
        await Assert.ThrowsAsync<DomainException>(() => service.GetViewAsync(-1));
    }

    [Fact]
    public async Task Prepare_OffersEarlierBookingAtSameMerchant_ButNotOtherMerchantsOrPending()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var earlier = await BookAsync(db, account, Day.AddDays(-25), -6.52m, "VISA MUSTERLADEN SAGT DANKE");
        await BookAsync(db, account, Day.AddDays(-20), -6.52m, "Anderer Markt");
        await BookAsync(db, account, Day.AddDays(-60), -6.52m, "Musterladen");

        var candidates = (await Service(db).PrepareAsync(Photo)).Candidates;

        var only = Assert.Single(candidates);
        Assert.Equal((earlier, true), (only.TransactionId, only.IsEarlier));
    }

    [Fact]
    public async Task Update_RelinkFromOwnPending_DeletesPendingAndSplitsBankBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync();
        var bank = await BookAsync(db, account, Day.AddDays(-25), -6.52m, "VISA MUSTERLADEN SAGT DANKE");
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var items = proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, null, i.ArticleName, food)).ToList();
        var saved = await service.SaveAsync(Input(proposal, new ReceiptTarget.CreatePending(account)) with { Items = items }, Photo);

        var stored = (await service.LoadAsync(saved.ReceiptId)).Proposal.Items
            .Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        var result = await service.UpdateAsync(saved.ReceiptId,
            new ReceiptInput("Musterladen", Day.AddDays(-25), 6.52m, stored, new ReceiptTarget.LinkTransaction(bank)));

        Assert.True(result.RemovedPending);
        await using var uow = db.Factory.Create();
        Assert.Null(await uow.Transactions.FindAsync(saved.TransactionId!.Value));
        var booked = (await uow.Transactions.FindAsync(bank))!;
        Assert.Equal(-6.52m, booked.Amount);
        Assert.All(booked.Splits, s => Assert.Equal(food, s.CategoryId));
        Assert.Equal(bank, (await uow.Receipts.FindAsync(saved.ReceiptId))!.TransactionId);
    }

    [Fact]
    public async Task Update_RelinkFromBankBooking_KeepsPreviousBooking()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var first = await BookAsync(db, account, Day, -6.52m, "Musterladen");
        var second = await BookAsync(db, account, Day.AddDays(1), -6.52m, "Musterladen");
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var saved = await service.SaveAsync(Input(proposal, new ReceiptTarget.LinkTransaction(first)), Photo);
        var stored = (await service.LoadAsync(saved.ReceiptId)).Proposal.Items
            .Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();

        var result = await service.UpdateAsync(saved.ReceiptId, new ReceiptInput("Musterladen", Day, 6.52m, stored, new ReceiptTarget.LinkTransaction(second)));

        Assert.False(result.RemovedPending);
        await using var uow = db.Factory.Create();
        Assert.NotNull(await uow.Transactions.FindAsync(first));
        Assert.Equal(second, (await uow.Receipts.FindAsync(saved.ReceiptId))!.TransactionId);
    }

    [Fact]
    public async Task Save_CreatePending_BooksALaterBankImportOntoIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync();
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var input = Input(proposal, new ReceiptTarget.CreatePending(account)) with
        {
            Items = proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, null, i.ArticleName, food)).ToList(),
        };

        var result = await service.SaveAsync(input, Photo);

        await using var uow = db.Factory.Create();
        var pending = (await uow.Transactions.FindAsync(result.TransactionId!.Value))!;
        Assert.True(pending.IsPending);
        Assert.Equal((Day, -6.52m, "Musterladen"), (pending.BookingDate, pending.Amount, pending.Counterparty));
        Assert.All(pending.Splits, s => Assert.Equal(food, s.CategoryId));
        Assert.Equal(pending.Id, (await uow.Receipts.FindAsync(result.ReceiptId))!.TransactionId);
    }

    [Fact]
    public async Task Save_AsPending_ExistingArticleTakesConfirmedCategory_SameTextSharesNewArticle()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, drugstore) = await CategoriesAsync(db);
        await AddArticleAsync(db, "Milch 1,5%", "MUSTERLADEN", food);
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var milkId = proposal.Items[0].ArticleId;
        var input = Input(proposal, await PendingTargetAsync(db)) with
        {
            Items =
            [
                new("Milch 1,5%", 1.09m, milkId, "Milch 1,5%", drugstore),
                new("Bananen", 1.24m, null, "Bananen", food),
                new("BANANEN", 1.24m, null, "BANANEN", food),
            ],
        };

        var result = await service.SaveAsync(input, Photo);

        Assert.NotNull(result.TransactionId);
        await using var uow = db.Factory.Create();
        var articles = await uow.Receipts.GetArticlesAsync();
        Assert.Equal(2, articles.Count);
        Assert.Equal(drugstore, articles.Single(a => a.Id == milkId).CategoryId);
        var receipt = (await uow.Receipts.FindAsync(result.ReceiptId))!;
        Assert.Equal(receipt.Items[1].ArticleId, receipt.Items[2].ArticleId);
    }

    /// <summary>Bon „Musterladen“ mit drei Positionen, mit einer neuen Bankbuchung verknüpft, eine Zeile je Position.</summary>
    private static async Task<(ReceiptService Service, ReceiptSaveResult Saved, int Food, int Drugstore)> SaveLinkedAsync(TestDatabase db,
        DateOnly? bookingDate = null)
    {
        var (food, drugstore) = await CategoriesAsync(db);
        var account = await db.CreateAccountAsync(name: $"Giro {Guid.NewGuid():N}");
        var transactionId = await BookAsync(db, account, bookingDate ?? Day.AddDays(1), -6.52m, "MUSTERLADEN SAGT DANKE");
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var input = Input(proposal, new ReceiptTarget.LinkTransaction(transactionId)) with
        {
            Items =
            [
                new("Milch 1,5%", 1.09m, null, "Milch 1,5%", food),
                new("Zahnpasta", 2.95m, null, "Zahnpasta", drugstore),
                new("Bananen", 2.48m, null, "Bananen", food),
            ],
        };
        return (service, await service.SaveAsync(input, Photo), food, drugstore);
    }

    private static async Task<IReadOnlyList<(decimal, int?)>> SplitsAsync(TestDatabase db, int transactionId)
    {
        await using var uow = db.Factory.Create();
        return (await uow.Transactions.FindAsync(transactionId))!.Splits.OrderBy(s => s.Id).Select(s => (s.Amount, s.CategoryId)).ToList();
    }

    [Fact]
    public async Task SavingTheBooking_KeepsOneSplitPerPosition_EvenIfTheDialogSendsOtherSplits()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (_, saved, food, drugstore) = await SaveLinkedAsync(db);
        var id = saved.TransactionId!.Value;
        var transactions = new TransactionService(db.Factory);
        var t = (await transactions.GetAsync(id))!.Transaction;

        await transactions.SaveAsync(new TransactionDraft(id, t.AccountId, t.BookingDate, t.ValueDate, -9m, t.Counterparty, null, t.Purpose,
            t.BookingText, "Notiz", [new SplitLine(-9m, food)], [], ApplyRules: false));

        Assert.Equal([(-1.09m, (int?)food), (-2.95m, drugstore), (-2.48m, food)], await SplitsAsync(db, id));
    }

    [Fact]
    public async Task SplitArticles_NameTheArticleOfEachLine_AndAreNullForGroupedOrMissingReceipts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, food, drugstore) = await SaveLinkedAsync(db);
        var id = saved.TransactionId!.Value;

        Assert.Equal(["Milch 1,5%", "Zahnpasta", "Bananen"], (await service.GetSplitArticlesAsync(id))!.Select(p => p!.Name));

        await using (var uow = db.Factory.Create())
        {
            var transaction = (await uow.Transactions.FindAsync(id))!;
            transaction.SetAmountAndSplits(-6.52m, [new SplitLine(-3.57m, food), new SplitLine(-2.95m, drugstore)]);
            await uow.SaveChangesAsync();
        }
        Assert.Null(await service.GetSplitArticlesAsync(id));
        Assert.Null(await service.GetSplitArticlesAsync(-1));
    }

    [Fact]
    public async Task Load_ReturnsStoredItemsWithArticles_SummaryAndImage()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, food, _) = await SaveLinkedAsync(db);

        var data = await service.LoadAsync(saved.ReceiptId);
        var summary = await service.GetForTransactionAsync(saved.TransactionId!.Value);

        Assert.Equal(saved.TransactionId, data.TransactionId);
        Assert.Equal(Photo, data.Image!.Data);
        Assert.Equal(ReceiptService.StoredLayout, data.Proposal.Draft.Layout);
        Assert.All(data.Proposal.Items, i => Assert.Equal(ArticleMatch.Existing, i.Match));
        Assert.Equal((food, "Milch 1,5%"), (data.Proposal.Items[0].CategoryId!.Value, data.Proposal.Items[0].ArticleName));
        Assert.Equal(new ReceiptSummary(saved.ReceiptId, "Musterladen", Day, 6.52m, 3), summary);
    }

    [Fact]
    public async Task NewArticle_WithReadableName_IsRecognizedByItsReceiptTextNextTime()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var items = proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, null, i.ArticleName, food)).ToList();
        items[0] = items[0] with { ArticleName = "Frische Vollmilch" };
        await service.SaveAsync(Input(proposal, await PendingTargetAsync(db)) with { Items = items }, Photo);

        var next = await service.PrepareAsync(Photo);

        Assert.Equal((ArticleMatch.Existing, "Frische Vollmilch"), (next.Items[0].Match, next.Items[0].ArticleName));
    }

    /// <summary>
    /// Ordnet der Nutzer einer Position einen anderen Artikel zu, lernt dieser den Bontext: Der nächste Bon schlägt ihn vor –
    /// auch wenn der früher angelegte Artikel mit genau diesem Text noch existiert. Ordnet er ihn zurück, gilt wieder der alte.
    /// </summary>
    [Fact]
    public async Task ChosenArticle_LearnsTheReceiptText_TheLastChoiceWins()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        await AddArticleAsync(db, "MILCH 1,5% 1L", "MUSTERLADEN", food);
        await AddArticleAsync(db, "Frische Vollmilch", "MUSTERLADEN", food);
        int original, chosen;
        await using (var uow = db.Factory.Create())
        {
            var articles = await uow.Receipts.GetArticlesAsync();
            (original, chosen) = (articles.Single(a => a.Name == "MILCH 1,5% 1L").Id, articles.Single(a => a.Name == "Frische Vollmilch").Id);
        }
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        Assert.Equal(original, proposal.Items[0].ArticleId);

        async Task SaveWithMilkAsAsync(int articleId, string name)
        {
            var items = proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, food)).ToList();
            items[0] = items[0] with { ArticleId = articleId, ArticleName = name };
            await service.SaveAsync(Input(proposal, await PendingTargetAsync(db)) with { Items = items }, Photo);
        }

        await SaveWithMilkAsAsync(chosen, "Frische Vollmilch");

        var next = await service.PrepareAsync(Photo);
        Assert.Equal((ArticleMatch.Existing, chosen), (next.Items[0].Match, next.Items[0].ArticleId));

        await SaveWithMilkAsAsync(original, "MILCH 1,5% 1L");

        Assert.Equal(original, (await service.PrepareAsync(Photo)).Items[0].ArticleId);
        await using var check = db.Factory.Create();
        Assert.Empty((await check.Receipts.FindArticleAsync(chosen))!.Aliases);
    }

    /// <summary>
    /// „Bananen“ auf dem Bon, bekannt ist „Banane“ beim selben Händler: kein Treffer, aber ein Vorschlag. Übernimmt der Nutzer
    /// ihn, erkennt der nächste Bon den Artikel direkt.
    /// </summary>
    [Fact]
    public async Task Prepare_OffersASimilarArticleOfTheMerchant_AndAcceptingItTeachesTheReceiptText()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (food, _) = await CategoriesAsync(db);
        await AddArticleAsync(db, "Banane", "MUSTERLADEN", food);
        await AddArticleAsync(db, "Bananen", "ANDERER MARKT", food);
        var service = Service(db);

        var proposal = await service.PrepareAsync(Photo);

        var bananas = proposal.Items[2];
        Assert.Null(bananas.ArticleId);
        Assert.Equal(("Banane", (int?)food, "BANANE"), (bananas.Similar!.Name, bananas.Similar.CategoryId, bananas.Similar.ReceiptText));
        Assert.Null(proposal.Items[1].Similar); // Zahnpasta: nichts Ähnliches

        var items = proposal.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, food)).ToList();
        items[2] = items[2] with { ArticleId = bananas.Similar.ArticleId, ArticleName = "Banane" };
        await service.SaveAsync(Input(proposal, await PendingTargetAsync(db)) with { Items = items }, Photo);

        var next = (await service.PrepareAsync(Photo)).Items[2];
        Assert.Equal((ArticleMatch.Existing, bananas.Similar.ArticleId, (SimilarArticleSuggestion?)null), (next.Match, next.ArticleId, next.Similar));
    }

    [Fact]
    public async Task Update_NewNameForAKnownArticle_RenamesIt_OnAllRowsAndReceipts()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, _, _) = await SaveLinkedAsync(db);
        var stored = (await service.LoadAsync(saved.ReceiptId)).Proposal;
        var items = stored.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        var milk = items[0].ArticleId;
        items[0] = items[0] with { ArticleName = "Frische Vollmilch" };
        items.Add(new ReceiptItemInput("Milch 1,5%", 0m, milk, "Milch 1,5%", items[0].CategoryId)); // zweite Zeile, alter Name

        var result = await service.UpdateAsync(saved.ReceiptId, new ReceiptInput("Musterladen", Day, 6.52m, items, new ReceiptTarget.KeepLink()));

        Assert.Empty(result.RemovedArticles ?? []);
        await using var uow = db.Factory.Create();
        var article = (await uow.Receipts.FindArticleAsync(milk!.Value))!;
        Assert.Equal("Frische Vollmilch", article.Name);
        Assert.Equal(["Frische Vollmilch", "Frische Vollmilch"],
            (await uow.Receipts.FindAsync(saved.ReceiptId))!.Items.Where(i => i.ArticleId == milk).Select(i => i.Article!.Name));
        Assert.Equal(ArticleMatch.Existing, (await service.PrepareAsync(Photo)).Items[0].Match); // Bontext erkennt ihn weiter
    }

    [Fact]
    public async Task Update_NameOfAnotherArticle_AssignsThePositionToIt_AndRemovesTheNowUnusedOne()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, _, _) = await SaveLinkedAsync(db);
        var stored = (await service.LoadAsync(saved.ReceiptId)).Proposal;
        var items = stored.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        var bananas = items[2].ArticleId;
        items[0] = items[0] with { ArticleName = "bananen" };

        var result = await service.UpdateAsync(saved.ReceiptId, new ReceiptInput("Musterladen", Day, 6.52m, items, new ReceiptTarget.KeepLink()));

        Assert.Equal(["Milch 1,5%"], result.RemovedArticles);
        await using var uow = db.Factory.Create();
        Assert.Equal(bananas, (await uow.Receipts.FindAsync(saved.ReceiptId))!.Items.First().ArticleId);
        Assert.Equal(["Bananen", "Zahnpasta"], (await uow.Receipts.GetArticlesAsync()).Select(a => a.Name).Order());
    }

    [Fact]
    public async Task Update_ReplacesItems_AndSplitsTheLinkedTransactionAgain()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, food, drugstore) = await SaveLinkedAsync(db);
        var stored = (await service.LoadAsync(saved.ReceiptId)).Proposal;
        var items = stored.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        items[2] = items[2] with { Amount = 1.48m };
        items.Add(new ReceiptItemInput("Seife", 1.00m, null, "Seife", drugstore));

        await service.UpdateAsync(saved.ReceiptId, new ReceiptInput("Musterladen", Day, 6.52m, items, new ReceiptTarget.KeepLink()));

        Assert.Equal([(-1.09m, (int?)food), (-2.95m, drugstore), (-1.48m, food), (-1.00m, drugstore)], await SplitsAsync(db, saved.TransactionId!.Value));
        Assert.Equal(4, (await service.GetForTransactionAsync(saved.TransactionId.Value))!.ItemCount);
    }

    [Fact]
    public async Task DeletingTheTransaction_DeletesItsReceipt_AndArticlesNoLongerOnAnyReceipt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, saved, _, _) = await SaveLinkedAsync(db);
        var (_, kept, _, _) = await SaveLinkedAsync(db, Day.AddDays(3)); // gleiche Artikel auf einem zweiten Bon
        var keptReceipt = (await service.LoadAsync(kept.ReceiptId)).Proposal;

        await new TransactionService(db.Factory).DeleteAsync(saved.TransactionId!.Value);

        await Assert.ThrowsAsync<DomainException>(() => service.LoadAsync(saved.ReceiptId));
        Assert.Empty(await service.GetUnlinkedAsync());
        await using (var uow = db.Factory.Create())
        {
            Assert.Equal(3, (await uow.Receipts.GetArticlesAsync()).Count); // stehen noch auf dem zweiten Bon
        }

        await new TransactionService(db.Factory).DeleteAsync(kept.TransactionId!.Value);

        await using var check = db.Factory.Create();
        Assert.Empty(await check.Receipts.GetArticlesAsync());
        Assert.Equal(3, keptReceipt.Items.Count);
    }

    [Fact]
    public async Task UnlinkedReceipt_IsListed_MustGetATransactionWhenEdited_AndCanBeDeleted()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, linked, _, _) = await SaveLinkedAsync(db);
        var unlinked = await AddUnlinkedReceiptAsync(db, "Tide Matjes");

        var listed = Assert.Single(await service.GetUnlinkedAsync());
        Assert.Equal(new ReceiptSummary(unlinked, "Musterladen", Day, 2.19m, 1), listed);

        var stored = (await service.LoadAsync(unlinked)).Proposal;
        var items = stored.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateAsync(unlinked, new ReceiptInput("Musterladen", Day, 2.19m, items, new ReceiptTarget.KeepLink())));
        await Assert.ThrowsAsync<DomainException>(() => service.DeleteUnlinkedAsync(linked.ReceiptId)); // nur mit der Buchung

        Assert.Equal(["Tide Matjes"], await service.DeleteUnlinkedAsync(unlinked));

        Assert.Empty(await service.GetUnlinkedAsync());
        Assert.NotNull(await service.GetForTransactionAsync(linked.TransactionId!.Value));
    }

    [Fact]
    public async Task ChangedArticleCategory_RecalculatesOtherReceiptsOnlyWhenAsked()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (_, first, food, drugstore) = await SaveLinkedAsync(db);
        var (service, second, _, _) = await SaveLinkedAsync(db, Day.AddDays(2));
        var stored = (await service.LoadAsync(second.ReceiptId)).Proposal;
        var items = stored.Items.Select(i => new ReceiptItemInput(i.Draft.Text, i.Draft.Amount, i.ArticleId, i.ArticleName, i.CategoryId)).ToList();
        var milk = items[0].ArticleId!.Value;
        items[0] = items[0] with { CategoryId = drugstore };
        var input = new ReceiptInput("Musterladen", Day, 6.52m, items, new ReceiptTarget.KeepLink());

        Assert.Equal(1, await service.CountOtherLinkedAsync([milk], second.ReceiptId));
        await service.UpdateAsync(second.ReceiptId, input);
        Assert.Equal([(-1.09m, (int?)food), (-2.95m, drugstore), (-2.48m, food)], await SplitsAsync(db, first.TransactionId!.Value));

        // Jetzt auch die Bananen zur Drogerie, diesmal mit Neuaufteilung: Die andere Buchung übernimmt alle aktuellen
        // Artikelkategorien, auch die vorher ohne Neuaufteilung geänderte der Milch.
        await service.UpdateAsync(second.ReceiptId, input with { Items = [.. items.Take(2), items[2] with { CategoryId = drugstore }] },
            recalculateOtherReceipts: true);
        Assert.Equal([(-1.09m, (int?)drugstore), (-2.95m, drugstore), (-2.48m, drugstore)], await SplitsAsync(db, first.TransactionId.Value));
        Assert.Equal([(-1.09m, (int?)drugstore), (-2.95m, drugstore), (-2.48m, drugstore)], await SplitsAsync(db, second.TransactionId!.Value));
    }

    [Fact]
    public async Task Search_FindsTransactionsByReceiptAndArticle()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (_, saved, _, _) = await SaveLinkedAsync(db);
        var account = (await new TransactionService(db.Factory).GetAsync(saved.TransactionId!.Value))!.Transaction.AccountId;
        var other = await BookAsync(db, account, Day, -9.99m, "Tankstelle");
        var transactions = new TransactionService(db.Factory);

        async Task<IReadOnlyList<int>> Find(string text) =>
            (await transactions.QueryAsync(new TransactionFilter { SearchText = text })).Items.Select(i => i.Id).ToList();

        Assert.Equal([saved.TransactionId.Value], await Find("bon:ja"));
        Assert.Equal([other], await Find("bon:nein"));
        Assert.Equal([saved.TransactionId.Value], await Find("artikel:zahnpasta"));
        Assert.Equal([saved.TransactionId.Value], await Find("zahnpasta"));
    }

    [Fact]
    public async Task Files_AreRememberedOnSaveOrIgnore_AndWarnAboutDoubleImport()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = Service(db);
        byte[] other = [0xFF, 0xD8, 0xFF, 0x09];
        Assert.Empty(await service.GetKnownFileHashesAsync());
        Assert.False((await service.PrepareAsync(Photo)).IsAlreadyImported);

        await service.SaveAsync(Input(await service.PrepareAsync(Photo), await PendingTargetAsync(db)), Photo);
        await service.IgnoreFileAsync(other);
        await service.IgnoreFileAsync(other);

        Assert.Equal(new[] { ReceiptFileHash.Of(Photo), ReceiptFileHash.Of(other) }.Order(), (await service.GetKnownFileHashesAsync()).Order());
        Assert.True((await service.PrepareAsync(Photo)).IsAlreadyImported);
        Assert.False((await service.PrepareAsync(other)).IsAlreadyImported);

        // Eine ignorierte Datei, die doch übernommen wird, gilt danach als übernommen.
        await service.SaveAsync(Input(await service.PrepareAsync(other), await PendingTargetAsync(db)), other);
        Assert.True((await service.PrepareAsync(other)).IsAlreadyImported);
        Assert.Equal(2, (await service.GetKnownFileHashesAsync()).Count);
    }

    [Fact]
    public async Task Save_RejectsEmptyReceiptMissingTransactionAndTransfers()
    {
        await using var db = await TestDatabase.CreateAsync();
        var account = await db.CreateAccountAsync();
        var savings = await db.CreateAccountAsync("Tagesgeld");
        await new TransactionService(db.Factory).SaveTransferAsync(new TransferDraft(null, account, savings, Day, 6.52m, "Sparen"));
        var service = Service(db);
        var proposal = await service.PrepareAsync(Photo);
        var transferId = (await new TransactionService(db.Factory).QueryAsync(new TransactionFilter())).Items.First().Id;

        Assert.Empty(proposal.Candidates);
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Input(proposal, new ReceiptTarget.CreatePending(account)) with { Items = [] }, Photo));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Input(proposal, new ReceiptTarget.KeepLink()), Photo)); // ohne Buchung
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Input(proposal, new ReceiptTarget.LinkTransaction(9999)), Photo));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(Input(proposal, new ReceiptTarget.LinkTransaction(transferId)), Photo));
    }
}
