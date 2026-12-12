using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Rules;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Deutsche Bezeichnungen und Symbole für Domain-Enums.</summary>
public static class DisplayNames
{
    public static string Of(AccountType type) => type switch
    {
        AccountType.Checking => "Girokonto",
        AccountType.Savings => "Tagesgeld",
        AccountType.FixedDeposit => "Festgeld",
        AccountType.SavingsBook => "Sparkonto",
        AccountType.CreditCard => "Kreditkarte",
        AccountType.Cash => "Bargeld",
        AccountType.Wallet => "Online-Wallet",
        AccountType.Loan => "Kredit / Darlehen",
        AccountType.BuildingSavings => "Bausparvertrag",
        AccountType.CapitalFormingSavings => "VL-Sparen",
        AccountType.DirectInsurance => "Direktversicherung",
        AccountType.Riester => "Riester-Vertrag",
        AccountType.EndowmentInsurance => "Kapitallebensversicherung",
        _ => type.ToString(),
    };

    public static string PluralOf(AccountType type) => type switch
    {
        AccountType.Checking => "Girokonten",
        AccountType.Savings => "Tagesgeld",
        AccountType.FixedDeposit => "Festgeld",
        AccountType.SavingsBook => "Sparkonten",
        AccountType.CreditCard => "Kreditkarten",
        AccountType.Cash => "Bargeld",
        AccountType.Wallet => "Online-Wallets",
        AccountType.Loan => "Kredite & Darlehen",
        AccountType.BuildingSavings => "Bausparverträge",
        AccountType.CapitalFormingSavings => "VL-Sparverträge",
        AccountType.DirectInsurance => "Direktversicherungen",
        AccountType.Riester => "Riester-Verträge",
        AccountType.EndowmentInsurance => "Kapitallebensversicherungen",
        _ => type.ToString(),
    };

    public static SymbolRegular IconOf(AccountType type) => type switch
    {
        AccountType.Checking => SymbolRegular.BuildingBank24,
        AccountType.Savings => SymbolRegular.Savings24,
        AccountType.FixedDeposit => SymbolRegular.LockClosed24,
        AccountType.SavingsBook => SymbolRegular.BookOpen24,
        AccountType.CreditCard => SymbolRegular.Payment24,
        AccountType.Cash => SymbolRegular.Money24,
        AccountType.Wallet => SymbolRegular.Wallet24,
        AccountType.Loan => SymbolRegular.ArrowTrendingDown24,
        AccountType.BuildingSavings => SymbolRegular.Home24,
        AccountType.CapitalFormingSavings => SymbolRegular.Briefcase24,
        AccountType.DirectInsurance or AccountType.Riester or AccountType.EndowmentInsurance => SymbolRegular.ShieldCheckmark24,
        _ => SymbolRegular.Wallet24,
    };

    public static string Of(SecurityTransactionType type) => type switch
    {
        SecurityTransactionType.Buy => "Kauf",
        SecurityTransactionType.Sell => "Verkauf",
        SecurityTransactionType.Dividend => "Dividende / Ausschüttung",
        SecurityTransactionType.Fee => "Gebühr",
        SecurityTransactionType.Tax => "Steuer / Erstattung",
        SecurityTransactionType.AdvanceLumpSum => "Vorabpauschale",
        SecurityTransactionType.Split => "Split",
        SecurityTransactionType.DeliveryIn => "Einlieferung",
        SecurityTransactionType.DeliveryOut => "Auslieferung",
        _ => type.ToString(),
    };

    public static string Of(SecurityType type) => type switch
    {
        SecurityType.Stock => "Aktie",
        SecurityType.Etf => "ETF",
        SecurityType.Fund => "Fonds",
        SecurityType.Bond => "Anleihe",
        SecurityType.Etc => "ETC",
        SecurityType.PreciousMetal => "Edelmetall",
        _ => type.ToString(),
    };

