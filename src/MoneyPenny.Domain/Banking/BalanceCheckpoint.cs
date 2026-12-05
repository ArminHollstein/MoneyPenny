using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Banking;

public enum CheckpointSource
{
    Manual,
    Import,
}

/// <summary>Saldo laut Kontoauszug zum Ende eines Tages – Grundlage für den Saldenabgleich.</summary>
public class BalanceCheckpoint : Entity
{
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public DateOnly Date { get; set; }
    public decimal StatementBalance { get; set; }
    public CheckpointSource Source { get; set; }
    public string? Note { get; set; }

    /// <summary>Import, aus dessen Saldospalte der Abgleich stammt; wird beim Rückgängigmachen mit entfernt.</summary>
    public int? ImportBatchId { get; set; }
    public Importing.ImportBatch? ImportBatch { get; set; }
}
