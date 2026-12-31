using Microsoft.EntityFrameworkCore;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Counterparties;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Persistence;

public class MoneyPennyDbContext(DbContextOptions<MoneyPennyDbContext> options) : DbContext(options)
{
    public DbSet<Bank> Banks => Set<Bank>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<BalanceCheckpoint> BalanceCheckpoints => Set<BalanceCheckpoint>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<TransactionSplit> TransactionSplits => Set<TransactionSplit>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();
    public DbSet<RuleCondition> RuleConditions => Set<RuleCondition>();
    public DbSet<CounterpartyLink> CounterpartyLinks => Set<CounterpartyLink>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<RecurringTransaction> RecurringTransactions => Set<RecurringTransaction>();
    public DbSet<ImportProfile> ImportProfiles => Set<ImportProfile>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<PendingRestorePoint> PendingRestorePoints => Set<PendingRestorePoint>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptItem> ReceiptItems => Set<ReceiptItem>();
    public DbSet<ReceiptImage> ReceiptImages => Set<ReceiptImage>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<ArticleAlias> ArticleAliases => Set<ArticleAlias>();
    public DbSet<DismissedArticlePair> DismissedArticlePairs => Set<DismissedArticlePair>();
    public DbSet<ReceiptFile> ReceiptFiles => Set<ReceiptFile>();
    public DbSet<ReceiptProfile> ReceiptProfiles => Set<ReceiptProfile>();
    public DbSet<TextReplacement> TextReplacements => Set<TextReplacement>();
    public DbSet<Depot> Depots => Set<Depot>();
    public DbSet<Security> Securities => Set<Security>();
    public DbSet<SecurityTransaction> SecurityTransactions => Set<SecurityTransaction>();
    public DbSet<SecurityPrice> SecurityPrices => Set<SecurityPrice>();
    public DbSet<SavingsPlan> SavingsPlans => Set<SavingsPlan>();
    public DbSet<SavingsPlanSkip> SavingsPlanSkips => Set<SavingsPlanSkip>();
    public DbSet<TaxExemptionOrder> TaxExemptionOrders => Set<TaxExemptionOrder>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampChangedTransactions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampChangedTransactions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Setzt <see cref="Transaction.ModifiedAt"/> an einer Stelle für alle Wege, die eine Buchung ändern – auch wenn nur ihre
    /// Teilbeträge geändert wurden (Kategorisieren ersetzt die Splits, die Buchung selbst bleibt unverändert).
    /// </summary>
    private void StampChangedTransactions()
    {
        var now = DateTime.Now;
        var changedSplitParents = ChangeTracker.Entries<TransactionSplit>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity.TransactionId)
            .ToHashSet();
        foreach (var entry in ChangeTracker.Entries<Transaction>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified
                || (entry.State == EntityState.Unchanged && changedSplitParents.Contains(entry.Entity.Id)))
            {
                entry.Entity.ModifiedAt = now;
            }
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveConversion<CentsConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MoneyPennyDbContext).Assembly);
    }
}
