using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Banking;

public class Bank : Entity
{
    public string Name { get; set; } = "";
    public string? Bic { get; set; }
    public string? Color { get; set; }

    public List<Account> Accounts { get; set; } = [];
}
