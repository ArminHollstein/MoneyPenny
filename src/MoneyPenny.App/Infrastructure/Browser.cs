using System.Diagnostics;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Öffnet eine Webadresse im Standard-Browser.</summary>
public static class Browser
{
    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
