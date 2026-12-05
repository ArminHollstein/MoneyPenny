using MoneyPenny.Domain.Categorization;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Ergebnis einer Stufe (Iban, Counterparty) bei einer Schwellen-Kombination – nur Zähler.</summary>
internal sealed record SuggestionStageScore(string Stage, int Suggested, int Correct, int Wrong, int ViaIntermediary, double? HitRatePercent)
{
    public static SuggestionStageScore From(SourceScore score) =>
        new(score.Source.ToString(), score.Suggested, score.Correct, score.Wrong, score.ViaIntermediary, Percent(score.HitRate));

    internal static double? Percent(double? ratio) => ratio is { } r ? Math.Round(r * 100, 1) : null;
}

/// <summary>Ergebnis einer Schwellen-Kombination über alle geprüften Buchungen.</summary>
internal sealed record SuggestionThresholdScore(
    int MinCount,
    double MinShare,
    int Suggested,
    int Correct,
    int Wrong,
    int Open,
    double? HitRatePercent,
    double? CoveragePercent,
    IReadOnlyList<SuggestionStageScore> Stages)
{
    public static SuggestionThresholdScore From(ThresholdScore score) => new(
        score.Threshold.MinCount,
        score.Threshold.MinShare,
        score.Suggested,
        score.Correct,
        score.Wrong,
        score.Open,
        SuggestionStageScore.Percent(score.HitRate),
        SuggestionStageScore.Percent(score.Coverage),
        score.Sources.Select(SuggestionStageScore.From).ToList());
}

/// <summary>
/// Ergebnis von <c>evaluate_category_suggestions</c>: nur Zähler und Quoten, keine Gegenseiten, IBANs, Texte oder Kategorien.
/// <see cref="WithoutStatement"/> sind geprüfte Buchungen, zu denen keine Stufe etwas sagen kann (Zwischenhändler wie PayPal ohne
/// Händler in der Gegenseite, Betrag 0); sie zählen in jeder Kombination als offen.
/// </summary>
internal sealed record SuggestionEvaluationOverview(
    int HalfLifeDays,
    int Checked,
    int WithoutStatement,
    IReadOnlyList<SuggestionThresholdScore> Results)
{
    public static SuggestionEvaluationOverview From(SuggestionEvaluation evaluation) => new(
        (int)Math.Round(evaluation.HalfLife.TotalDays),
        evaluation.Checked,
        evaluation.WithoutStatement,
        evaluation.Scores.Select(SuggestionThresholdScore.From).ToList());
}
