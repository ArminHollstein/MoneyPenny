using System.IO;
using MoneyPenny.Application.Receipts;

namespace MoneyPenny.App.Infrastructure.Receipts;

/// <summary>Ergebnis einer Ordnersuche: neue Bon-Dateien und ob Dateien noch nicht lesbar waren (später erneut versuchen).</summary>
public sealed record FolderScanResult(IReadOnlyList<string> NewFiles, bool HasUnreadableFiles);

/// <summary>
/// Sucht im Bon-Ordner Fotos und PDFs, die noch nicht übernommen oder ignoriert wurden – erkannt am Inhalt, nicht am Namen.
/// Unterordner zählen nicht. Hashes merkt sich die Suche je Datei (Pfad, Größe, Änderungszeit), damit unveränderte Dateien
/// nicht bei jeder Suche neu gelesen werden; bei OneDrive würde das jedes Mal einen Download auslösen.
/// </summary>
public sealed class ReceiptFolderScan
{
    public static readonly IReadOnlySet<string> Extensions =
        new HashSet<string>([".jpg", ".jpeg", ".png", ".heic", ".heif", ".pdf"], StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<(string Path, long Length, DateTime Written), string> _hashes = [];

    public async Task<FolderScanResult> FindNewAsync(string folder, IReadOnlySet<string> knownHashes, CancellationToken ct = default)
    {
        if (!Directory.Exists(folder))
        {
            return new FolderScanResult([], false);
        }

        var result = new List<string>();
        var unreadable = false;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles().Where(IsCandidate).OrderBy(f => f.LastWriteTimeUtc))
        {
            ct.ThrowIfCancellationRequested();
            if (await HashAsync(file, ct) is not { } hash)
            {
                unreadable = true;
            }
            else if (!knownHashes.Contains(hash))
            {
                result.Add(file.FullName);
            }
        }
        return new FolderScanResult(result, unreadable);
    }

    private static bool IsCandidate(FileInfo file) =>
        Extensions.Contains(file.Extension) && !file.Attributes.HasFlag(FileAttributes.Hidden) && !file.Attributes.HasFlag(FileAttributes.System);

    /// <summary>Noch gesperrt (wird gerade geschrieben oder von OneDrive geladen): <c>null</c>, später erneut versuchen.</summary>
    private async Task<string?> HashAsync(FileInfo file, CancellationToken ct)
    {
        var key = (file.FullName, file.Length, file.LastWriteTimeUtc);
        if (_hashes.TryGetValue(key, out var cached))
        {
            return cached;
        }
        try
        {
            var hash = ReceiptFileHash.Of(await File.ReadAllBytesAsync(file.FullName, ct));
            _hashes[key] = hash;
            return hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
