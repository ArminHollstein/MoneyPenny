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

    /// <summary>Direktversicherung (betriebliche Altersversorgung): Beiträge zahlt der Arbeitgeber aus dem Brutto.</summary>
    DirectInsurance,

    /// <summary>Riester-Vertrag: eigene Beiträge plus staatliche Zulagen, die nur im Vertragswert erscheinen.</summary>
    Riester,

    /// <summary>Kapitallebensversicherung; ihr Wert ist der Rückkaufswert.</summary>
    EndowmentInsurance,
}

public static class AccountTypeExtensions
{
    /// <summary>Verbindlichkeiten werden im Nettovermögen abgezogen und separat ausgewiesen.</summary>
    public static bool IsLiability(this AccountType type) => type == AccountType.Loan;

    public static bool HasInterest(this AccountType type) => type is
        AccountType.Savings or AccountType.FixedDeposit or AccountType.SavingsBook
        or AccountType.Loan or AccountType.BuildingSavings or AccountType.CapitalFormingSavings;

    /// <summary>Bei Altersvorsorge ist die Fälligkeit der Rentenbeginn bzw. das Vertragsende.</summary>
    public static bool HasMaturity(this AccountType type) => type is
        AccountType.FixedDeposit or AccountType.Loan or AccountType.BuildingSavings or AccountType.CapitalFormingSavings
        || type.IsPension();

    /// <summary>Altersvorsorge hat einen Anbieter (Versicherung), aber nicht unbedingt eine Bank – die Angabe ist freiwillig.</summary>
    public static bool RequiresBank(this AccountType type) => type is not (AccountType.Cash or AccountType.Wallet) && !type.IsPension();

    /// <summary>
    /// Altersvorsorge: Wert laut jährlicher Standmitteilung, bis zur Rente gebunden. Zählt zum Vermögen, wird aber getrennt
    /// ausgewiesen.
    /// </summary>
    public static bool IsPension(this AccountType type) => type is
        AccountType.DirectInsurance or AccountType.Riester or AccountType.EndowmentInsurance;

    /// <summary>Anlagekonto: Geld, das hierhin umgebucht wird, gilt als angelegt (Anlagequote).</summary>
    public static bool IsSavings(this AccountType type) => type is
        AccountType.Savings or AccountType.FixedDeposit or AccountType.SavingsBook
        or AccountType.BuildingSavings or AccountType.CapitalFormingSavings
        || type.IsPension();
}
