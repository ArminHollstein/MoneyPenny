using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Counterparties;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Abstractions;

public interface IBankRepository
{
    Task<List<Bank>> GetAllAsync(CancellationToken ct = default);
    Task<Bank?> FindAsync(int id, CancellationToken ct = default);
    Task<bool> IsInUseAsync(int id, CancellationToken ct = default);
    void Add(Bank bank);
    void Remove(Bank bank);
}

public interface IAccountRepository
{
    Task<List<Account>> GetAllAsync(bool includeArchived, CancellationToken ct = default);
    Task<Account?> FindAsync(int id, CancellationToken ct = default);
    Task<bool> HasTransactionsAsync(int id, CancellationToken ct = default);
    Task<bool> IsSettlementAccountAsync(int id, CancellationToken ct = default);
    Task<List<BalanceEntry>> GetBalanceEntriesAsync(int accountId, CancellationToken ct = default);

    /// <summary>
    /// Summe aller Buchungen ab dem jeweiligen Anfangsdatum je Konto, einschließlich Vormerkungen (sie sind bezahlt, nur von
    /// der Bank noch nicht verarbeitet).
    /// </summary>
    Task<Dictionary<int, decimal>> GetBalanceSumsAsync(CancellationToken ct = default);

    /// <summary>Summe der Vormerkungen je Konto (ab dem Anfangsdatum) – im Saldo enthalten, zur Information getrennt.</summary>
    Task<Dictionary<int, decimal>> GetPendingSumsAsync(CancellationToken ct = default);

    /// <summary>Datum der jüngsten importierten Buchung je Konto – zeigt, ab wann der nächste Export nötig ist.</summary>
    Task<Dictionary<int, DateOnly>> GetLastImportedBookingDatesAsync(CancellationToken ct = default);

    /// <summary>Alle Buchungen in Saldo-Form, nach Konto gruppiert (für Verlaufsauswertungen).</summary>
    Task<Dictionary<int, List<BalanceEntry>>> GetAllBalanceEntriesAsync(CancellationToken ct = default);
    void Add(Account account);
    void Remove(Account account);
}

public interface IBalanceCheckpointRepository
{
    Task<List<BalanceCheckpoint>> GetForAccountAsync(int accountId, CancellationToken ct = default);
    Task<Dictionary<int, BalanceCheckpoint>> GetLatestPerAccountAsync(CancellationToken ct = default);
    Task<BalanceCheckpoint?> FindAsync(int id, CancellationToken ct = default);
    void Add(BalanceCheckpoint checkpoint);
    void Remove(BalanceCheckpoint checkpoint);
}

public interface ITransactionRepository
{
    /// <summary>Lädt Buchungen inkl. Konto, Splits und Tags; Filter auf Datenbankebene sind optional.</summary>
    Task<List<Transaction>> QueryAsync(int? accountId, DateRange range, CancellationToken ct = default);
    /// <summary>Jüngste Buchungen ohne die archivierter Konten.</summary>
    Task<List<Transaction>> GetRecentAsync(int count, CancellationToken ct = default);
    Task<List<Transaction>> GetUncategorizedRegularAsync(CancellationToken ct = default);

    /// <summary>Teilbeträge regulärer Buchungen im Zeitraum ohne die archivierter Konten.</summary>
    Task<List<CashflowItem>> GetCashflowItemsAsync(DateRange range, CancellationToken ct = default);

    /// <summary>Teilbeträge regulärer Buchungen im Zeitraum – ohne Umbuchungen, Wertpapierhandel und archivierte Konten.</summary>
    Task<List<ReportEntry>> GetReportEntriesAsync(DateRange range, CancellationToken ct = default);

    /// <summary>Wie <see cref="GetReportEntriesAsync"/>, aber auch aus archivierten Konten – für Rückblicke wie das Steuerjahr.</summary>
    Task<List<ReportEntry>> GetReportEntriesIncludingArchivedAsync(DateRange range, CancellationToken ct = default);

