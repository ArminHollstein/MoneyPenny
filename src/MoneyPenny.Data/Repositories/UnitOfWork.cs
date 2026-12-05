using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;

namespace MoneyPenny.Data.Repositories;

internal sealed class UnitOfWork(MoneyPennyDbContext db) : IUnitOfWork
{
    public IBankRepository Banks { get; } = new BankRepository(db);
    public IAccountRepository Accounts { get; } = new AccountRepository(db);
    public IBalanceCheckpointRepository Checkpoints { get; } = new BalanceCheckpointRepository(db);
    public ITransactionRepository Transactions { get; } = new TransactionRepository(db);
    public ICategoryRepository Categories { get; } = new CategoryRepository(db);
    public IRuleRepository Rules { get; } = new RuleRepository(db);
    public ICounterpartyLinkRepository CounterpartyLinks { get; } = new CounterpartyLinkRepository(db);
    public ITagRepository Tags { get; } = new TagRepository(db);
    public IImportRepository Imports { get; } = new ImportRepository(db);
    public IInvestmentRepository Investments { get; } = new InvestmentRepository(db);
    public IBudgetRepository Budgets { get; } = new BudgetRepository(db);
    public IReceiptRepository Receipts { get; } = new ReceiptRepository(db);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public ValueTask DisposeAsync() => db.DisposeAsync();
}

internal sealed class UnitOfWorkFactory(DatabaseSession session) : IUnitOfWorkFactory
{
    public IUnitOfWork Create() => new UnitOfWork(session.CreateContext());
}
