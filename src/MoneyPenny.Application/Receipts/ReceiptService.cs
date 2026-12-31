using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Receipts;

/// <summary>
/// Vom gescannten Bon zur gespeicherten Aufteilung: erkennen, Artikel und Kategorien vorschlagen, passende Bankbuchung finden
/// (<see cref="PrepareAsync"/>); nach Bestätigung speichern und die Buchung aufteilen oder eine Vormerkung anlegen
/// (<see cref="SaveAsync"/>). Gespeicherte Bons lassen sich wieder öffnen und ändern (<see cref="UpdateAsync"/>). Ein Bon gehört
/// immer zu einer Buchung; Bons, die aus älteren Versionen ohne Buchung übrig sind, findet <see cref="GetUnlinkedAsync"/> –
/// sie werden verknüpft oder gelöscht (<see cref="DeleteUnlinkedAsync"/>).
/// </summary>
public sealed class ReceiptService(IUnitOfWorkFactory uowFactory, ReceiptRecognizer recognizer, IReceiptImagePreparer images)
{
    /// <summary>Die Bank bucht eine Kartenzahlung meist am selben oder an einem der nächsten Tage.</summary>
    public const int DaysBefore = 1, DaysAfter = 5;

    /// <summary>So weit vor dem Kaufdatum sucht der Dialog noch Buchungen beim selben Händler – gegen doppelt erfasste Einkäufe.</summary>
    public const int EarlierSameMerchantDays = 45;

    /// <summary>Rundungsspielraum zwischen Bonsumme und Bankbetrag.</summary>
    private const decimal AmountTolerance = 0.01m;

    public async Task<ReceiptProposal> PrepareAsync(byte[] content, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var draft = await recognizer.RecognizeAsync(content, await uow.Receipts.GetProfilesAsync(ct), ct);
        var merchantKey = CounterpartyKey.Normalize(draft.Merchant);

        var articles = await uow.Receipts.GetArticlesAsync(ct);
        var merchantCategory = await MerchantCategoryAsync(uow, draft, ct);
        var items = draft.Items.Select(i => WithSimilar(Propose(i, merchantKey, articles, merchantCategory), merchantKey, articles)).ToList();
        var candidates = draft is { Total: { } total, PurchaseDate: { } date }
            ? await FindCandidatesAsync(uow, draft.Merchant, total, date, ct)
            : [];
        var known = await uow.Receipts.FindFileAsync(ReceiptFileHash.Of(content), ct);
        return new ReceiptProposal(draft, merchantKey, items, candidates) { IsAlreadyImported = known is { IsIgnored: false } };
    }

    /// <param name="recalculateOtherReceipts">
    /// Hat sich die Kategorie eines vorhandenen Artikels geändert, auch die Aufteilung der übrigen verknüpften Buchungen mit
    /// diesem Artikel neu berechnen (vorher mit <see cref="CountOtherLinkedAsync"/> fragen).
    /// </param>
    public async Task<ReceiptSaveResult> SaveAsync(ReceiptInput input, byte[] content, bool recalculateOtherReceipts = false,
        CancellationToken ct = default)
    {
        EnsureItems(input);
        await using var uow = uowFactory.Create();
        var receipt = Receipt.Create(input.Merchant, input.PurchaseDate, input.Total);
        var changedArticles = await AddItemsAsync(uow, receipt, input, ct);
        var image = await images.PrepareAsync(content, ct);
        receipt.AddImage(image.Data, image.MediaType);

        var transaction = await ApplyTargetAsync(uow, input, receipt, ct);
        uow.Receipts.Add(receipt);
        await RememberFileAsync(uow, content, receipt, ct);
        if (recalculateOtherReceipts)
        {
            await ReceiptSplitting.ResplitLinkedAsync(uow, changedArticles, null, ct);
        }
        await uow.SaveChangesAsync(ct);
        if (transaction is not null && receipt.TransactionId is null)
        {
            // Erst nach dem Speichern hat eine neue Vormerkung ihre Id.
            receipt.TransactionId = transaction.Id;
            await uow.SaveChangesAsync(ct);
        }
        return new ReceiptSaveResult(receipt.Id, transaction?.Id);
    }

