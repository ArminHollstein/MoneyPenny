using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

public class ImportPreviewSuggestionTests
{
    private const int Food = 5;
    private const int Rewe = 9;
    private const int AccountId = 1;
    private const int OtherAccountId = 2;

    private static readonly DateOnly Day = new(2026, 11, 10);

    private static CategorizedBooking Booked(string counterparty, int category, int daysBefore = 30, decimal amount = -20m) =>
        new(Day.AddDays(-daysBefore), amount, counterparty, null, "Einkauf", null, category);

    private static CategorySuggester HistoryOf(params CategorizedBooking[] bookings) =>
        CategorySuggester.FromHistory(bookings, new CategorySuggesterOptions { MinCount = 2, MinShare = 0.9 });

    private static ImportPreviewRow BuildRow(StatementRow row, ImportContext context) =>
        Assert.Single(ImportPreviewBuilder.Build("a.csv", null, Statement(row), context, null).Rows);

    private static ParsedStatement Statement(params StatementRow[] rows) =>
        new("UTF-8", new Dictionary<string, string>(), [], rows, null);

    private static StatementRow Line(string counterparty, decimal amount = -18m) =>
        new(2, Day, Day, amount, counterparty, "Einkauf", "Lastschrift", null, null, null);

    private static ImportContext Context(CategorySuggester? suggester, IReadOnlyList<CategoryRule>? rules = null,
        IReadOnlyList<TransferCandidate>? transfers = null) =>
        new(new Account { Id = AccountId, Name = "Giro", OpeningDate = new DateOnly(2026, 1, 1) }, [], rules ?? [], transfers ?? [],
            new Dictionary<int, string> { [OtherAccountId] = "Sparkonto" })
        {
            Suggester = suggester,
        };

    private static CategoryRule RuleFor(string text, int categoryId) => new()
    {
        Name = "Regel",
        CategoryId = categoryId,
        Conditions = [new RuleCondition { Field = RuleField.Counterparty, Operator = RuleOperator.Contains, Text = text }],
    };

    [Fact]
    public void History_suggestion_is_preset_and_carries_source_and_counts()
    {
        var suggester = HistoryOf(Booked("EDEKA 1234", Food), Booked("Edeka", Food, 60), Booked("EDEKA SAGT DANKE", Food, 90));

        var row = BuildRow(Line("EDEKA 4711"), Context(suggester));

        Assert.Equal(Food, row.SuggestedCategoryId);
        Assert.Null(row.RuleName);
        var suggestion = Assert.IsType<CategorySuggestion>(row.HistorySuggestion);
        Assert.Equal(SuggestionSource.Counterparty, suggestion.Source);
        Assert.Equal(3, suggestion.Matching);
        Assert.Equal(3, suggestion.Total);
    }

    [Fact]
    public void Rule_takes_precedence_over_history()
    {
        var suggester = HistoryOf(Booked("EDEKA", Food), Booked("EDEKA", Food, 60));

        var row = BuildRow(Line("EDEKA"), Context(suggester, [RuleFor("EDEKA", Rewe)]));

        Assert.Equal(Rewe, row.SuggestedCategoryId);
        Assert.Equal("Regel", row.RuleName);
        Assert.Null(row.HistorySuggestion);
    }

    [Fact]
    public void Detected_transfer_gets_no_suggestion()
    {
        var suggester = HistoryOf(Booked("Sparplan", Food), Booked("Sparplan", Food, 60));
        var counterpart = new TransferCandidate(100, OtherAccountId, Day, 18m);

        var row = BuildRow(Line("Sparplan"), Context(suggester, transfers: [counterpart]));

        Assert.NotNull(row.Transfer);
        Assert.Null(row.SuggestedCategoryId);
        Assert.Null(row.HistorySuggestion);
    }

    [Fact]
    public void Unreliable_history_gives_no_suggestion()
    {
        var suggester = HistoryOf(Booked("EDEKA", Food), Booked("EDEKA", Rewe, 60));

        var row = BuildRow(Line("EDEKA"), Context(suggester));

        Assert.Null(row.SuggestedCategoryId);
        Assert.Null(row.HistorySuggestion);
    }

    [Fact]
    public void Income_does_not_learn_from_expenses()
    {
        var suggester = HistoryOf(Booked("EDEKA", Food), Booked("EDEKA", Food, 60));

        var row = BuildRow(Line("EDEKA", amount: 18m), Context(suggester));

        Assert.Null(row.HistorySuggestion);
    }

    [Fact]
    public void Without_suggester_only_rules_apply()
    {
        var row = BuildRow(Line("EDEKA"), Context(null));

        Assert.Null(row.SuggestedCategoryId);
        Assert.Null(row.HistorySuggestion);
    }
}