    public static string Of(Metal metal) => metal switch
    {
        Metal.Gold => "Gold",
        Metal.Silver => "Silber",
        _ => metal.ToString(),
    };

    /// <summary>Gruppenüberschrift in der Positionsliste.</summary>
    public static string Plural(SecurityType type) => type switch
    {
        SecurityType.Stock => "Aktien",
        SecurityType.Etf => "ETFs",
        SecurityType.Fund => "Fonds",
        SecurityType.Bond => "Anleihen",
        SecurityType.Etc => "ETCs",
        SecurityType.PreciousMetal => "Edelmetalle",
        _ => type.ToString(),
    };

    public static string Of(AssetClass assetClass) => assetClass switch
    {
        AssetClass.Equities => "Aktien",
        AssetClass.Bonds => "Anleihen",
        AssetClass.RealEstate => "Immobilien",
        AssetClass.Commodities => "Rohstoffe",
        AssetClass.MoneyMarket => "Geldmarkt",
        AssetClass.Mixed => "Gemischt",
        _ => assetClass.ToString(),
    };

    public static string Of(DistributionPolicy policy) => policy switch
    {
        DistributionPolicy.Distributing => "ausschüttend",
        DistributionPolicy.Accumulating => "thesaurierend",
        _ => "–",
    };

    public static string Of(RecurrenceInterval interval) => interval switch
    {
        RecurrenceInterval.Weekly => "wöchentlich",
        RecurrenceInterval.Monthly => "monatlich",
        RecurrenceInterval.Quarterly => "vierteljährlich",
        RecurrenceInterval.HalfYearly => "halbjährlich",
        RecurrenceInterval.Yearly => "jährlich",
        _ => interval.ToString(),
    };

    public static string Of(TimeGranularity granularity) => granularity switch
    {
        TimeGranularity.Day => "Tag",
        TimeGranularity.Week => "Woche",
        TimeGranularity.Month => "Monat",
        TimeGranularity.Quarter => "Quartal",
        TimeGranularity.HalfYear => "Halbjahr",
        TimeGranularity.Year => "Jahr",
        _ => granularity.ToString(),
    };

    public static IReadOnlyList<Option<T>> OptionsOf<T>(Func<T, string> label, params T[] exclude) where T : struct, Enum =>
        Enum.GetValues<T>().Where(v => !exclude.Contains(v)).Select(v => new Option<T>(v, label(v))).ToList();

    public static string Of(CategoryDirection direction) => direction == CategoryDirection.Income ? "Einnahmen" : "Ausgaben";

    public static string Of(RuleField field) => field switch
    {
        RuleField.Counterparty => "Empfänger/Auftraggeber",
        RuleField.Purpose => "Verwendungszweck",
        RuleField.BookingText => "Buchungstext",
        RuleField.CounterpartyIban => "IBAN Gegenseite",
        RuleField.Amount => "Betrag",
        _ => field.ToString(),
    };

    public static string Of(RuleOperator op) => op switch
    {
        RuleOperator.Contains => "enthält",
        RuleOperator.Equals => "ist gleich",
        RuleOperator.StartsWith => "beginnt mit",
        RuleOperator.EndsWith => "endet mit",
        RuleOperator.Regex => "passt zu Regex",
        RuleOperator.GreaterOrEqual => "mindestens",
        RuleOperator.LessOrEqual => "höchstens",
        RuleOperator.Between => "zwischen",
        _ => op.ToString(),
    };

    public static string Describe(RuleCondition c)
    {
        var field = Of(c.Field);
        if (c.Field != RuleField.Amount)
        {
            return $"{field} {Of(c.Operator)} „{c.Text}“";
        }
        return c.Operator == RuleOperator.Between
            ? $"{field} zwischen {MoneyFormat.Format(c.AmountFrom ?? 0)} und {MoneyFormat.Format(c.AmountTo ?? 0)}"
            : $"{field} {Of(c.Operator)} {MoneyFormat.Format(c.AmountFrom ?? 0)}";
    }
}
