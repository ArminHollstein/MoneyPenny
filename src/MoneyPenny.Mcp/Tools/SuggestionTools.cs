using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Categories;
using MoneyPenny.Domain.Categorization;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class SuggestionTools(DatabaseAccess database, CategorySuggestionService suggestions)
{
    public const int MaxValuesPerList = 6;
    public const int MaxMinCount = 50;
    public const int MinHalfLifeDays = 30;
    public const int MaxHalfLifeDays = 3650;
    public const int DefaultHalfLifeDays = 365;

    [McpServerTool(Name = "evaluate_category_suggestions", Title = "Kategorie-Vorschläge messen", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Rückblick-Test der Kategorie-Vorschläge aus dem Verlauf: Für jede reguläre, nicht aufgeteilte, kategorisierte "
                 + "Buchung wird der Vorschlag nur aus Buchungen mit früherem Datum ermittelt und mit der echten Kategorie verglichen. "
                 + "Stufen: Iban (gleiche Gegen-IBAN), dann Counterparty (gleiche bereinigte Gegenseite). Ergebnis je Kombination "
                 + "aus minCounts × minShares: vorgeschlagen, richtig, falsch, offen (kein Vorschlag), Trefferquote und Abdeckung in "
                 + "Prozent, dazu je Stufe. Liefert nur Zahlen – keine Gegenseiten, IBANs, Texte oder Kategorienamen.")]
    public async Task<SuggestionEvaluationOverview> EvaluateCategorySuggestions(
        [Description("Mindestanzahl Buchungen der vorgeschlagenen Kategorie, bis zu 6 Werte zwischen 1 und 50; Standard 2, 3, 5.")]
        int[]? minCounts = null,
        [Description("Mindestanteil der vorgeschlagenen Kategorie (gewichtet), bis zu 6 Werte größer 0 und höchstens 1; Standard 0.6, 0.7, 0.8, 0.9.")]
        double[]? minShares = null,
        [Description("Halbwertszeit der Gewichtung in Tagen (30 bis 3650, Standard 365): so viel ältere Buchungen zählen halb.")]
        int halfLifeDays = DefaultHalfLifeDays,
        CancellationToken ct = default)
    {
        var counts = Validated(minCounts, CategorySuggestionEvaluator.DefaultMinCounts, nameof(minCounts), c => c is >= 1 and <= MaxMinCount);
        var shares = Validated(minShares, CategorySuggestionEvaluator.DefaultMinShares, nameof(minShares), s => s is > 0 and <= 1);
        if (halfLifeDays is < MinHalfLifeDays or > MaxHalfLifeDays)
        {
            throw new McpException($"halfLifeDays muss zwischen {MinHalfLifeDays} und {MaxHalfLifeDays} liegen.");
        }
        await database.EnsureOpenAsync(ct);

        var evaluation = await suggestions.EvaluateAsync(
            CategorySuggestionEvaluator.Grid(counts, shares), TimeSpan.FromDays(halfLifeDays), ct);
        return SuggestionEvaluationOverview.From(evaluation);
    }

    private static IReadOnlyList<T> Validated<T>(T[]? values, IReadOnlyList<T> defaults, string name, Func<T, bool> isValid)
    {
        if (values is null || values.Length == 0)
        {
            return defaults;
        }
        if (values.Length > MaxValuesPerList || !values.All(isValid))
        {
            throw new McpException($"{name}: höchstens {MaxValuesPerList} Werte im erlaubten Bereich (siehe Beschreibung).");
        }
        return values;
    }
}
