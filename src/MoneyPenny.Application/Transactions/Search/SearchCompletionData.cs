namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Ein möglicher Wert nach einer Kennung, z. B. eine Kategorie mit Pfad und Farbe.</summary>
public sealed record SearchCompletionValue(string Value, string Description = "", string? Color = null);

/// <summary>Werte aus den Daten des Nutzers, die die Autovervollständigung nach einer Kennung vorschlägt.</summary>
public interface ISearchCompletionData
{
    /// <summary>Bezug für Datumsvorschläge (heute, dieser Monat, Vormonat …).</summary>
    DateOnly Today { get; }

    IReadOnlyList<SearchCompletionValue> Categories { get; }
    IReadOnlyList<string> Tags { get; }
    IReadOnlyList<string> Accounts { get; }
    IReadOnlyList<string> ImportFiles { get; }

    /// <summary>Gegenseiten, die häufigsten zuerst.</summary>
    IReadOnlyList<string> Counterparties { get; }
}

/// <summary>Einfache Umsetzung von <see cref="ISearchCompletionData"/>, die das View-Modell aus geladenen Daten füllt.</summary>
public sealed record SearchCompletionData(DateOnly Today) : ISearchCompletionData
{
    public IReadOnlyList<SearchCompletionValue> Categories { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<string> Accounts { get; init; } = [];
    public IReadOnlyList<string> ImportFiles { get; init; } = [];
    public IReadOnlyList<string> Counterparties { get; init; } = [];

    /// <summary>Ohne Daten: nur feste Werte (art, kosten, ja/nein …) und Datumsvorschläge ab heute.</summary>
    public static SearchCompletionData Empty => new(DateOnly.FromDateTime(DateTime.Today));
}
