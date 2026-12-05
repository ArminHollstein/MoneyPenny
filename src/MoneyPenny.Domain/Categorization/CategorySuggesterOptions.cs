namespace MoneyPenny.Domain.Categorization;

/// <summary>Schwellen für Vorschläge aus dem Verlauf; Standardwerte aus dem Rückblick-Test vom 26.11.2026 (Trefferquote 99,5 %).</summary>
public sealed record CategorySuggesterOptions
{
    public static CategorySuggesterOptions Default { get; } = new();

    /// <summary>So viele Buchungen muss die vorgeschlagene Kategorie mindestens haben (echte Anzahl, nicht gewichtet).</summary>
    public int MinCount
    {
        get;
        init => field = SuggestionThreshold.ValidMinCount(value);
    } = 2;

    /// <summary>Mindestanteil der vorgeschlagenen Kategorie an den gewichteten Buchungen (0 &lt; Anteil ≤ 1).</summary>
    public double MinShare
    {
        get;
        init => field = SuggestionThreshold.ValidMinShare(value);
    } = 0.9;

    /// <summary>Eine um diese Spanne ältere Buchung zählt nur halb – so wirkt ein Umsortieren bald.</summary>
    public TimeSpan HalfLife
    {
        get;
        init => field = value > TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(HalfLife), value, null);
    } = TimeSpan.FromDays(365);

    public SuggestionThreshold Threshold => new(MinCount, MinShare);
}

/// <summary>
/// Die beiden Schwellen eines Vorschlags; getrennt von der Halbwertszeit, damit der Rückblick-Test mehrere Kombinationen
/// in einem Durchgang prüfen kann.
/// </summary>
public readonly record struct SuggestionThreshold
{
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minCount"/> &lt; 1 oder <paramref name="minShare"/> nicht in (0, 1].</exception>
    public SuggestionThreshold(int minCount, double minShare)
    {
        MinCount = ValidMinCount(minCount);
        MinShare = ValidMinShare(minShare);
    }

    /// <inheritdoc cref="CategorySuggesterOptions.MinCount"/>
    public int MinCount { get; }

    /// <inheritdoc cref="CategorySuggesterOptions.MinShare"/>
    public double MinShare { get; }

    internal static int ValidMinCount(int value) =>
        value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(MinCount), value, null);

    internal static double ValidMinShare(double value) =>
        value is > 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(MinShare), value, null);
}
