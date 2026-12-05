namespace MoneyPenny.Application.Abstractions;

/// <summary>Ein kurzlebiger Arbeitskontext: alle Repositories teilen sich eine Datenbanksitzung.</summary>
public interface IUnitOfWork : IAsyncDisposable
{
    IBankRepository Banks { get; }
    IAccountRepository Accounts { get; }
    IBalanceCheckpointRepository Checkpoints { get; }
    ITransactionRepository Transactions { get; }
    ICategoryRepository Categories { get; }
    IRuleRepository Rules { get; }
    ICounterpartyLinkRepository CounterpartyLinks { get; }
    ITagRepository Tags { get; }
    IImportRepository Imports { get; }
    IInvestmentRepository Investments { get; }
    IBudgetRepository Budgets { get; }
    IReceiptRepository Receipts { get; }

    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IUnitOfWorkFactory
{
    IUnitOfWork Create();
}
