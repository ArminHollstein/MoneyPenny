namespace MoneyPenny.Domain.Categorization;

/// <summary>Erkennt einen Zwischenhändler (PayPal, Klarna …), dessen Gegenseite und IBAN nichts über den Händler aussagen.</summary>
public interface IIntermediaryRule
{
    string Name { get; }

    bool Matches(BookingFacts booking);

    /// <summary>
    /// Löst den Händler aus der Gegenseite, wenn er dort steht (Kartenzahlung, <c>VISA PAYPAL *MUSTERSHOP</c>): der Text nach dem
    /// <c>*</c> hinter dem Namen des Zwischenhändlers. Ohne <c>*</c> oder mit leerem Rest gibt es keinen Händler.
    /// </summary>
    bool TryGetMerchant(string counterparty, out string merchant);
}

/// <summary>Zwischenhändler, erkannt an einer Wortfolge in der bereinigten Gegenseite (<see cref="CounterpartyKey"/>).</summary>
public sealed class CounterpartyIntermediaryRule : IIntermediaryRule
{
    private readonly IReadOnlyList<string> _markers;

    public CounterpartyIntermediaryRule(string name, params string[] markers)
    {
        Name = name;
        _markers = markers.Select(CounterpartyKey.Normalize).Select(Padded).ToList();
        if (_markers.Count == 0 || _markers.Any(m => m.Trim().Length == 0))
        {
            throw new ArgumentException("Jedes Kennwort muss nach der Bereinigung noch Text enthalten.", nameof(markers));
        }
    }

    public string Name { get; }

    public bool Matches(BookingFacts booking)
    {
        return ContainsMarker(Padded(CounterpartyKey.Normalize(booking.Counterparty)));
    }

    public bool TryGetMerchant(string counterparty, out string merchant)
    {
        merchant = "";
        var star = counterparty.IndexOf('*');
        if (star < 0 || !ContainsMarker(Padded(CounterpartyKey.Normalize(counterparty[..star]))))
        {
            return false;
        }

        var rest = counterparty[(star + 1)..].Trim();
        if (CounterpartyKey.Normalize(rest).Length == 0)
        {
            return false;
        }

        merchant = rest;
        return true;
    }

    private bool ContainsMarker(string paddedKey) => _markers.Any(marker => paddedKey.Contains(marker, StringComparison.Ordinal));

    /// <summary>Mit Leerzeichen eingefasst, damit nur ganze Wörter zutreffen.</summary>
    private static string Padded(string key) => $" {key} ";
}

/// <summary>Register der Zwischenhändler; ein neuer ist ein neuer Eintrag, die Quellen bleiben unverändert.</summary>
public sealed class IntermediaryRegister(IEnumerable<IIntermediaryRule> rules)
{
    public static IntermediaryRegister Default { get; } = new(
    [
        new CounterpartyIntermediaryRule("PayPal", "PayPal"),
        new CounterpartyIntermediaryRule("Amazon Payments", "Amazon Payments", "Amazon Pay"),
        new CounterpartyIntermediaryRule("Klarna", "Klarna"),
    ]);

    public static IntermediaryRegister None { get; } = new([]);

    public IReadOnlyList<IIntermediaryRule> Rules { get; } = rules.ToList();

    public bool IsIntermediary(BookingFacts booking) => Rules.Any(rule => rule.Matches(booking));

    /// <summary>Händler aus der Gegenseite eines Zwischenhändlers (siehe <see cref="IIntermediaryRule.TryGetMerchant"/>).</summary>
    public bool TryGetMerchant(string counterparty, out string merchant)
    {
        foreach (var rule in Rules)
        {
            if (rule.TryGetMerchant(counterparty, out merchant))
            {
                return true;
            }
        }
        merchant = "";
        return false;
    }
}