    /// <summary>
    /// Gespeicherten Bon ändern: Kopf und Positionen werden ersetzt, eine verknüpfte Buchung wird neu aufgeteilt. Die Verknüpfung
    /// bleibt, außer <see cref="ReceiptInput.Target"/> nennt eine andere Buchung (<see cref="ReceiptTarget.LinkTransaction"/>).
    /// Ein Bon ohne Buchung muss dabei eine bekommen.
    /// </summary>
    public async Task<ReceiptSaveResult> UpdateAsync(int receiptId, ReceiptInput input, bool recalculateOtherReceipts = false,
        CancellationToken ct = default)
    {
        EnsureItems(input);
        await using var uow = uowFactory.Create();
        var receipt = await uow.Receipts.FindAsync(receiptId, ct) ?? throw new DomainException("Der Kassenbon existiert nicht mehr.");
        receipt.Merchant = input.Merchant.Trim();
        receipt.PurchaseDate = input.PurchaseDate;
        receipt.Total = input.Total;
        var previousArticles = ArticleIdsOf(receipt);
        receipt.RemoveAllItems();
        var changedArticles = await AddItemsAsync(uow, receipt, input, ct);
        var removedPending = input.Target is ReceiptTarget.LinkTransaction link && link.TransactionId != receipt.TransactionId
                             && await RelinkAsync(uow, receipt, link.TransactionId, ct);
        if (receipt.TransactionId is null)
        {
            throw new DomainException("Dieser Kassenbon gehört zu keiner Buchung. Bitte die passende Buchung wählen – "
                                      + "oder den Bon auf der Artikelseite löschen, wenn er doppelt eingelesen ist.");
        }

        if (receipt.TransactionId is { } transactionId && await uow.Transactions.FindAsync(transactionId, ct) is { Kind: TransactionKind.Regular } transaction)
        {
            transaction.SetAmountAndSplits(transaction.Amount, ReceiptSplitting.Splits(receipt, transaction.Amount));
        }
        if (recalculateOtherReceipts)
        {
            await ReceiptSplitting.ResplitLinkedAsync(uow, changedArticles, receipt.Id, ct);
        }
        await uow.SaveChangesAsync(ct);
        var removedArticles = await UnusedArticles.RemoveAsync(uow, previousArticles.Except(ArticleIdsOf(receipt)).ToList(), ct);
        return new ReceiptSaveResult(receipt.Id, receipt.TransactionId, removedPending, removedArticles);
    }

    internal static HashSet<int> ArticleIdsOf(Receipt receipt) => receipt.Items.Select(i => i.ArticleId).OfType<int>().ToHashSet();

    /// <summary>
    /// Hängt den Bon an eine andere Buchung. Die bisherige behält ihre Aufteilung (wie beim Lösen) – war sie aber eine selbst
    /// angelegte Vormerkung, gab es sie nur für diesen Bon: Sie wird gelöscht, sonst zählte der Einkauf doppelt.
    /// </summary>
    private static async Task<bool> RelinkAsync(IUnitOfWork uow, Receipt receipt, int transactionId, CancellationToken ct)
    {
        var target = await uow.Transactions.FindAsync(transactionId, ct) ?? throw new DomainException("Die Buchung existiert nicht mehr.");
        await EnsureLinkableAsync(uow, target, ct);
        var previous = receipt.TransactionId is { } previousId ? await uow.Transactions.FindAsync(previousId, ct) : null;
        receipt.TransactionId = target.Id;
        if (previous is { IsPending: true, ImportHash: null })
        {
            uow.Transactions.Remove(previous);
            return true;
        }
        return false;
    }

    /// <summary>Passende Buchungen für Händler, Summe und Kaufdatum – neu gesucht, wenn im Dialog Datum oder Summe geändert werden.</summary>
    public async Task<IReadOnlyList<ReceiptTransactionCandidate>> FindCandidatesAsync(string merchant, decimal total, DateOnly date,
        CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await FindCandidatesAsync(uow, merchant, total, date, ct);
    }

