using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Platform;

namespace MoneyPenny.App.Infrastructure;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public DateTime? LastBackupAt { get; set; }
    public string? LastBackupFolder { get; set; }

    /// <summary>Der Nutzer hat erlaubt, dass beim Kursabruf die ISINs an die Kursquelle übertragen werden.</summary>
    public bool OnlinePricesAllowed { get; set; }

    /// <summary>Sperre nach so vielen Minuten ohne Eingabe; 0 = nie.</summary>
    public int AutoLockMinutes { get; set; } = 15;

    /// <summary>Nach dem Import gilt eine Ausgabe ohne Vergleichswerte ab diesem Betrag als auffällig.</summary>
    public decimal UnusualAmountThreshold { get; set; } = UnusualBookingDetector.DefaultThresholdWithoutHistory;

    /// <summary>Ordner, in den z. B. das Handy Bon-Fotos legt (OneDrive „Kassenbons“); kein Standardpfad.</summary>
    public string? ReceiptFolder { get; set; }

    public bool WatchReceiptFolder { get; set; }

    /// <summary>Beim Start bei GitHub nach einer neuen Version fragen; <c>null</c> = noch nicht entschieden.</summary>
    public bool? UpdateCheckAllowed { get; set; }

    /// <summary>Der einmalige Hinweis „Nach Updates suchen?“ wurde gezeigt – auch wenn er unbeantwortet blieb.</summary>
    public bool UpdateConsentAsked { get; set; }

    /// <summary>Letzte erfolgreiche Abfrage; höchstens eine automatische am Tag.</summary>
    public DateTime? LastUpdateCheckAt { get; set; }

    /// <summary>Zuletzt gemeldete neue Version (z. B. "0.6.0") – dieselbe wird beim Start nicht noch einmal gemeldet.</summary>
    public string? NotifiedVersion { get; set; }

    /// <summary>Geldfluss: so viele Ebenen des Ausgabenbaums zeigen; <c>null</c> = alle.</summary>
    public int? MoneyFlowCategoryLevels { get; set; }

    /// <summary>Geldfluss: hinter allen Ebenen des Ausgabenbaums noch die Gegenseiten zeigen.</summary>
    public bool MoneyFlowCounterparties { get; set; }

    /// <summary>Übersicht: Vorsorgeverträge zählen im Nettovermögen mit (als „davon Altersvorsorge“ ausgewiesen).</summary>
    public bool PensionInNetWorth { get; set; } = true;

    /// <summary>Depot-Sankey: 1 = Depotwert am Ende, 2 = je Wertpapiergruppe, 3 = je Position; <c>null</c> = alle Stufen.</summary>
    public int? DepotFlowLevels { get; set; }

    /// <summary>Artikel: Liste nach Kategorie gruppieren.</summary>
    public bool ArticlesGroupByCategory { get; set; }
}

/// <summary>
/// Kommandozeile: <c>--db &lt;Pfad&gt;</c> (andere Datenbankdatei), <c>--page &lt;Seite&gt;</c> (Startseite),
/// CSV- und PDF-Dateien als Argument werden nach Inhalt importiert: Kontoauszüge in der Importvorschau, Belege im Depot
/// (auch per Drag &amp; Drop auf die Exe).
/// </summary>
/// <param name="OpenFiles">CSV- und PDF-Dateien aus der Befehlszeile ("Öffnen mit"); <see cref="ImportFileRouter"/> verteilt sie nach Inhalt.</param>
public sealed record StartupOptions(string DatabasePath, string? StartPage, IReadOnlyList<string>? OpenFiles = null)
{
    /// <summary>Neustart nach dem Einspielen eines Backups (<c>--restored &lt;Sicherheitskopie&gt;</c>): Bestätigung mit Pfad zeigen.</summary>
    public string? RestoredSafetyCopy { get; init; }

    /// <summary>Screenshots für die Bedienungsanleitung in diesen Ordner (<c>--screenshots &lt;Ordner&gt;</c>, nur Debug-Build).</summary>
    public string? ScreenshotFolder { get; init; }

    /// <summary>Nur diese Screenshots aufnehmen (<c>--screenshots-only name,name</c>, Dateinamen ohne <c>.png</c>); leer = alle.</summary>
    public IReadOnlySet<string>? ScreenshotsOnly { get; init; }

    public static StartupOptions Parse(string[] args)
    {
        string? Value(string name)
        {
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        var db = Value("--db");
        var files = args
            .Where(a => (a.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) && File.Exists(a))
            .Select(Path.GetFullPath).ToList();
        return new StartupOptions(
            db is null ? AppPaths.DefaultDatabasePath : Path.GetFullPath(db),
            Value("--page"),
            files)
        {
            RestoredSafetyCopy = Value("--restored"),
            ScreenshotFolder = Value("--screenshots") is { } screenshots ? Path.GetFullPath(screenshots) : null,
            ScreenshotsOnly = Value("--screenshots-only") is { } only
                ? only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : null,
        };
    }
}

/// <summary>Unverschlüsselte Oberflächen-Einstellungen (Theme, letzter Backup-Ordner) – keine Finanzdaten.</summary>
public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
            {
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsPath), JsonOptions) ?? new AppSettings();
            }
        }
        catch (JsonException)
        {
            // Defekte Einstellungsdatei: mit Standardwerten weitermachen statt den Start zu blockieren.
            Current = new AppSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataFolder);
        File.WriteAllText(AppPaths.SettingsPath, JsonSerializer.Serialize(Current, JsonOptions));
    }
}
