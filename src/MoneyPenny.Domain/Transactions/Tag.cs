using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Transactions;

public class Tag : Entity
{
    public string Name { get; set; } = "";
    public string? Color { get; set; }

    public List<Transaction> Transactions { get; set; } = [];
}
