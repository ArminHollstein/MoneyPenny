using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Investments;

public class Depot : Entity
{
    public string Name { get; set; } = "";
    public int? BankId { get; set; }
    public Bank? Bank { get; set; }
    public string? DepotNumber { get; set; }

    /// <summary>Konto, über das Käufe, Verkäufe, Dividenden und Gebühren abgerechnet werden.</summary>
    public int SettlementAccountId { get; set; }
    public Account? SettlementAccount { get; set; }
    public bool IsArchived { get; set; }
    public int SortOrder { get; set; }
}
