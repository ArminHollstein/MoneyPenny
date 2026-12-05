using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Transactions;

/// <summary>
/// Erkennt an der IBAN, ob eine Buchung an ein anderes eigenes Konto geht – etwa die Umbuchung vom Extra-Konto auf einen
/// Sparbrief, die die ING als „&lt;IBAN&gt; an &lt;IBAN&gt;“ in den Verwendungszweck schreibt. Gesucht wird zuerst in der Gegen-IBAN,
/// dann im Verwendungszweck. Es zählen nur IBANs eigener Konten, so gibt es keine Fehltreffer durch zufällig gültige Nummern.
/// </summary>
public sealed class OwnAccountIbanDetector
{
    private const int MaxIbanLength = 34;
    private readonly Dictionary<string, int> _accountsByIban = [];

    public OwnAccountIbanDetector(IEnumerable<Account> accounts)
    {
        foreach (var account in accounts)
        {
            if (Iban.TryNormalize(account.Iban, out var iban))
            {
                _accountsByIban.TryAdd(iban, account.Id);
            }
        }
    }

    /// <summary>
    /// Zielkonto der Buchung auf <paramref name="ownAccountId"/>, oder <c>null</c>, wenn keine fremde eigene IBAN vorkommt oder
    /// mehrere verschiedene – dann wird nicht geraten.
    /// </summary>
    public int? FindTarget(int ownAccountId, string? counterpartyIban, string? purpose)
    {
        if (Iban.TryNormalize(counterpartyIban, out var iban) && _accountsByIban.TryGetValue(iban, out var direct) && direct != ownAccountId)
        {
            return direct;
        }

        var targets = AccountsMentionedIn(purpose).Where(id => id != ownAccountId).Distinct().ToList();
        return targets.Count == 1 ? targets[0] : null;
    }

    private IEnumerable<int> AccountsMentionedIn(string? text)
    {
        if (string.IsNullOrEmpty(text) || _accountsByIban.Count == 0)
        {
            yield break;
        }
        for (var start = 0; start < text.Length - 1; start++)
        {
            if (IsIbanStart(text, start) && MatchAt(text, start) is { } accountId)
            {
                yield return accountId;
            }
        }
    }

    private static bool IsIbanStart(string text, int i) =>
        char.IsAsciiLetter(text[i]) && char.IsAsciiLetter(text[i + 1])
        && (i == 0 || !char.IsAsciiLetterOrDigit(text[i - 1]));

    /// <summary>
    /// Liest ab <paramref name="start"/> Buchstaben und Ziffern, einzelne Leerzeichen dazwischen sind erlaubt (Viererblöcke).
    /// Ein Treffer muss an einer Wortgrenze enden, damit keine IBAN als Anfang einer längeren Nummer zählt.
    /// </summary>
    private int? MatchAt(string text, int start)
    {
        var compact = new System.Text.StringBuilder();
        for (var i = start; i < text.Length && compact.Length < MaxIbanLength; i++)
        {
            var c = char.ToUpperInvariant(text[i]);
            if (char.IsAsciiLetterOrDigit(c))
            {
                compact.Append(c);
                if (_accountsByIban.TryGetValue(compact.ToString(), out var accountId) && EndsAtBoundary(text, i + 1))
                {
                    return accountId;
                }
            }
            else if (c != ' ' || i + 1 >= text.Length || text[i + 1] == ' ')
            {
                break;
            }
        }
        return null;
    }

    private static bool EndsAtBoundary(string text, int next) => next >= text.Length || !char.IsAsciiLetterOrDigit(text[next]);
}
