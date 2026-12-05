using System.Text.Json;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

/// <summary>
/// Merkt sich je Profil, welche Spaltenzuordnung der Nutzer für eine bestimmte Kopfzeile bestätigt hat.
/// Banken ändern ihre Kopfzeilen gelegentlich; eine neue Kopfzeile muss deshalb einmal bestätigt werden.
/// </summary>
public static class ConfirmedMappings
{
    private sealed record Entry(string Header, CsvColumns Columns, DateTime ConfirmedAt);

    /// <summary>Normalisierte Kopfzeile als Schlüssel (Groß-/Kleinschreibung und Leerraum egal).</summary>
    public static string Signature(IReadOnlyList<string> header) =>
        string.Join('\u001F', header.Select(h => h.Trim().ToUpperInvariant()));

    public static CsvColumns? Find(ImportProfile profile, IReadOnlyList<string> header)
    {
        var signature = Signature(header);
        return Read(profile).FirstOrDefault(e => e.Header == signature)?.Columns;
    }

    public static void Confirm(ImportProfile profile, IReadOnlyList<string> header, CsvColumns columns)
    {
        var signature = Signature(header);
        var entries = Read(profile).Where(e => e.Header != signature).ToList();
        entries.Add(new Entry(signature, columns, DateTime.Now));
        profile.ConfirmedMappings = JsonSerializer.Serialize(entries);
    }

    private static List<Entry> Read(ImportProfile profile)
    {
        try
        {
            return JsonSerializer.Deserialize<List<Entry>>(profile.ConfirmedMappings) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