    /// <summary>Tag-Namen je Buchungs-Id für alle getaggten Buchungen im Zeitraum.</summary>
    Task<Dictionary<int, IReadOnlyList<string>>> GetTagsByTransactionAsync(DateRange range, CancellationToken ct = default);

    /// <summary>Umbuchungen und Wertpapierhandel im Zeitraum ohne die archivierter Konten – das, was <see cref="GetReportEntriesAsync"/> auslässt.</summary>
    Task<List<ExcludedBooking>> GetExcludedBookingsAsync(DateRange range, CancellationToken ct = default);
    Task<DateOnly?> GetFirstBookingDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default);

    /// <summary>Erste Buchung, die als Einnahme oder Ausgabe zählt – ohne Umbuchungen und Wertpapierbuchungen.</summary>
    Task<DateOnly?> GetFirstIncomeOrExpenseDateAsync(IReadOnlySet<int>? accountIds = null, CancellationToken ct = default);

    /// <summary>Buchungen eines Kontos, die weder Teil einer Umbuchung noch mit einer Depot-Transaktion verknüpft sind.</summary>
    Task<List<CashBookingCandidate>> GetUnlinkedCashBookingsAsync(int accountId, DateRange range, CancellationToken ct = default);

    /// <summary>Von Depot-Transaktionen angelegte Buchungen eines Kontos, zu denen noch keine Zeile aus einem Kontoauszug gehört.</summary>
    Task<List<CashBookingCandidate>> GetUnimportedDepotBookingsAsync(int accountId, DateRange range, CancellationToken ct = default);

    /// <summary>Verknüpfte Umbuchungsseiten des Kontos ohne Bankdaten (von Hand angelegt oder als Gegenbuchung) im Zeitraum.</summary>
    Task<List<CashBookingCandidate>> GetUnimportedTransferSidesAsync(int accountId, DateRange range, CancellationToken ct = default);
    Task<Transaction?> FindAsync(int id, CancellationToken ct = default);
    Task<List<Transaction>> GetManyAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default);
    Task<Transfer?> FindTransferByTransactionAsync(int transactionId, CancellationToken ct = default);

    /// <summary>Alle Buchungen eines Kontos in der für die Dublettenprüfung nötigen Form.</summary>
    Task<List<ExistingBooking>> GetExistingBookingsAsync(int accountId, CancellationToken ct = default);

    /// <summary>
    /// Reguläre Buchungen (auch Vormerkungen) mit Betrag im Bereich und Datum im Zeitraum, die noch keinen Kassenbon haben –
    /// Kandidaten zum Verknüpfen eines Bons. Mit Konto.
    /// </summary>
    Task<List<Transaction>> GetReceiptCandidatesAsync(decimal minAmount, decimal maxAmount, DateOnly from, DateOnly to,
        CancellationToken ct = default);

    /// <summary>Vormerkungen des Kontos, in die eine importierte Bankbuchung aufgehen kann.</summary>
    Task<List<PendingCandidate>> GetPendingCandidatesAsync(int accountId, CancellationToken ct = default);

    /// <summary>Alle regulären Buchungen als Ganzes – Grundlage für die Erkennung auffälliger Buchungen nach dem Import.</summary>
    Task<List<BookingFact>> GetBookingFactsAsync(CancellationToken ct = default);

    /// <summary>
    /// Lernbasis der Kategorie-Vorschläge: reguläre, nicht aufgeteilte, kategorisierte Buchungen aller Konten (auch
    /// archivierter) – nur die Felder, die ein Vorschlag braucht.
    /// </summary>
    Task<List<CategorizedBooking>> GetCategorizedBookingsAsync(CancellationToken ct = default);

    /// <summary>Empfänger, Verwendungszweck und Notizen aller Buchungen (Wortschatz für Korrekturvorschläge).</summary>
    Task<List<string>> GetAllTextsAsync(CancellationToken ct = default);

    /// <summary>Alle Gegenseiten, die häufigsten zuerst (Vorschläge für <c>e:</c> in der Suche).</summary>
    Task<List<string>> GetCounterpartiesByFrequencyAsync(CancellationToken ct = default);

    /// <summary>Buchungen anderer Konten im Zeitraum, die noch nicht Teil einer Umbuchung sind.</summary>
    Task<List<TransferCandidate>> GetUnlinkedTransferCandidatesAsync(int excludeAccountId, DateRange range, CancellationToken ct = default);
    void Add(Transaction transaction);
    void Remove(Transaction transaction);
    void AddTransfer(Transfer transfer);
    void RemoveTransfer(Transfer transfer);
}

