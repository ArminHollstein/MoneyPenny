using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Vergibt Privatpersonen ein Pseudonym („Gegenseite #7“), pro Sitzung stabil: derselbe Name ergibt dasselbe Pseudonym,
/// damit Claude Zusammenhänge erkennen kann („#7 zahlt jeden Monat“). Es wird nichts gespeichert – nach einem Neustart
/// des Servers beginnt die Zählung wieder bei 1.
/// </summary>
internal sealed class PseudonymRegistry
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _numbers = [];

    public string For(string name)
    {
        var key = CounterpartyRanking.Normalize(name);
        if (key.Length == 0)
        {
            return CounterpartyRanking.UnknownName;
        }

        lock (_gate)
        {
            if (!_numbers.TryGetValue(key, out var number))
            {
                number = _numbers.Count + 1;
                _numbers[key] = number;
            }
            return $"Gegenseite #{number}";
        }
    }
}
