using System.Diagnostics;
using System.IO;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Datei, die <c>build/publish.ps1</c> neben die Exe legt und Zip und Installer mitnehmen. Beim Start aus Visual Studio fehlt
/// sie meist.
/// </summary>
public sealed class BundledFile(string fileName)
{
    public string FileName { get; } = fileName;

    public string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    /// <summary>Öffnet die Datei im Standardprogramm; <c>false</c>, wenn sie nicht neben der Exe liegt.</summary>
    public bool TryOpen()
    {
        if (!File.Exists(FilePath))
        {
            return false;
        }
        Process.Start(new ProcessStartInfo(FilePath) { UseShellExecute = true });
        return true;
    }
}

/// <summary>Die Bedienungsanleitung als PDF neben der Exe.</summary>
public static class UserManual
{
    private static readonly BundledFile File = new("Bedienungsanleitung.pdf");

    public static string FileName => File.FileName;

    public static string FilePath => File.FilePath;

    public static bool TryOpen() => File.TryOpen();
}

/// <summary>Lizenzen und Hinweise der mitgelieferten Bibliotheken (<c>build/make-third-party-notices.ps1</c>).</summary>
public static class ThirdPartyNotices
{
    private static readonly BundledFile File = new("THIRD-PARTY-NOTICES.txt");

    public static string FileName => File.FileName;

    public static bool TryOpen() => File.TryOpen();
}
