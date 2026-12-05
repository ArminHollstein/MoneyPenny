using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Rules;

public enum RuleField
{
    Counterparty,
    Purpose,
    BookingText,
    CounterpartyIban,
    Amount,
}

public enum RuleOperator
{
    Contains,
    Equals,
    StartsWith,
    EndsWith,
    Regex,
    GreaterOrEqual,
    LessOrEqual,
    Between,
}

public static class RuleOperatorExtensions
{
    public static bool IsNumeric(this RuleOperator op) =>
        op is RuleOperator.GreaterOrEqual or RuleOperator.LessOrEqual or RuleOperator.Between;

    public static bool AppliesTo(this RuleOperator op, RuleField field) =>
        field == RuleField.Amount
            ? op is RuleOperator.Equals || op.IsNumeric()
            : !op.IsNumeric();
}

/// <summary>Ordnet Buchungen automatisch einer Kategorie zu, wenn alle Bedingungen zutreffen.</summary>
public class CategoryRule : Entity
{
    public string Name { get; set; } = "";

    /// <summary>Kleinere Werte werden zuerst geprüft.</summary>
    public int Priority { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    /// <summary>Optional: Regel gilt nur für dieses Konto.</summary>
    public int? AccountId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<RuleCondition> Conditions { get; set; } = [];
}

public class RuleCondition : Entity
{
    public int CategoryRuleId { get; set; }
    public RuleField Field { get; set; }
    public RuleOperator Operator { get; set; }
    public string? Text { get; set; }

    /// <summary>Vorzeichenbehafteter Betrag (Ausgaben negativ); bei <see cref="RuleOperator.Between"/> die Untergrenze.</summary>
    public decimal? AmountFrom { get; set; }
    public decimal? AmountTo { get; set; }
}