public interface ICategoryRepository
{
    Task<List<Category>> GetAllAsync(CancellationToken ct = default);
    Task<Category?> FindAsync(int id, CancellationToken ct = default);
    Task<CategoryUsage> GetUsageAsync(IReadOnlyCollection<int> categoryIds, CancellationToken ct = default);

    /// <summary>Ids aller Kategorien, auf die direkt etwas verweist: Buchungsanteile, Regeln, Budgets, Artikel, Daueraufträge.</summary>
    Task<HashSet<int>> GetReferencedIdsAsync(CancellationToken ct = default);

    /// <summary>Hängt Buchungsanteile und Regeln an eine andere Kategorie um (oder entfernt die Kategorie bei <c>null</c>).</summary>
    Task ReassignAsync(IReadOnlyCollection<int> fromIds, int? toId, CancellationToken ct = default);
    void Add(Category category);
    void Remove(Category category);
}

public readonly record struct CategoryUsage(int Splits, int Rules, int Budgets, int Articles = 0)
{
    public bool IsUsed => Splits + Rules + Budgets + Articles > 0;
}

/// <summary>
/// Ein Kauf eines Artikels: Position eines Bons mit Datum und Händler. <see cref="Amount"/> ist der bezahlte Betrag, ein Rabatt
/// direkt darunter (<see cref="Discount"/>, negativ) schon abgezogen; <see cref="UnitPrice"/> bleibt der reguläre Preis.
/// </summary>
public sealed record ArticlePurchase(int ArticleId, int ReceiptId, DateOnly Date, string Merchant, decimal Amount, decimal? Quantity,
    decimal UnitPrice, decimal Discount = 0, decimal ReceiptTotal = 0);

public interface IRuleRepository
{
    Task<List<CategoryRule>> GetAllAsync(CancellationToken ct = default);
    Task<CategoryRule?> FindAsync(int id, CancellationToken ct = default);
    void Add(CategoryRule rule);
    void Remove(CategoryRule rule);
}

public interface ICounterpartyLinkRepository
{
    Task<CounterpartyLink?> FindAsync(string key, CancellationToken ct = default);
    void Add(CounterpartyLink link);
    void Remove(CounterpartyLink link);
}

/// <param name="PendingBooked">Davon Vormerkungen, die dieser Import gebucht hat – „Rückgängig“ macht sie wieder zu Vormerkungen.</param>
public sealed record ImportBatchSummary(int Id, string FileName, DateTime ImportedAt, int AccountId, string AccountName, int RowCount,
    int RemainingTransactions, int PendingBooked = 0);

/// <summary>Kassenbons und ihre Artikel. Bilder werden nur auf Anfrage geladen (<see cref="GetImagesAsync"/>).</summary>
public interface IReceiptRepository
{
    /// <summary>Bon mit Positionen und deren Artikeln, ohne Bilder.</summary>
    Task<Receipt?> FindAsync(int id, CancellationToken ct = default);

    Task<List<ReceiptImage>> GetImagesAsync(int receiptId, CancellationToken ct = default);
    Task<List<Article>> GetArticlesAsync(CancellationToken ct = default);
    Task<Article?> FindArticleAsync(int id, CancellationToken ct = default);

    /// <summary>Artikel mit diesem Schlüssel beim Händler (<c>null</c> = händlerübergreifend).</summary>
    Task<Article?> FindArticleByKeyAsync(string key, string? merchantKey, CancellationToken ct = default);

    /// <summary>Der mit der Buchung verknüpfte Bon samt Positionen und Artikeln, ohne Bilder.</summary>
    Task<Receipt?> FindByTransactionAsync(int transactionId, CancellationToken ct = default);

