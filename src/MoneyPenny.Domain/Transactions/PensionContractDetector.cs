using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Transactions;

/// <summary>
/// Erkennt Beiträge zu Vorsorgeverträgen an der Vertragsnummer im Verwendungszweck – etwa die monatliche Riester-Lastschrift.
/// Die IBAN des Anbieters taugt dafür nicht: Die ING-CSV liefert keine Gegen-IBAN, und ein Anbieter zieht die Beiträge
/// mehrerer Verträge über dasselbe Konto ein. Verglichen wird ohne Leerzeichen und Trennzeichen; eine Nummer zählt nur als
/// Ganzes, nicht als Teil eines längeren Worts oder einer längeren Nummer.
/// </summary>
public sealed class PensionContractDetector
{
    /// <summary>Kürzere Nummern kämen zu leicht zufällig in anderen Verwendungszwecken vor.</summary>
    public const int MinLength = 5;

    private readonly List<(string Number, int AccountId)> _contracts = [];

    public PensionContractDetector(IEnumerable<Account> accounts)
    {
        foreach (var account in accounts.Where(a => a.Type.IsPension()))
        {
            if (Normalize(account.ContractNumber) is { Length: >= MinLength } number)
            {
                _contracts.Add((number, account.Id));
            }
        }
    }

    /// <summary>
    /// Vertragskonto für eine Abbuchung auf <paramref name="ownAccountId"/>, oder <c>null</c>: bei Gutschriften, auf dem
    /// Vertragskonto selbst, ohne Treffer oder wenn mehrere Verträge passen – dann wird nicht geraten.
    /// </summary>
    public int? FindTarget(int ownAccountId, decimal amount, string? purpose)
    {
        if (amount >= 0 || _contracts.Count == 0 || string.IsNullOrWhiteSpace(purpose))
        {
            return null;
        }
        var targets = _contracts.Where(c => c.AccountId != ownAccountId && ContainsWhole(purpose, c.Number)).Select(c => c.AccountId)
            .Distinct().ToList();
        return targets.Count == 1 ? targets[0] : null;
    }

    /// <summary>Großbuchstaben und Ziffern, alles andere fällt weg („RV-123 456/7“ → „RV1234567“).</summary>
    public static string? Normalize(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new string(text.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static bool ContainsWhole(string text, string number) => FindWhole(text, number).Any();

    /// <summary>
    /// Fundstellen der (normalisierten) Nummer im Text als Start und Länge im Original. Gesucht wird ohne Trennzeichen, die
    /// Grenzen werden aber im Original geprüft: Direkt davor und dahinter darf kein Buchstabe und keine Ziffer stehen –
    /// „RV1234567 01/2026“ passt, „19876543“ nicht zu „9876543“.
    /// </summary>
    public static IEnumerable<(int Start, int Length)> FindWhole(string text, string number)
    {
        var positions = new List<int>();
        var compact = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsAsciiLetterOrDigit(text[i]))
            {
                compact.Append(char.ToUpperInvariant(text[i]));
                positions.Add(i);
            }
        }
        var normalized = compact.ToString();
        for (var start = normalized.IndexOf(number, StringComparison.Ordinal); start >= 0;
             start = normalized.IndexOf(number, start + 1, StringComparison.Ordinal))
        {
            var first = positions[start];
            var last = positions[start + number.Length - 1];
            if ((first == 0 || !char.IsAsciiLetterOrDigit(text[first - 1])) && (last == text.Length - 1 || !char.IsAsciiLetterOrDigit(text[last + 1])))
            {
                yield return (first, last - first + 1);
            }
        }
    }
}

/// <summary>
/// Zielkonto einer Buchung unter den eigenen Konten: zuerst über die IBAN (<see cref="OwnAccountIbanDetector"/>), sonst über die
/// Vertragsnummer eines Vorsorgevertrags (<see cref="PensionContractDetector"/>).
/// </summary>
public sealed class TransferTargetDetector(IReadOnlyCollection<Account> accounts)
{
    private readonly OwnAccountIbanDetector _ibans = new(accounts);
    private readonly PensionContractDetector _contracts = new(accounts);

    public int? FindTarget(int ownAccountId, string? counterpartyIban, string? purpose, decimal amount) =>
        _ibans.FindTarget(ownAccountId, counterpartyIban, purpose) ?? _contracts.FindTarget(ownAccountId, amount, purpose);
}
