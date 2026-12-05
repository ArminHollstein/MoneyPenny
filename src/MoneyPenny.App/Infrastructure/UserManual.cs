using System.Diagnostics;
using System.IO;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Die Bedienungsanleitung als PDF neben der Exe – <c>build/publish.ps1</c> legt sie dort ab, Zip und Installer nehmen sie mit.
/// Beim Start aus Visual Studio fehlt sie meist.
/// </summary>
public static class UserManual
{
    public const string FileName = "Bedienungsanleitung.pdf";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    /// <summary>Öffnet die PDF im Standardprogramm; <c>false</c>, wenn sie nicht neben der Exe liegt.</summary>
    public static bool TryOpen()
    {
        if (!File.Exists(FilePath))
        {
            return false;
        }
        Process.Start(new ProcessStartInfo(FilePath) { UseShellExecute = true });
        return true;
    }
}
