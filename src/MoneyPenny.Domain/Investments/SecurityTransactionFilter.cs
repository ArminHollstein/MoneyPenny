using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Investments;

/// <summary>Art einer Depot-Transaktion für Filter; fasst verwandte <see cref="SecurityTransactionType"/>s zusammen.</summary>
public enum SecurityTransactionGroup
{
    Any,
    Buy,
    Sell,
    Dividend,
    Fee,

    /// <summary>Steuer, Erstattung und Vorabpauschale.</summary>
    Tax,

    /// <summary>Ein- und Auslieferung.</summary>
    Delivery,
    Split,
}

/// <summary>Filter für die Transaktionsliste eines Depots: Zeitraum, Wertpapier und Art.</summary>
public sealed record SecurityTransactionFilter(DateRange Range, int? SecurityId = null, SecurityTransactionGroup Group = SecurityTransactionGroup.Any)
{
    public bool Matches(SecurityTransaction transaction) =>
        Range.Contains(transaction.Date)
        && (SecurityId is null || transaction.SecurityId == SecurityId)
        && InGroup(transaction.Type);

    private bool InGroup(SecurityTransactionType type) => Group switch
    {
        SecurityTransactionGroup.Buy => type == SecurityTransactionType.Buy,
        SecurityTransactionGroup.Sell => type == SecurityTransactionType.Sell,
        SecurityTransactionGroup.Dividend => type == SecurityTransactionType.Dividend,
        SecurityTransactionGroup.Fee => type == SecurityTransactionType.Fee,
        SecurityTransactionGroup.Tax => type is SecurityTransactionType.Tax or SecurityTransactionType.AdvanceLumpSum,
        SecurityTransactionGroup.Delivery => type is SecurityTransactionType.DeliveryIn or SecurityTransactionType.DeliveryOut,
        SecurityTransactionGroup.Split => type == SecurityTransactionType.Split,
        _ => true,
    };
}
