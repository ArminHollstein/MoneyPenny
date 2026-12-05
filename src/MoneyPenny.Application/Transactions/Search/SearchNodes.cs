using MoneyPenny.Application.Formatting;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Knoten des Suchbaums (Interpreter/Composite): prüft eine Buchung.</summary>
internal interface ISearchNode
{
    bool Matches(Transaction t, SearchContext context);
}

internal sealed record AndNode(ISearchNode Left, ISearchNode Right) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) => Left.Matches(t, context) && Right.Matches(t, context);
}

internal sealed record OrNode(ISearchNode Left, ISearchNode Right) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) => Left.Matches(t, context) || Right.Matches(t, context);
}

internal sealed record NotNode(ISearchNode Operand) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) => !Operand.Matches(t, context);
}

/// <summary>Beliebige Bedingung an einer Buchung, z. B. „aufgeteilt“ oder „Feld leer“.</summary>
internal sealed class PredicateNode(Func<Transaction, SearchContext, bool> predicate) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) => predicate(t, context);
}

/// <summary>Irgendein Text des Feldes passt zum Suchwert.</summary>
internal sealed class TextNode(Func<Transaction, SearchContext, IEnumerable<string?>> values, TextMatcher matcher) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) =>
        values(t, context).Any(text => text is not null && matcher.IsMatch(text));
}

/// <summary>
/// Begriff ohne Kennung: irgendein Textfeld passt, oder – wenn als Betrag lesbar – der Betrag ohne Vorzeichen, oder – wenn
/// als Tag oder Monat lesbar – das Buchungsdatum.
/// </summary>
internal sealed class AnyFieldNode(TextNode text, decimal? amount, DateNode? bookingDate) : ISearchNode
{
    public static AnyFieldNode For(SearchTerm term)
    {
        var plain = term.Kind != TermValueKind.Regex;
        return new AnyFieldNode(
            new TextNode(SearchFields.AllTexts, TextMatcher.For(term)),
            plain && AmountParser.TryParse(term.Value, out var amount) ? Math.Abs(amount) : null,
            plain && SearchDates.TryParseUnit(term.Value, allowBareYear: false, out var from, out var to)
                ? new DateNode(t => t.BookingDate, from, to)
                : null);
    }

    public bool Matches(Transaction t, SearchContext context) =>
        (amount is { } value && Math.Abs(t.Amount) == value)
        || bookingDate?.Matches(t, context) == true
        || text.Matches(t, context);
}

internal sealed class AmountNode(decimal? min, decimal? max, bool minInclusive = true, bool maxInclusive = true) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context)
    {
        var amount = Math.Abs(t.Amount);
        return (min is not { } lower || (minInclusive ? amount >= lower : amount > lower))
            && (max is not { } upper || (maxInclusive ? amount <= upper : amount < upper));
    }
}

/// <summary>Ein Datumsfeld liegt im Zeitraum; fehlt das Datum, passt die Buchung nicht.</summary>
internal sealed class DateNode(Func<Transaction, DateOnly?> selector, DateOnly? from, DateOnly? to) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) =>
        selector(t) is { } date && (from is not { } first || date >= first) && (to is not { } last || date <= last);
}

/// <summary>Reguläre Buchung mit mindestens einem Teilbetrag dieser Kostenart – dieselbe Regel wie die Auswertung.</summary>
internal sealed class CostKindNode(CostKind kind) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) =>
        t.Kind == TransactionKind.Regular && t.Splits.Any(s => context.Categories.CostKindOf(s.CategoryId, s.Amount) == kind);
}

/// <summary>Buchungsart; Einnahme und Ausgabe nach dem Vorzeichen, siehe <see cref="TransactionTypeRule"/>.</summary>
internal sealed class TypeNode(TransactionType type) : ISearchNode
{
    public bool Matches(Transaction t, SearchContext context) => TransactionTypeRule.Matches(t, type);
}