    /// <summary>Mit einer Buchung verknüpfte Bons (außer <paramref name="exceptReceiptId"/>), die einen dieser Artikel enthalten.</summary>
    Task<List<Receipt>> GetLinkedWithArticlesAsync(IReadOnlyCollection<int> articleIds, int? exceptReceiptId, CancellationToken ct = default);
    Task<bool> IsTransactionLinkedAsync(int transactionId, CancellationToken ct = default);

    /// <summary>Bons ohne Buchung samt Positionen (ohne Artikel und Bilder).</summary>
    Task<List<Receipt>> GetUnlinkedAsync(CancellationToken ct = default);

    /// <summary>Alle Bonpositionen mit Artikel, samt Kaufdatum und Händler – Grundlage für Artikelübersicht und Preisverlauf.</summary>
    Task<List<ArticlePurchase>> GetPurchasesAsync(int? articleId = null, CancellationToken ct = default);

    /// <summary>Positionen eines Artikels zum Ändern (Zusammenführen).</summary>
    Task<List<ReceiptItem>> GetItemsOfArticleAsync(int articleId, CancellationToken ct = default);

    /// <summary>Die Artikel unter <paramref name="articleIds"/>, die auf keinem Bon mehr stehen.</summary>
    Task<List<Article>> GetUnusedArticlesAsync(IReadOnlyCollection<int> articleIds, CancellationToken ct = default);

    void RemoveArticle(Article article);

    /// <summary>Paare ähnlicher Artikel, die der Nutzer als „nicht doppelt“ markiert hat.</summary>
    Task<List<DismissedArticlePair>> GetDismissedArticlePairsAsync(CancellationToken ct = default);

    void AddDismissedArticlePair(DismissedArticlePair pair);

    /// <summary>Hashes aller übernommenen oder ignorierten Bon-Dateien.</summary>
    Task<HashSet<string>> GetKnownFileHashesAsync(CancellationToken ct = default);

    Task<ReceiptFile?> FindFileAsync(string hash, CancellationToken ct = default);

    /// <summary>Anzahl und Gesamtgröße der abgelegten Bon-Bilder.</summary>
    Task<(int Count, long Bytes)> GetImageStorageAsync(CancellationToken ct = default);
    void AddFile(ReceiptFile file);

    /// <summary>Je Buchung mit verknüpftem Bon dessen Artikelnamen und Bontexte – für die Suche.</summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetArticlesByTransactionAsync(CancellationToken ct = default);
    void Add(Receipt receipt);
    void Remove(Receipt receipt);
    void AddArticle(Article article);

    /// <summary>In der App angelegte Händlerformate, nach Namen sortiert (die mitgelieferten stehen im Code).</summary>
    Task<List<ReceiptProfile>> GetProfilesAsync(CancellationToken ct = default);

    Task<ReceiptProfile?> FindProfileAsync(int id, CancellationToken ct = default);
    void AddProfile(ReceiptProfile profile);
    void RemoveProfile(ReceiptProfile profile);
}

public interface IImportRepository
{
    Task<List<ImportProfile>> GetProfilesAsync(CancellationToken ct = default);
    Task<ImportProfile?> FindProfileAsync(int id, CancellationToken ct = default);
    void AddProfile(ImportProfile profile);
    void RemoveProfile(ImportProfile profile);

    Task<List<ImportBatchSummary>> GetBatchesAsync(CancellationToken ct = default);
    Task<ImportBatch?> FindBatchAsync(int id, CancellationToken ct = default);

    /// <summary>Hat ein späterer Import desselben Kontos dessen Anfangssaldo geändert?</summary>
    Task<bool> HasLaterOpeningChangeAsync(ImportBatch batch, CancellationToken ct = default);
    Task<List<Transaction>> GetBatchTransactionsAsync(int batchId, CancellationToken ct = default);
    Task<List<BalanceCheckpoint>> GetBatchCheckpointsAsync(int batchId, CancellationToken ct = default);
    void AddBatch(ImportBatch batch);
    void RemoveBatch(ImportBatch batch);

