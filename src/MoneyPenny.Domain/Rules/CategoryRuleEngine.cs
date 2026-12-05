using System.Text.RegularExpressions;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Rules;

/// <summary>Wertet Kategorisierungsregeln aus: Die erste aktive, vollständig zutreffende Regel (nach Priorität) gewinnt.</summary>
public sealed class CategoryRuleEngine
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    private readonly IReadOnlyList<CategoryRule> _rules;

    public CategoryRuleEngine(IEnumerable<CategoryRule> rules)
    {
        _rules = rules.Where(r => r.IsActive && r.Conditions.Count > 0)
            .OrderBy(r => r.Priority).ThenBy(r => r.Id)
            .ToList();
    }

    public CategoryRule? FindMatchingRule(Transaction transaction) =>
        _rules.FirstOrDefault(rule => Matches(rule, transaction));

    /// <summary>
    /// Kategorisiert eine reguläre, nicht aufgeteilte und noch unkategorisierte Buchung.
    /// Gibt <c>true</c> zurück, wenn eine Kategorie gesetzt wurde.
    /// </summary>
    public bool TryCategorize(Transaction transaction)
    {
        if (!CanBeCategorized(transaction))
        {
            return false;
        }

        var rule = FindMatchingRule(transaction);
        if (rule is null)
        {
            return false;
        }

        transaction.AssignCategory(rule.CategoryId);
        return true;
    }

    /// <summary>Regeln kategorisieren nur reguläre, nicht aufgeteilte Buchungen, die noch keine Kategorie haben.</summary>
    public static bool CanBeCategorized(Transaction transaction) =>
        transaction is { Kind: TransactionKind.Regular, IsSplit: false, IsCategorized: false };

    public static bool Matches(CategoryRule rule, Transaction transaction) =>
        (rule.AccountId is null || rule.AccountId == transaction.AccountId)
        && rule.Conditions.Count > 0
        && rule.Conditions.All(c => Matches(c, transaction));

    public static bool Matches(RuleCondition condition, Transaction transaction) => condition.Field == RuleField.Amount
        ? MatchesAmount(condition, transaction.Amount)
        : MatchesText(condition, TextOf(condition.Field, transaction));

    public static bool IsValidRegex(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }
        try
        {
            _ = new Regex(pattern, RegexOptions.None, RegexTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string TextOf(RuleField field, Transaction t) => field switch
    {
        RuleField.Counterparty => t.Counterparty,
        RuleField.Purpose => t.Purpose,
        RuleField.BookingText => t.BookingText ?? "",
        RuleField.CounterpartyIban => t.CounterpartyIban ?? "",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    private static bool MatchesText(RuleCondition condition, string value)
    {
        var pattern = condition.Text;
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        const StringComparison ignoreCase = StringComparison.CurrentCultureIgnoreCase;
        return condition.Operator switch
        {
            RuleOperator.Contains => value.Contains(pattern, ignoreCase),
            RuleOperator.Equals => value.Trim().Equals(pattern.Trim(), ignoreCase),
            RuleOperator.StartsWith => value.TrimStart().StartsWith(pattern, ignoreCase),
            RuleOperator.EndsWith => value.TrimEnd().EndsWith(pattern, ignoreCase),
            RuleOperator.Regex => MatchesRegex(pattern, value),
            _ => false,
        };
    }

    private static bool MatchesRegex(string pattern, string value)
    {
        try
        {
            return Regex.IsMatch(value, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static bool MatchesAmount(RuleCondition condition, decimal amount) => condition.Operator switch
    {
        RuleOperator.Equals => condition.AmountFrom == amount,
        RuleOperator.GreaterOrEqual => condition.AmountFrom is { } min && amount >= min,
        RuleOperator.LessOrEqual => condition.AmountFrom is { } max && amount <= max,
        RuleOperator.Between => condition is { AmountFrom: { } from, AmountTo: { } to }
                                && amount >= Math.Min(from, to) && amount <= Math.Max(from, to),
        _ => false,
    };
}
