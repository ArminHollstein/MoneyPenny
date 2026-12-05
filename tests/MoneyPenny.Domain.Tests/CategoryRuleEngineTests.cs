using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class CategoryRuleEngineTests
{
    private const int Strom = 10;
    private const int Lebensmittel = 20;

    private static Transaction Booking(string counterparty, decimal amount = -50m, string purpose = "", int accountId = 1) =>
        Transaction.Create(accountId, new DateOnly(2026, 11, 2), amount, counterparty, purpose);

    private static CategoryRule Rule(int categoryId, int priority, params RuleCondition[] conditions) =>
        new() { Id = priority, CategoryId = categoryId, Priority = priority, Conditions = [.. conditions] };

    private static RuleCondition Text(RuleField field, RuleOperator op, string text) =>
        new() { Field = field, Operator = op, Text = text };

    [Fact]
    public void TryCategorize_AssignsCategoryOfMatchingRule()
    {
        var engine = new CategoryRuleEngine([Rule(Strom, 1, Text(RuleField.Counterparty, RuleOperator.Contains, "stadtwerke"))]);
        var t = Booking("Stadtwerke München GmbH");

        Assert.True(engine.TryCategorize(t));
        Assert.Equal(Strom, t.SingleCategoryId);
    }

    [Fact]
    public void FirstRuleByPriorityWins()
    {
        var engine = new CategoryRuleEngine(
        [
            Rule(Strom, 5, Text(RuleField.Counterparty, RuleOperator.Contains, "REWE")),
            Rule(Lebensmittel, 1, Text(RuleField.Counterparty, RuleOperator.StartsWith, "rewe")),
        ]);

        Assert.Equal(Lebensmittel, engine.FindMatchingRule(Booking("REWE Markt GmbH"))!.CategoryId);
    }

    [Fact]
    public void AllConditionsMustMatch()
    {
        var rule = Rule(Strom, 1,
            Text(RuleField.Counterparty, RuleOperator.Contains, "Stadtwerke"),
            new RuleCondition { Field = RuleField.Amount, Operator = RuleOperator.LessOrEqual, AmountFrom = -100m });

        Assert.False(CategoryRuleEngine.Matches(rule, Booking("Stadtwerke", -50m)));
        Assert.True(CategoryRuleEngine.Matches(rule, Booking("Stadtwerke", -120m)));
    }

    [Fact]
    public void RuleWithoutConditionsNeverMatches()
    {
        var engine = new CategoryRuleEngine([Rule(Strom, 1)]);

        Assert.Null(engine.FindMatchingRule(Booking("egal")));
    }

    [Fact]
    public void InactiveRulesAreIgnored()
    {
        var rule = Rule(Strom, 1, Text(RuleField.Counterparty, RuleOperator.Contains, "a"));
        rule.IsActive = false;

        Assert.Null(new CategoryRuleEngine([rule]).FindMatchingRule(Booking("abc")));
    }

    [Fact]
    public void AccountRestrictedRuleOnlyMatchesThatAccount()
    {
        var rule = Rule(Strom, 1, Text(RuleField.Counterparty, RuleOperator.Contains, "x"));
        rule.AccountId = 2;

        Assert.False(CategoryRuleEngine.Matches(rule, Booking("x", accountId: 1)));
        Assert.True(CategoryRuleEngine.Matches(rule, Booking("x", accountId: 2)));
    }

    [Theory]
    [InlineData(RuleOperator.Contains, "MIETE", true)]
    [InlineData(RuleOperator.Equals, "miete november", true)]
    [InlineData(RuleOperator.Equals, "Miete", false)]
    [InlineData(RuleOperator.StartsWith, "Miete", true)]
    [InlineData(RuleOperator.EndsWith, "November", true)]
    [InlineData(RuleOperator.Regex, @"^miete\s+\w+$", true)]
    [InlineData(RuleOperator.Regex, @"([", false)]
    public void TextOperators(RuleOperator op, string pattern, bool expected)
    {
        var condition = Text(RuleField.Purpose, op, pattern);

        Assert.Equal(expected, CategoryRuleEngine.Matches(condition, Booking("Vermieter", purpose: "Miete November")));
    }

    [Theory]
    [InlineData(RuleOperator.Equals, -50.0, null, true)]
    [InlineData(RuleOperator.GreaterOrEqual, -60.0, null, true)]
    [InlineData(RuleOperator.LessOrEqual, -60.0, null, false)]
    [InlineData(RuleOperator.Between, -40.0, -60.0, true)]
    [InlineData(RuleOperator.Between, 0.0, 100.0, false)]
    public void AmountOperators(RuleOperator op, double from, double? to, bool expected)
    {
        var condition = new RuleCondition
        {
            Field = RuleField.Amount,
            Operator = op,
            AmountFrom = (decimal)from,
            AmountTo = (decimal?)to,
        };

        Assert.Equal(expected, CategoryRuleEngine.Matches(condition, Booking("x", -50m)));
    }

    [Fact]
    public void TryCategorize_LeavesCategorizedSplitAndTransferBookingsAlone()
    {
        var engine = new CategoryRuleEngine([Rule(Strom, 1, Text(RuleField.Counterparty, RuleOperator.Contains, "x"))]);
        var categorized = Transaction.Create(1, new DateOnly(2026, 1, 1), -5m, "x", "", categoryId: Lebensmittel);
        var split = Booking("x", -10m);
        split.SetAmountAndSplits(-10m, [new SplitLine(-5m, null), new SplitLine(-5m, null)]);
        var transfer = Transaction.Create(1, new DateOnly(2026, 1, 1), -5m, "x", "", kind: TransactionKind.Transfer);

        Assert.False(engine.TryCategorize(categorized));
        Assert.False(engine.TryCategorize(split));
        Assert.False(engine.TryCategorize(transfer));
        Assert.Equal(Lebensmittel, categorized.SingleCategoryId);
    }

    [Theory]
    [InlineData(@"\d+", true)]
    [InlineData(@"(", false)]
    [InlineData("", false)]
    public void IsValidRegex(string pattern, bool expected) =>
        Assert.Equal(expected, CategoryRuleEngine.IsValidRegex(pattern));
}
