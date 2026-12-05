using System.Diagnostics;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Startet MoneyPenny mit derselben Datenbank neu, z. B. nach dem Einspielen eines Backups.</summary>
public static class AppRestart
{
    /// <param name="restoredSafetyCopy">Nach dem Einspielen eines Backups: Sicherheitskopie des vorherigen Stands für die Bestätigung.</param>
    public static void Restart(string databasePath, string? restoredSafetyCopy = null)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, ArgumentList = { "--db", databasePath } };
        if (restoredSafetyCopy is not null)
        {
            start.ArgumentList.Add("--restored");
            start.ArgumentList.Add(restoredSafetyCopy);
        }
        Process.Start(start);
        System.Windows.Application.Current.Shutdown();
    }
}
