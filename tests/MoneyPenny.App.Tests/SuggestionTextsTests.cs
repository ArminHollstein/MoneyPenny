using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.Tests;

public class SuggestionTextsTests
{
    [Fact]
    public void Notice_names_category_path_and_counts()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Counterparty, 7, 8, "EDEKA");

        Assert.Equal("Vorschlag: Lebensmittel (7 von 8 Buchungen bei dieser Gegenseite)", SuggestionTexts.Notice(suggestion, "Lebensmittel"));
    }

    [Fact]
    public void Reason_via_intermediary_mentions_merchant()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Counterparty, 3, 3, "MUSTERSHOP", ViaIntermediary: true);

        Assert.Equal("3 von 3 Buchungen bei diesem Händler", SuggestionTexts.Reason(suggestion));
    }

    [Theory]
    [InlineData("VISA PAYPAL *MUSTERSHOP", "MUSTERSHOP")]
    [InlineData("PAYPAL *MUSTERSHOP 1234", "MUSTERSHOP")]
    [InlineData("KLARNA*MUSTER SHOP", "MUSTER SHOP")]
    public void Rule_template_via_intermediary_uses_only_the_merchant(string counterparty, string expected)
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Counterparty, 3, 3, "MUSTERSHOP", ViaIntermediary: true);

        var template = SuggestionTexts.RuleTemplateFor(suggestion, counterparty, null, -9.99m);

        Assert.Equal(RuleField.Counterparty, template.Field);
        Assert.Equal(expected, template.Counterparty);
        Assert.Equal(-1, template.AmountSign);
    }

    [Fact]
    public void Reason_for_iban_source_mentions_iban()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Iban, 2, 2, "DE89370400440532013000");

        Assert.Equal("2 von 2 Buchungen an diese IBAN", SuggestionTexts.Reason(suggestion));
    }

    [Fact]
    public void Rule_template_for_iban_source_uses_iban_condition()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Iban, 2, 2, "DE89370400440532013000");

        var template = SuggestionTexts.RuleTemplateFor(suggestion, "Muster Markt", " DE89370400440532013000 ");

        Assert.Equal(RuleField.CounterpartyIban, template.Field);
        Assert.Equal("DE89370400440532013000", template.Counterparty);
        Assert.Equal(3, template.CategoryId);
        Assert.Equal("Muster Markt", template.Name);
    }

    [Theory]
    [InlineData("EDEKA Berlin 4711", "EDEKA Berlin")]
    [InlineData("EDEKA", "EDEKA")]
    [InlineData("  REWE Markt 0815 Filiale  ", "REWE Markt")]
    [InlineData("1234 Sonderfall", "1234 Sonderfall")]
    public void Counterparty_rule_text_stops_before_first_number(string counterparty, string expected)
    {
        Assert.Equal(expected, SuggestionTexts.CounterpartyRuleText(counterparty));
    }

    [Fact]
    public void Rule_template_for_counterparty_source_uses_cleaned_counterparty_text()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Counterparty, 7, 8, "EDEKA");

        var template = SuggestionTexts.RuleTemplateFor(suggestion, "EDEKA Berlin 4711", "DE89370400440532013000");

        Assert.Equal(RuleField.Counterparty, template.Field);
        Assert.Equal("EDEKA Berlin", template.Counterparty);
    }

    [Theory]
    [InlineData(-12.5, -1)]
    [InlineData(12.5, 1)]
    [InlineData(0, 0)]
    public void Rule_template_carries_sign_of_the_amount(double amount, int expectedSign)
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Counterparty, 7, 8, "EDEKA");

        var template = SuggestionTexts.RuleTemplateFor(suggestion, "EDEKA Berlin 4711", null, (decimal)amount);

        Assert.Equal(expectedSign, template.AmountSign);
    }

    [Fact]
    public void Rule_template_without_amount_has_no_sign_condition()
    {
        var suggestion = new CategorySuggestion(3, SuggestionSource.Iban, 2, 2, "DE89370400440532013000");

        var template = SuggestionTexts.RuleTemplateFor(suggestion, "Muster Markt", "DE89370400440532013000");

        Assert.Equal(0, template.AmountSign);
        Assert.Equal(RuleField.CounterpartyIban, template.Field);
    }

    [Theory]
    [InlineData(-1, RuleOperator.LessOrEqual)]
    [InlineData(1, RuleOperator.GreaterOrEqual)]
    public void Rule_editor_conditions_from_template_add_amount_condition(int sign, RuleOperator expected)
    {
        var conditions = RuleEditorViewModel.ConditionsFor(new RuleTemplate("Muster", 3, "Muster Markt", AmountSign: sign)).ToList();

        Assert.Equal(2, conditions.Count);
        Assert.Equal(RuleField.Counterparty, conditions[0].SelectedField.Value);
        Assert.Equal("Muster Markt", conditions[0].Text);
        Assert.Equal(RuleField.Amount, conditions[1].SelectedField.Value);
        Assert.Equal(expected, conditions[1].SelectedOperator!.Value);
        Assert.Equal(0m, conditions[1].ToDraft().AmountFrom);
    }

    [Fact]
    public void Rule_editor_conditions_without_sign_are_only_the_counterparty()
    {
        var conditions = RuleEditorViewModel.ConditionsFor(new RuleTemplate("Muster", 3, "Muster Markt")).ToList();

        Assert.Single(conditions);
    }
}
