using MoneyPenny.Domain.Common;

namespace MoneyPenny.Application.Transactions.Search;

/// <summary>Suchtext lässt sich nicht lesen; <see cref="Position"/> ist die Stelle im Text (ab 0).</summary>
public sealed class SearchQueryException(string message, int position)
    : DomainException($"{message} (Stelle {position + 1})")
{
    public int Position { get; } = position;
}
