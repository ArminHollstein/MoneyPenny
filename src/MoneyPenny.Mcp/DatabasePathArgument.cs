using System.Diagnostics.CodeAnalysis;
using MoneyPenny.Platform;

namespace MoneyPenny.Mcp;

internal static class DatabasePathArgument
{
    /// <summary>
    /// Wert von <c>--db &lt;Pfad&gt;</c>, ohne Angabe der Standardpfad der App. <c>false</c>, wenn nach <c>--db</c> der
    /// Pfad fehlt – dann nicht still auf die Standarddatenbank ausweichen.
    /// </summary>
    public static bool TryResolve(string[] args, [NotNullWhen(true)] out string? databasePath)
    {
        var index = Array.IndexOf(args, "--db");
        if (index < 0)
        {
            databasePath = AppPaths.DefaultDatabasePath;
            return true;
        }
        if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
        {
            databasePath = null;
            return false;
        }
        databasePath = Path.GetFullPath(args[index + 1]);
        return true;
    }
}