    /// <summary>Datei aus dem Bon-Ordner, die kein Kassenbon ist: merken, damit sie nicht erneut angeboten wird.</summary>
    public async Task IgnoreFileAsync(byte[] content, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Receipts.FindFileAsync(ReceiptFileHash.Of(content), ct) is null)
        {
            uow.Receipts.AddFile(new ReceiptFile { Hash = ReceiptFileHash.Of(content), RecordedAt = DateTime.Now });
            await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>Anzahl und Gesamtgröße der Bon-Bilder – sie machen die Datenbank (und jedes Backup) größer.</summary>
    public async Task<(int Count, long Bytes)> GetImageStorageAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Receipts.GetImageStorageAsync(ct);
    }

    /// <summary>Hashes aller übernommenen oder ignorierten Dateien – für den überwachten Ordner.</summary>
    public async Task<IReadOnlySet<string>> GetKnownFileHashesAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Receipts.GetKnownFileHashesAsync(ct);
    }

    /// <summary>
    /// Merkt die Datei zum Bon. Wurde dieselbe Datei schon einmal übernommen, zeigt der Eintrag auf den neuen Bon; war sie
    /// ignoriert, gilt sie jetzt als übernommen.
    /// </summary>
    private static async Task RememberFileAsync(IUnitOfWork uow, byte[] content, Receipt receipt, CancellationToken ct)
    {
        var hash = ReceiptFileHash.Of(content);
        if (await uow.Receipts.FindFileAsync(hash, ct) is not { } file)
        {
            file = new ReceiptFile { Hash = hash, RecordedAt = DateTime.Now };
            uow.Receipts.AddFile(file);
        }
        file.Receipt = receipt;
    }

    /// <summary>
    /// Bons ohne Buchung, jüngster zuerst. Neue entstehen nicht mehr; übrig sind sie aus älteren Versionen, in denen ein Bon nur
    /// abgelegt, gelöst oder seine Buchung gelöscht werden konnte.
    /// </summary>
    public async Task<IReadOnlyList<ReceiptSummary>> GetUnlinkedAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetUnlinkedAsync(ct))
            .OrderByDescending(r => r.PurchaseDate).ThenByDescending(r => r.Id)
            .Select(r => new ReceiptSummary(r.Id, r.Merchant, r.PurchaseDate, r.Total, r.Items.Count))
            .ToList();
    }

    /// <summary>
    /// Löscht einen Bon ohne Buchung – etwa einen doppelt eingelesenen – samt Positionen und Bild; Artikel, die danach auf keinem
    /// Bon mehr stehen, ebenso. Die Datei bleibt bekannt und wird nicht wieder als neu angeboten. Einen Bon mit Buchung löscht
    /// nur das Löschen der Buchung. Liefert die Namen entfernter Artikel.
    /// </summary>
    public async Task<IReadOnlyList<string>> DeleteUnlinkedAsync(int receiptId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var receipt = await uow.Receipts.FindAsync(receiptId, ct) ?? throw new DomainException("Der Kassenbon existiert nicht mehr.");
        if (receipt.TransactionId is not null)
        {
            throw new DomainException("Dieser Kassenbon gehört zu einer Buchung und wird nur mit ihr gelöscht.");
        }
        var articles = ArticleIdsOf(receipt);
        uow.Receipts.Remove(receipt);
        await uow.SaveChangesAsync(ct);
        return await UnusedArticles.RemoveAsync(uow, articles, ct);
    }

    public async Task<ReceiptSummary?> GetForTransactionAsync(int transactionId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Receipts.FindByTransactionAsync(transactionId, ct) is { } receipt
            ? new ReceiptSummary(receipt.Id, receipt.Merchant, receipt.PurchaseDate, receipt.Total, receipt.Items.Count)
            : null;
    }

    /// <summary>
    /// Zu jeder Aufteilungszeile der Buchung (in ihrer Reihenfolge) die Bon-Position: Artikel bzw. Rabatttext, <c>null</c> für die
    /// Abweichungszeile. <c>null</c> insgesamt ohne Bon oder wenn die Aufteilung nicht je Position zum Bon passt.
    /// </summary>
    public async Task<IReadOnlyList<ReceiptSplitPosition?>?> GetSplitArticlesAsync(int transactionId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Receipts.FindByTransactionAsync(transactionId, ct) is not { } receipt
            || await uow.Transactions.FindAsync(transactionId, ct) is not { } transaction)
        {
            return null;
        }
        var items = receipt.Items.OrderBy(i => i.Position).ToList();
        var splits = transaction.Splits.OrderBy(s => s.Id).Select(s => new SplitLine(s.Amount, s.CategoryId, s.Note)).ToList();
        return ReceiptSplitBuilder.MatchPositions([.. items.Select(i => i.Amount)], splits, transaction.Amount) is { } positions
            ? [.. positions.Select(p => p is { } index ? PositionOf(items[index]) : null)]
            : null;
    }

    private static ReceiptSplitPosition PositionOf(ReceiptItem item) => item.Kind == ReceiptItemKind.Discount
        ? new ReceiptSplitPosition(item.Text, IsDiscount: true)
        : new ReceiptSplitPosition(item.Article?.Name ?? item.Text, IsDiscount: false);

    /// <summary>Gespeicherten Bon zum Bearbeiten: jede Position mit ihrem Artikel, das abgelegte Bild.</summary>
    public async Task<ReceiptEditData> LoadAsync(int receiptId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var receipt = await uow.Receipts.FindAsync(receiptId, ct) ?? throw new DomainException("Der Kassenbon existiert nicht mehr.");
        var image = (await uow.Receipts.GetImagesAsync(receiptId, ct)).FirstOrDefault();
        var items = receipt.Items.Select(Stored).ToList();
        var draft = new ReceiptDraft(receipt.Merchant, StoredLayout, receipt.PurchaseDate, receipt.Total, items.Select(i => i.Draft).ToList());
        return new ReceiptEditData(new ReceiptProposal(draft, CounterpartyKey.Normalize(receipt.Merchant), items, []),
            image is null ? null : new PreparedImage(image.Data, image.MediaType), receipt.TransactionId);
    }

    /// <summary>Gespeicherten Bon nur ansehen – etwa auf der Artikelseite: Positionen samt Artikel und das abgelegte Bild.</summary>
    public async Task<ReceiptView> GetViewAsync(int receiptId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var receipt = await uow.Receipts.FindAsync(receiptId, ct) ?? throw new DomainException("Der Kassenbon existiert nicht mehr.");
        var image = (await uow.Receipts.GetImagesAsync(receiptId, ct)).FirstOrDefault();
        var lines = receipt.Items.OrderBy(i => i.Position)
            .Select(i => new ReceiptViewLine(i.Text, i.ArticleId, i.Article?.Name ?? "", i.Quantity, i.Amount, i.Kind == ReceiptItemKind.Discount))
            .ToList();
        return new ReceiptView(receipt.Id, receipt.Merchant, receipt.PurchaseDate, receipt.Total, lines,
            image is null ? null : new PreparedImage(image.Data, image.MediaType), receipt.TransactionId);
    }

    private static ProposedItem Stored(ReceiptItem item) => item.Kind == ReceiptItemKind.Discount
        ? Discount(new DraftItem(item.Text, item.Amount, DraftItemKind.Discount))
        : new ProposedItem(new DraftItem(item.Text, item.Amount) { Quantity = item.Quantity, UnitPrice = item.UnitPrice },
            item.ArticleId, item.Article?.Name ?? item.Text, item.Article?.CategoryId, ArticleMatch.Existing);

    /// <summary>Rabatt: kein Artikel, keine eigene Kategorie – sie kommt beim Aufteilen von der Position darüber.</summary>
    private static ProposedItem Discount(DraftItem item) => new(item, null, "", null, ArticleMatch.None);

    /// <summary>Formatname eines gespeicherten Bons im Entwurf – er wird nicht neu erkannt.</summary>
    public const string StoredLayout = "Gespeichert";

    /// <summary>Wie viele weitere verknüpfte Bons diese Artikel enthalten – für die Frage, ob sie neu aufgeteilt werden sollen.</summary>
    public async Task<int> CountOtherLinkedAsync(IReadOnlyCollection<int> articleIds, int? exceptReceiptId, CancellationToken ct = default)
    {
        if (articleIds.Count == 0)
        {
            return 0;
        }
        await using var uow = uowFactory.Create();
        return (await uow.Receipts.GetLinkedWithArticlesAsync(articleIds, exceptReceiptId, ct)).Count;
    }

    private static void EnsureItems(ReceiptInput input)
    {
        if (input.Items.Count == 0)
        {
            throw new DomainException("Der Bon braucht mindestens eine Position.");
        }
    }

    /// <summary>Positionen mit ihren Artikeln anlegen; liefert die vorhandenen Artikel, deren Kategorie sich dabei geändert hat.</summary>
    private static async Task<IReadOnlyCollection<int>> AddItemsAsync(IUnitOfWork uow, Receipt receipt, ReceiptInput input, CancellationToken ct)
    {
        var articles = new ArticleResolver(uow, CounterpartyKey.Normalize(input.Merchant));
        foreach (var item in input.Items)
        {
            if (item.IsDiscount)
            {
                receipt.AddDiscount(item.Text, item.Amount);
                continue;
            }
            var article = await articles.ResolveAsync(item, ct);
            receipt.AddItem(item.Text, item.Amount, article, item.Quantity, item.UnitPrice);
        }
        return articles.ChangedArticleIds;
    }

    /// <summary>Neuer Artikel: einen ähnlichen vorhandenen beim Händler vorschlagen (<see cref="ArticleSimilarity"/>).</summary>
    private static ProposedItem WithSimilar(ProposedItem item, string merchantKey, IReadOnlyList<Article> articles) =>
        item.ArticleId is null && item.Draft.Kind != DraftItemKind.Discount
        && ArticleSimilarity.FindSimilar(ArticleKey.Normalize(item.Draft.Text), merchantKey, articles) is { } similar
            ? item with { Similar = new(similar.Article.Id, similar.Article.Name, similar.Article.CategoryId, similar.MatchedKey) }
            : item;

    /// <summary>
    /// Vorhandener Artikel: zuerst dieser Händler, dann händlerübergreifend. Neu: Kategorie desselben Texts bei einem anderen
    /// Händler, sonst die übliche Kategorie beim Händler, sonst keine.
    /// </summary>
    private static ProposedItem Propose(DraftItem item, string merchantKey, IReadOnlyList<Article> articles, int? merchantCategory)
    {
        if (item.Kind == DraftItemKind.Discount)
        {
            return Discount(item);
        }
        var key = ArticleKey.Normalize(item.Text);
        var sameKey = articles.Where(a => a.HasKey(key)).ToList();
        var known = Article.FindByKey(sameKey, key, merchantKey) ?? Article.FindByKey(sameKey, key, null);
        if (known is not null)
        {
            return new ProposedItem(item, known.Id, known.Name, known.CategoryId, ArticleMatch.Existing);
        }
        if (sameKey.FirstOrDefault(a => a.CategoryId is not null) is { } elsewhere)
        {
            return new ProposedItem(item, null, item.Text, elsewhere.CategoryId, ArticleMatch.SameTextOtherMerchant);
        }
        return merchantCategory is { } category
            ? new ProposedItem(item, null, item.Text, category, ArticleMatch.MerchantHistory)
            : new ProposedItem(item, null, item.Text, null, ArticleMatch.None);
    }

    /// <summary>Kategorie, die der Kategorie-Vorschlag einer Ausgabe bei diesem Händler geben würde.</summary>
    private static async Task<int?> MerchantCategoryAsync(IUnitOfWork uow, ReceiptDraft draft, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(draft.Merchant))
        {
            return null;
        }
        var suggester = CategorySuggester.FromHistory(await uow.Transactions.GetCategorizedBookingsAsync(ct));
        var facts = new BookingFacts(draft.PurchaseDate ?? DateOnly.FromDateTime(DateTime.Today), -(draft.Total ?? 1m), draft.Merchant,
            null, "", null);
        return suggester.Suggest(facts)?.CategoryId;
    }

    /// <summary>
    /// Erst die Buchungen im üblichen Zeitraum um den Kauf (gleicher Händler zuerst), dahinter gebuchte Zahlungen beim selben
    /// Händler bis <see cref="EarlierSameMerchantDays"/> Tage davor (<see cref="ReceiptTransactionCandidate.IsEarlier"/>).
    /// </summary>
    private static async Task<IReadOnlyList<ReceiptTransactionCandidate>> FindCandidatesAsync(IUnitOfWork uow, string merchant,
        decimal total, DateOnly date, CancellationToken ct)
    {
        var from = date.AddDays(-DaysBefore);
        var transactions = await uow.Transactions.GetReceiptCandidatesAsync(-total - AmountTolerance, -total + AmountTolerance,
            date.AddDays(-EarlierSameMerchantDays), date.AddDays(DaysAfter), ct);
        var all = transactions
            .Select(t => new ReceiptTransactionCandidate(t.Id, t.AccountId, t.Account?.Name ?? "", t.BookingDate, t.Amount, t.Counterparty,
                t.IsPending, CounterpartyKey.Matches(merchant, t.Counterparty)) { IsEarlier = t.BookingDate < from })
            .ToList();
        var near = all.Where(c => !c.IsEarlier)
            .OrderByDescending(c => c.SameMerchant)
            .ThenBy(c => Math.Abs(c.BookingDate.DayNumber - date.DayNumber))
            .ThenBy(c => c.TransactionId);
        var earlier = all.Where(c => c is { IsEarlier: true, SameMerchant: true, IsPending: false })
            .OrderByDescending(c => c.BookingDate)
            .ThenBy(c => c.TransactionId);
        return [.. near, .. earlier];
    }

    private static async Task<Transaction> ApplyTargetAsync(IUnitOfWork uow, ReceiptInput input, Receipt receipt, CancellationToken ct)
    {
        switch (input.Target)
        {
            case ReceiptTarget.LinkTransaction link:
                var transaction = await uow.Transactions.FindAsync(link.TransactionId, ct)
                                  ?? throw new DomainException("Die Buchung existiert nicht mehr.");
                await EnsureLinkableAsync(uow, transaction, ct);
                transaction.SetAmountAndSplits(transaction.Amount, ReceiptSplitting.Splits(receipt, transaction.Amount));
                receipt.TransactionId = transaction.Id;
                return transaction;

            case ReceiptTarget.CreatePending pending:
                _ = await uow.Accounts.FindAsync(pending.AccountId, ct) ?? throw new DomainException("Bitte ein Konto auswählen.");
                var created = Transaction.Create(pending.AccountId, input.PurchaseDate, -input.Total, input.Merchant.Trim(), "Kassenbon");
                created.SetAmountAndSplits(created.Amount, ReceiptSplitting.Splits(receipt, created.Amount));
                created.MarkPending();
                uow.Transactions.Add(created);
                return created;

            default:
                throw new DomainException("Ein Kassenbon braucht eine Buchung: bitte die passende Buchung wählen oder eine Vormerkung anlegen.");
        }
    }

    private static async Task EnsureLinkableAsync(IUnitOfWork uow, Transaction transaction, CancellationToken ct)
    {
        if (transaction.Kind != TransactionKind.Regular)
        {
            throw new DomainException("Umbuchungen und Wertpapierbuchungen lassen sich nicht nach einem Bon aufteilen.");
        }
        if (await uow.Receipts.IsTransactionLinkedAsync(transaction.Id, ct))
        {
            throw new DomainException("Zu dieser Buchung gehört schon ein Kassenbon.");
        }
    }

    /// <summary>
    /// Findet, benennt um oder legt Artikel an. Die bestätigte Kategorie gilt für den Artikel – die Kategorie einer Position ist
    /// immer die ihres Artikels.
    /// <list type="bullet">
    /// <item>Bekannter Artikel mit neuem Namen: Er wird umbenannt (auf allen Bons). Heißt schon ein anderer Artikel beim Händler
    /// so, gehört die Position stattdessen zu ihm.</item>
    /// <item>Neue Position: Ein Artikel beim Händler mit diesem Namen oder Bontext wird wiederverwendet; sonst entsteht ein neuer.
    /// Sein Erkennungsschlüssel kommt aus dem Bontext, nicht aus dem lesbaren Namen – sonst erkennt ihn der nächste Bon nicht.
    /// Positionen desselben Bons mit gleichem Bontext teilen sich einen neuen Artikel.</item>
    /// </list>
    /// </summary>
    private sealed class ArticleResolver(IUnitOfWork uow, string merchantKey)
    {
        private readonly Dictionary<string, Article> _created = [];
        private readonly HashSet<int> _changed = [];
        private readonly HashSet<int> _renamed = [];
        private List<Article>? _atMerchant;
        private List<Article>? _all;

        public IReadOnlyCollection<int> ChangedArticleIds => _changed;

        public async Task<Article> ResolveAsync(ReceiptItemInput item, CancellationToken ct)
        {
            if (item.ArticleId is { } id)
            {
                var known = await uow.Receipts.FindArticleAsync(id, ct) ?? throw new DomainException("Ein Artikel existiert nicht mehr.");
                var chosen = await RenameOrReassignAsync(known, item.ArticleName, ct);
                await LearnAsync(chosen, item.Text, ct);
                return Confirm(chosen, item.CategoryId);
            }

            var name = string.IsNullOrWhiteSpace(item.ArticleName) ? item.Text : item.ArticleName;
            var receiptText = string.IsNullOrWhiteSpace(item.Text) ? name : item.Text;
            var textKey = ArticleKey.Normalize(receiptText);
            if (_created.TryGetValue(textKey, out var shared))
            {
                return shared;
            }
            var existing = await FindByNameAsync(name, ct) ?? Article.FindByKey(await AllAsync(ct), textKey, Merchant);
            if (existing is not null)
            {
                return Confirm(existing, item.CategoryId);
            }
            var article = Article.Create(receiptText, merchantKey, item.CategoryId);
            article.Rename(name);
            uow.Receipts.AddArticle(article);
            _created[textKey] = article;
            (await AtMerchantAsync(ct)).Add(article);
            (await AllAsync(ct)).Add(article);
            return article;
        }

        /// <summary>
        /// Der Nutzer hat der Position diesen Artikel gegeben: Ihr Bontext wird gelernt, damit der nächste Bon ihn erkennt. Ein
        /// anderer Artikel, der denselben Text gelernt hatte, vergisst ihn – die letzte Wahl gilt.
        /// </summary>
        private async Task LearnAsync(Article article, string receiptText, CancellationToken ct)
        {
            var key = ArticleKey.Normalize(receiptText);
            if (key.Length == 0)
            {
                return;
            }
            foreach (var other in (await AllAsync(ct)).Where(a => !ReferenceEquals(a, article)))
            {
                other.ForgetAlias(key, Merchant);
            }
            article.LearnReceiptText(receiptText, Merchant);
        }

        /// <summary>
        /// Neuer Name für einen bekannten Artikel. Nur einmal je Bon: Eine weitere Zeile desselben Artikels mit dem alten Namen
        /// benennt ihn nicht zurück.
        /// </summary>
        private async Task<Article> RenameOrReassignAsync(Article article, string name, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim() == article.Name || _renamed.Contains(article.Id))
            {
                return article;
            }
            if (await FindByNameAsync(name, ct) is { } other && other.Id != article.Id)
            {
                return other;
            }
            article.Rename(name);
            _renamed.Add(article.Id);
            return article;
        }

        /// <summary>Artikel beim Händler, der so heißt oder dessen Bontext so lautet.</summary>
        private async Task<Article?> FindByNameAsync(string name, CancellationToken ct)
        {
            var atMerchant = await AtMerchantAsync(ct);
            var key = ArticleKey.Normalize(name);
            return atMerchant.FirstOrDefault(a => a.Name.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase))
                   ?? Article.FindByKey(await AllAsync(ct), key, Merchant);
        }

        private async Task<List<Article>> AtMerchantAsync(CancellationToken ct) =>
            _atMerchant ??= (await AllAsync(ct)).Where(a => a.MerchantKey == Merchant).ToList();

        private async Task<List<Article>> AllAsync(CancellationToken ct) =>
            _all ??= await uow.Receipts.GetArticlesAsync(ct);

        private string? Merchant => NullIfEmpty(merchantKey);

        private Article Confirm(Article article, int? categoryId)
        {
            if (article.CategoryId != categoryId)
            {
                article.CategoryId = categoryId;
                _changed.Add(article.Id);
            }
            return article;
        }

        /// <summary>Wie <see cref="Article.Create"/>: ein leerer Händler bedeutet händlerübergreifend.</summary>
        private static string? NullIfEmpty(string key) => string.IsNullOrWhiteSpace(key) ? null : key;
    }
}
