using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Mcp.Masking;

/// <summary>
/// Vertragsnummern der Vorsorgekonten. Sie stehen im Verwendungszweck der Beiträge, oft in einer Form wie „RV-2019-4471“,
/// die die Ziffernregel von <see cref="PurposeMasker"/> nicht trifft. Gesucht wird wie bei der Beitragserkennung
/// (<see cref="PensionContractDetector.FindWhole"/>): ohne Leer- und Trennzeichen, nur ganze Nummern.
/// </summary>
internal sealed class KnownContractNumbers(AccountService accounts)
{
    public const string Placeholder = "[Vertrag]";

    private volatile IReadOnlyList<string> _numbers = [];

    /// <summary>Liest die Nummern neu – bei jedem Werkzeug-Aufruf, damit neu angelegte Verträge sofort zählen.</summary>
    public async Task RefreshAsync(CancellationToken ct = default) =>
        Set((await accounts.GetAllAsync(includeArchived: true, ct)).Where(a => a.Type.IsPension()).Select(a => a.ContractNumber));

    public void Set(IEnumerable<string?> numbers) =>
        _numbers = numbers.Select(PensionContractDetector.Normalize)
            .OfType<string>()
            .Where(n => n.Length >= PensionContractDetector.MinLength)
            .Distinct()
            .ToList();

    public string Mask(string text)
    {
        var numbers = _numbers;
        if (numbers.Count == 0 || string.IsNullOrEmpty(text))
        {
            return text;
        }
        var hits = numbers.SelectMany(n => PensionContractDetector.FindWhole(text, n)).OrderBy(h => h.Start).ToList();
        if (hits.Count == 0)
        {
            return text;
        }

        var result = new System.Text.StringBuilder();
        var position = 0;
        foreach (var (start, length) in hits)
        {
            if (start < position)
            {
                continue;   // überlappt eine bereits ersetzte Nummer
            }
            result.Append(text, position, start - position).Append(Placeholder);
            position = start + length;
        }
        return result.Append(text, position, text.Length - position).ToString();
    }
}
