using MoneyPenny.Domain.Categorization;

namespace MoneyPenny.Domain.Tests;

public class CategorySuggestionEvaluatorTests
{
    private const int Lebensmittel = 10;
    private const int Drogerie = 20;

    private const string ShopIban = "DE89370400440532013000";

    private static readonly DateOnly Start = new(2026, 1, 5);

    /// <summary>Eine Buchung je Tag ab <see cref="Start"/>, damit „früher“ eindeutig ist.</summary>
    private static List<CategorizedBooking> Daily(string counterparty, params int[] categories) =>
        categories.Select((category, i) => Booking(counterparty, category, Start.AddDays(i))).ToList();

    private static CategorizedBooking Booking(string counterparty, int categoryId, DateOnly date, string? iban = null,
        decimal amount = -20m) =>
        new(date, amount, counterparty, iban, "Einkauf", null, categoryId);

    private static SuggestionThreshold Threshold(int minCount, double minShare = 0.8) => new(minCount, minShare);

    private static ThresholdScore Single(IEnumerable<CategorizedBooking> history, SuggestionThreshold threshold) =>
        Assert.Single(CategorySuggestionEvaluator.Evaluate(history, [threshold]).Scores);

    [Fact]
    public void LearnsOnlyFromEarlierBookings()
    {
        // Fünf gleiche Buchungen: Bei MinCount 3 haben erst die 4. und 5. drei Vorgänger.
        var score = Single(Daily("Musterladen", Lebensmittel, Lebensmittel, Lebensmittel, Lebensmittel, Lebensmittel), Threshold(3));

        Assert.Equal(5, score.Checked);
        Assert.Equal(2, score.Suggested);
        Assert.Equal(2, score.Correct);
        Assert.Equal(0, score.Wrong);
        Assert.Equal(3, score.Open);
        Assert.Equal(1.0, score.HitRate);
        Assert.Equal(0.4, score.Coverage);
    }

    [Fact]
    public void BookingsOfTheSameDayDoNotLearnFromEachOther()
    {
        var sameDay = Enumerable.Repeat(Booking("Musterladen", Lebensmittel, Start), 4).ToList();

        Assert.Equal(0, Single(sameDay, Threshold(1, 0.5)).Suggested);
    }

    [Fact]
    public void CountsWrongSuggestionsWhenTheUserSortedDifferently()
    {
        // Drei Mal Lebensmittel, dann zwei Mal Drogerie: Die 4. Buchung wird falsch vorgeschlagen, die 5. fällt unter 80 %.
        var score = Single(Daily("Musterladen", Lebensmittel, Lebensmittel, Lebensmittel, Drogerie, Drogerie), Threshold(3));

        Assert.Equal(1, score.Suggested);
        Assert.Equal(0, score.Correct);
        Assert.Equal(1, score.Wrong);
        Assert.Equal(0.0, score.HitRate);
    }

    [Fact]
    public void ReportsEachStageSeparately()
    {
        var history = new List<CategorizedBooking>();
        history.AddRange(Enumerable.Range(0, 3).Select(i => Booking("Stadtwerke Musterstadt", Drogerie, Start.AddDays(i), ShopIban)));
        history.AddRange(Daily("Musterladen", Lebensmittel, Lebensmittel, Lebensmittel));

        var score = Single(history, Threshold(2));

        Assert.Equal([SuggestionSource.Iban, SuggestionSource.Counterparty], score.Sources.Select(s => s.Source));
        var iban = score.Sources[0];
        Assert.Equal((1, 1), (iban.Suggested, iban.Correct));
        var counterparty = score.Sources[1];
        Assert.Equal((1, 1), (counterparty.Suggested, counterparty.Correct));
        Assert.Equal(2, score.Suggested);
    }

    [Fact]
    public void StageWithoutSuggestionHasNoHitRate()
    {
        var score = Single(Daily("Musterladen", Lebensmittel, Lebensmittel), Threshold(5));

        Assert.All(score.Sources, s => Assert.Null(s.HitRate));
        Assert.Null(score.HitRate);
        Assert.Equal(0.0, score.Coverage);
    }

    [Fact]
    public void EvaluatesEveryCombinationOfTheGrid()
    {
        var history = Daily("Musterladen", Lebensmittel, Lebensmittel, Drogerie, Lebensmittel, Lebensmittel, Lebensmittel);

        var evaluation = CategorySuggestionEvaluator.Evaluate(history, CategorySuggestionEvaluator.Grid([3, 2, 3], [0.9, 0.6]));

        Assert.Equal([Threshold(2, 0.6), Threshold(2, 0.9), Threshold(3, 0.6), Threshold(3, 0.9)],
            evaluation.Scores.Select(s => s.Threshold));
        Assert.All(evaluation.Scores, s => Assert.Equal(6, s.Checked));
        // Strengere Schwellen schlagen nie mehr vor.
        var loose = evaluation.Scores[0];
        var strict = evaluation.Scores[3];
        Assert.True(loose.Suggested >= strict.Suggested);
    }

