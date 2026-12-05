namespace MoneyPenny.Domain.Banking;

public enum AccountType
{
    Checking,
    Savings,
    FixedDeposit,
    SavingsBook,
    CreditCard,
    Cash,
    Wallet,
    Loan,
    BuildingSavings,

    /// <summary>VL-Sparen (vermögenswirksame Leistungen): Sparvertrag mit Laufzeit und Sperrfrist.</summary>
    CapitalFormingSavings,
}

public static class AccountTypeExtensions
{
    /// <summary>Verbindlichkeiten werden im Nettovermögen abgezogen und separat ausgewiesen.</summary>
    public static bool IsLiability(this AccountType type) => type == AccountType.Loan;

    public static bool HasInterest(this AccountType type) => type is
        AccountType.Savings or AccountType.FixedDeposit or AccountType.SavingsBook
        or AccountType.Loan or AccountType.BuildingSavings or AccountType.CapitalFormingSavings;

    public static bool HasMaturity(this AccountType type) => type is
        AccountType.FixedDeposit or AccountType.Loan or AccountType.BuildingSavings or AccountType.CapitalFormingSavings;

    public static bool RequiresBank(this AccountType type) => type is not (AccountType.Cash or AccountType.Wallet);

    /// <summary>Anlagekonto: Geld, das hierhin umgebucht wird, gilt als angelegt (Anlagequote).</summary>
    public static bool IsSavings(this AccountType type) => type is
        AccountType.Savings or AccountType.FixedDeposit or AccountType.SavingsBook
        or AccountType.BuildingSavings or AccountType.CapitalFormingSavings;
}
