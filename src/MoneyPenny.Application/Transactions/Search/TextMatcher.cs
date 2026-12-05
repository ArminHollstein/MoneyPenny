using System.Text.RegularExpressions;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Vergleicht einen Feldtext mit dem Suchwert: enthält (Standard), genau (<c>=</c>) oder Regex (<c>/…/</c>).</summary>
internal abstract class TextMatcher
{
    /// <summary>Begrenzt die Laufzeit eines Musters, damit eine ungünstige Regex die Suche nicht hängen lässt.</summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    public abstract bool IsMatch(string text);

    public static TextMatcher For(SearchTerm term) => term switch
    {
        { Kind: TermValueKind.Regex, Exact: true } =>
            throw new SearchQueryException("„=“ und Regex lassen sich nicht kombinieren – ^ und $ im Muster verwenden.", term.Position),
        { Kind: TermValueKind.Regex } => new RegexMatcher(CreateRegex(term)),
        { Exact: true } => new ExactMatcher(term.Value),
        _ => new ContainsMatcher(term.Value),
    };

    private static Regex CreateRegex(SearchTerm term)
    {
        try
        {
            return new Regex(term.Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
        }
        catch (ArgumentException e)
        {
            throw new SearchQueryException($"Ungültige Regex: {e.Message}", term.Position);
        }
    }

    private sealed class ContainsMatcher(string value) : TextMatcher
    {
        public override bool IsMatch(string text) => text.Contains(value, StringComparison.CurrentCultureIgnoreCase);
    }

    private sealed class ExactMatcher(string value) : TextMatcher
    {
        public override bool IsMatch(string text) => text.Trim().Equals(value, StringComparison.CurrentCultureIgnoreCase);
    }

    private sealed class RegexMatcher(Regex regex) : TextMatcher
    {
        public override bool IsMatch(string text)
        {
            try
            {
                return regex.IsMatch(text);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }
    }
}
