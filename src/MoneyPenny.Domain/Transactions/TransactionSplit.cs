using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Transactions;

public class TransactionSplit : Entity
{
    public int TransactionId { get; set; }
    public decimal Amount { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string? Note { get; set; }
}

public readonly record struct SplitLine(decimal Amount, int? CategoryId, string? Note = null);
