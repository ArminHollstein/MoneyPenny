using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace MoneyPenny.Data;

/// <summary>
/// Automatische Sicherheitskopien im Ordner der Datenbank: vor einer Datenbankänderung durch ein Update und vor dem Einspielen
/// eines Backups. Sie heißen wie Backups von Hand („MoneyPenny-Backup-Datum_Uhrzeit-Anlass.mpbak“), damit alle gleich aussehen
/// und sich nach Datum sortieren. Je Anlass bleiben die letzten <see cref="Keep"/>; sie sind wie die Datenbank verschlüsselt.
/// </summary>
internal static partial class SafetyCopies
{
    public const int Keep = 3;
    public const string BeforeUpdate = "vor-Update";
    public const string BeforeRestore = "vor-Wiederherstellung";

    private const string Prefix = "MoneyPenny-Backup-";
    private const string Extension = ".mpbak";

    /// <summary>Konsistente Kopie über die SQLite-Backup-API (auch bei offener Verbindung), erst temporär, dann umbenannt.</summary>
    public static void Copy(string sourceConnectionString, string targetPath)
    {
        var tempPath = targetPath + ".tmp";
        File.Delete(tempPath);
        using (var source = new SqliteConnection(sourceConnectionString))
        using (var target = new SqliteConnection(new SqliteConnectionStringBuilder(sourceConnectionString) { DataSource = tempPath, Pooling = false }.ToString()))
        {
            source.Open();
            target.Open();
            source.BackupDatabase(target);
        }
        File.Move(tempPath, targetPath, overwrite: true);
    }

    /// <summary>Legt eine Kopie für diesen Anlass an und löscht ältere über <see cref="Keep"/> hinaus; liefert den Pfad.</summary>
    public static string Create(string connectionString, string databasePath, string occasion)
    {
        var target = FreePath(Path.GetDirectoryName(databasePath)!, DateTime.Now, occasion);
        Copy(connectionString, target);
        Prune(databasePath, occasion);
        return target;
    }

    /// <summary>
    /// Benennt Kopien aus MoneyPenny 0.5.x („moneypenny-vor-update-2026-11-20_093613.db“) einmalig in das einheitliche Schema um.
    /// </summary>
    public static void RenameLegacyCopies(string databasePath)
    {
        var folder = Path.GetDirectoryName(databasePath)!;
        if (!Directory.Exists(folder))
        {
            return;
        }
        var baseName = Path.GetFileNameWithoutExtension(databasePath);
        foreach (var file in Directory.GetFiles(folder, $"{baseName}-vor-*{Path.GetExtension(databasePath)}"))
        {
            var match = LegacyName().Match(Path.GetFileNameWithoutExtension(file)[(baseName.Length + 1)..]);
            if (!match.Success || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time))
            {
                continue;
            }
            var occasion = match.Groups["occasion"].Value == "update" ? BeforeUpdate : BeforeRestore;
            try
            {
                File.Move(file, FreePath(folder, time, occasion));
            }
            catch (IOException)
            {
                // Datei gerade in Benutzung – beim nächsten Start erneut.
            }
        }
    }

    /// <summary>„MoneyPenny-Backup-2026-11-20_0936-vor-Update.mpbak“; gibt es den Namen schon (gleiche Minute), mit „-2“, „-3“ …</summary>
    private static string FreePath(string folder, DateTime time, string occasion)
    {
        var name = $"{Prefix}{time:yyyy-MM-dd_HHmm}-{occasion}";
        var path = Path.Combine(folder, name + Extension);
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, $"{name}-{n}{Extension}");
        }
        return path;
    }

    private static void Prune(string databasePath, string occasion)
    {
        var copies = Directory.GetFiles(Path.GetDirectoryName(databasePath)!, $"{Prefix}*-{occasion}*{Extension}");
        foreach (var old in copies.OrderDescending(StringComparer.Ordinal).Skip(Keep))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
                // Beim nächsten Mal erneut versuchen.
            }
        }
    }

    [GeneratedRegex(@"^vor-(?<occasion>update|wiederherstellung)-(?<time>\d{4}-\d{2}-\d{2}_\d{6})$")]
    private static partial Regex LegacyName();
}
