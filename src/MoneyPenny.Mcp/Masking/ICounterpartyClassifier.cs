namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Entscheidet, ob eine Gegenseite eine Firma ist (Name bleibt sichtbar) oder im Zweifel eine Privatperson (wird
/// pseudonymisiert). Ein Irrtum Richtung „Firma“ gibt einen Personennamen preis, einer Richtung „Person“ kostet nur
/// Lesbarkeit – deshalb zählt nur ein starker Hinweis.
/// </summary>
internal interface ICounterpartyClassifier
{
    bool IsCompany(string counterparty, string? bookingText);
}

/// <summary>Ein einzelner starker Hinweis darauf, dass eine Gegenseite eine Firma ist.</summary>
internal interface ICompanyRule
{
    bool Matches(string counterparty, string? bookingText);
}

/// <summary>Firma, sobald eine Regel zutrifft. Neue Hinweise kommen als weitere <see cref="ICompanyRule"/> hinzu.</summary>
internal sealed class CounterpartyClassifier(IEnumerable<ICompanyRule> rules) : ICounterpartyClassifier
{
    private readonly ICompanyRule[] _rules = [.. rules];

    public static CounterpartyClassifier CreateDefault() => new([new LegalFormRule(), new BookingTextRule()]);

    public bool IsCompany(string counterparty, string? bookingText) =>
        !string.IsNullOrWhiteSpace(counterparty) && _rules.Any(rule => rule.Matches(counterparty, bookingText));
}
