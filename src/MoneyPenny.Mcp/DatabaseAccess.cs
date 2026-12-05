using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.Mcp;

/// <summary>Die Datenbank lässt sich (gerade) nicht öffnen. Als <see cref="McpException"/> erreicht die Meldung Claude (und den Nutzer) – deshalb ohne Pfade und Passwörter.</summary>
internal sealed class DatabaseUnavailableException(string message) : McpException(message);

/// <summary>
/// Öffnet die Datenbank beim ersten Tool-Aufruf: Windows Hello, dann schreibgeschützt. Gleichzeitige Aufrufe teilen sich
/// einen Versuch (nie zwei Hello-Dialoge); schlägt er fehl, startet erst der nächste Aufruf einen neuen.
/// </summary>
internal sealed class DatabaseAccess(
    IHelloVault hello, IReadOnlyDatabaseSession session, DatabaseOptions options, ILogger<DatabaseAccess> log)
{
    private readonly Lock _gate = new();
    private Task? _opening;

    /// <exception cref="DatabaseUnavailableException">Hello abgebrochen, nicht eingerichtet oder Datenbank unpassend.</exception>
    public Task EnsureOpenAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_opening is null || _opening.IsFaulted || _opening.IsCanceled)
            {
                // Ohne Token: Bricht ein Aufrufer ab, sollen die anderen trotzdem den laufenden Versuch nutzen.
                _opening = OpenAsync();
            }
            return _opening.WaitAsync(ct);
        }
    }

    private async Task OpenAsync()
    {
        log.LogInformation("Öffne Datenbank {Path}", options.DatabasePath);
        var unlock = await HelloUnlock.RunAsync(hello, options.DatabasePath);
        if (unlock.Password is null)
        {
            throw Unavailable(unlock.Error!);
        }

        var result = await session.OpenReadOnlyAsync(unlock.Password);
        if (result != UnlockResult.Success)
        {
            throw Unavailable(MessageFor(result));
        }
        log.LogInformation("Datenbank schreibgeschützt geöffnet: {Path}", options.DatabasePath);
    }

    private DatabaseUnavailableException Unavailable(string message)
    {
        log.LogWarning("Datenbank nicht geöffnet: {Reason}", message);
        return new DatabaseUnavailableException(message);
    }

    private string MessageFor(UnlockResult result) => result switch
    {
        UnlockResult.WrongPassword =>
            $"Das in Windows Hello hinterlegte Passwort passt nicht mehr zur Datenbank: {HelloUnlock.SetupHint} Hello neu einrichten.",
        UnlockResult.DatabaseMissing => HelloUnlock.DatabaseNotFound,
        UnlockResult.CreatedByNewerVersion =>
            "Die Datenbank stammt aus einer neueren MoneyPenny-Version. Bitte den MCP-Server aus dem aktuellen Stand neu bauen.",
        UnlockResult.RequiresUpdate =>
            "Die Datenbank ist älter als dieser MCP-Server. Bitte MoneyPenny einmal starten, damit sie aktualisiert wird.",
        _ => $"Die Datenbank ließ sich nicht öffnen ({result}).",
    };
}