    [Fact]
    public void DefaultGridCombinesDefaultValues()
    {
        var evaluation = CategorySuggestionEvaluator.Evaluate([]);

        Assert.Equal(CategorySuggestionEvaluator.DefaultMinCounts.Count * CategorySuggestionEvaluator.DefaultMinShares.Count,
            evaluation.Scores.Count);
        Assert.Equal(CategorySuggesterOptions.Default.HalfLife, evaluation.HalfLife);
        Assert.All(evaluation.Scores, s => Assert.Null(s.Coverage));
    }

    [Fact]
    public void IntermediariesCountAsOpenAndWithoutStatement()
    {
        var history = Daily("PayPal Europe S.a.r.l.", Lebensmittel, Lebensmittel, Lebensmittel, Lebensmittel);
        history.Add(Booking("Musterladen", Lebensmittel, Start, amount: 0m));

        var evaluation = CategorySuggestionEvaluator.Evaluate(history, [Threshold(1, 0.5)]);

        Assert.Equal(5, evaluation.Checked);
        Assert.Equal(5, evaluation.WithoutStatement);
        Assert.Equal(5, Assert.Single(evaluation.Scores).Open);
    }

    [Fact]
    public void IntermediaryWithMerchantCountsAsSuggestedViaIntermediary()
    {
        var history = Daily("VISA PAYPAL *MUSTERSHOP", Lebensmittel, Lebensmittel, Lebensmittel, Lebensmittel);
        history.AddRange(Daily("PayPal Europe S.a.r.l.", Lebensmittel, Lebensmittel));

        var evaluation = CategorySuggestionEvaluator.Evaluate(history, [Threshold(2)]);

        Assert.Equal(2, evaluation.WithoutStatement);
        var stage = Assert.Single(Assert.Single(evaluation.Scores).Sources, s => s.Source == SuggestionSource.Counterparty);
        Assert.Equal((2, 2, 2), (stage.Suggested, stage.Correct, stage.ViaIntermediary));
    }

    [Fact]
    public void UsesTheGivenHalfLife()
    {
        // Alte Lebensmittel-Buchungen, zuletzt zwei Drogerie: Mit kurzer Halbwertszeit überwiegt Drogerie.
        var history = new List<CategorizedBooking>
        {
            Booking("Musterladen", Lebensmittel, Start),
            Booking("Musterladen", Lebensmittel, Start.AddDays(1)),
            Booking("Musterladen", Lebensmittel, Start.AddDays(2)),
            Booking("Musterladen", Drogerie, Start.AddDays(400)),
            Booking("Musterladen", Drogerie, Start.AddDays(401)),
            Booking("Musterladen", Drogerie, Start.AddDays(402)),
        };

        var shortHalfLife = Assert.Single(
            CategorySuggestionEvaluator.Evaluate(history, [Threshold(1, 0.6)], TimeSpan.FromDays(30)).Scores);
        var longHalfLife = Assert.Single(
            CategorySuggestionEvaluator.Evaluate(history, [Threshold(1, 0.6)], TimeSpan.FromDays(3650)).Scores);

        Assert.True(shortHalfLife.Correct > longHalfLife.Correct);
    }

    [Fact]
    public void SuggestEachMatchesOneSuggesterPerThreshold()
    {
        var history = Daily("Musterladen", Lebensmittel, Lebensmittel, Drogerie, Lebensmittel, Lebensmittel, Drogerie, Lebensmittel);
        history.AddRange(Enumerable.Range(0, 4).Select(i => Booking("Stadtwerke Musterstadt", Drogerie, Start.AddDays(i), ShopIban)));
        var grid = CategorySuggestionEvaluator.DefaultGrid;
        var combined = CategorySuggester.FromHistory(history);

        foreach (var booking in history)
        {
            var each = combined.SuggestEach(booking.Facts, booking.Date, grid);
            for (var i = 0; i < grid.Count; i++)
            {
                var single = CategorySuggester.FromHistory(history,
                    new CategorySuggesterOptions { MinCount = grid[i].MinCount, MinShare = grid[i].MinShare });
                Assert.Equal(single.Suggest(booking.Facts, booking.Date), each[i]);
            }
        }
    }

    [Fact]
    public void RejectsInvalidThresholdsAndHalfLife()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Threshold(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Threshold(2, 1.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Threshold(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CategorySuggestionEvaluator.Evaluate([], halfLife: TimeSpan.Zero));
    }
}