    /// <summary>Alter Stand einer vom Import gebuchten Vormerkung, für „Import rückgängig“.</summary>
    void AddPendingRestorePoint(PendingRestorePoint point);

    /// <summary>Je Buchungs-Id der Stand vor dem Import, für alle Vormerkungen, die dieser Import gebucht hat.</summary>
    Task<Dictionary<int, PendingSnapshot>> GetPendingRestorePointsAsync(int batchId, CancellationToken ct = default);

    Task<List<TextReplacement>> GetReplacementsAsync(CancellationToken ct = default);
    void AddReplacement(TextReplacement replacement);
}

public interface IInvestmentRepository
{
    Task<List<Depot>> GetDepotsAsync(bool includeArchived, CancellationToken ct = default);
    Task<Depot?> FindDepotAsync(int id, CancellationToken ct = default);
    Task<bool> DepotHasTransactionsAsync(int depotId, CancellationToken ct = default);
    void AddDepot(Depot depot);
    void RemoveDepot(Depot depot);

    Task<List<Security>> GetSecuritiesAsync(CancellationToken ct = default);
    Task<Security?> FindSecurityAsync(int id, CancellationToken ct = default);
    Task<Security?> FindSecurityByIsinAsync(string isin, CancellationToken ct = default);
    Task<bool> SecurityInUseAsync(int securityId, CancellationToken ct = default);
    void AddSecurity(Security security);
    void RemoveSecurity(Security security);

    /// <summary>Transaktionen inkl. Wertpapier; ohne Depot-Filter alle.</summary>
    Task<List<SecurityTransaction>> GetTransactionsAsync(int? depotId = null, CancellationToken ct = default);
    Task<SecurityTransaction?> FindTransactionAsync(int id, CancellationToken ct = default);
    Task<SecurityTransaction?> FindByCashTransactionAsync(int cashTransactionId, CancellationToken ct = default);
    void AddTransaction(SecurityTransaction transaction);
    void RemoveTransaction(SecurityTransaction transaction);

    /// <summary>Jeweils letzter bekannter Kurs bis einschließlich <paramref name="asOf"/> je Wertpapier.</summary>
    Task<Dictionary<int, SecurityPrice>> GetLatestPricesAsync(DateOnly asOf, CancellationToken ct = default);
    Task<List<SecurityPrice>> GetPricesAsync(int securityId, CancellationToken ct = default);
    Task<List<SecurityPrice>> GetAllPricesAsync(CancellationToken ct = default);
    Task<SecurityPrice?> FindPriceAsync(int id, CancellationToken ct = default);
    Task<SecurityPrice?> FindPriceAsync(int securityId, DateOnly date, PriceSource source, CancellationToken ct = default);
    void AddPrice(SecurityPrice price);
    void RemovePrice(SecurityPrice price);

    Task<List<SavingsPlan>> GetSavingsPlansAsync(int? depotId = null, CancellationToken ct = default);
    Task<SavingsPlan?> FindSavingsPlanAsync(int id, CancellationToken ct = default);
    void AddSavingsPlan(SavingsPlan plan);
    void RemoveSavingsPlan(SavingsPlan plan);
    Task<List<SavingsPlanSkip>> GetSavingsPlanSkipsAsync(int depotId, CancellationToken ct = default);
    void AddSavingsPlanSkip(SavingsPlanSkip skip);
    void RemoveSavingsPlanSkip(SavingsPlanSkip skip);

    Task<List<TaxExemptionOrder>> GetExemptionOrdersAsync(int year, CancellationToken ct = default);
    void AddExemptionOrder(TaxExemptionOrder order);
}

public interface IBudgetRepository
{
    /// <summary>Alle Budgets inkl. Kategorie.</summary>
    Task<List<Budget>> GetAllAsync(CancellationToken ct = default);
    Task<Budget?> FindAsync(int id, CancellationToken ct = default);
    void Add(Budget budget);
    void Remove(Budget budget);
}

public interface ITagRepository
{
    Task<List<Tag>> GetAllAsync(CancellationToken ct = default);
    Task<List<Tag>> GetOrCreateAsync(IEnumerable<string> names, CancellationToken ct = default);
}
