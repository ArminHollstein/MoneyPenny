using ModelContextProtocol;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Mcp.Resolving;

/// <summary>Kontoname (wie in <c>list_accounts</c>) → Konto. Meldungen nennen nur Kontonamen, die Claude schon kennt.</summary>
internal static class AccountResolver
{
    /// <exception cref="McpException">Unbekannt oder mehrdeutig; die Meldung nennt die gültigen Namen.</exception>
    public static Account Resolve(IReadOnlyCollection<Account> accounts, string name)
    {
        var matches = accounts.Where(a => string.Equals(a.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new McpException($"Konto „{name}“ nicht gefunden. Vorhandene Konten: {Names(accounts)}."),
            _ => throw new McpException($"Der Kontoname „{name}“ ist nicht eindeutig."),
        };
    }

    private static string Names(IEnumerable<Account> accounts) => string.Join(", ", accounts.Select(a => a.Name));
}
