using System.Reflection;

namespace MoneyPenny.App.Infrastructure;

public static class AppVersion
{
    private static readonly Assembly App = typeof(AppVersion).Assembly;

    /// <summary>Kurzform für die Anzeige, z. B. "0.4.1".</summary>
    public static string Short => App.GetName().Version?.ToString(3) ?? "";

    /// <summary>Mit Commit-Kennung, z. B. "0.4.1+b46d5f1" – damit ein Protokoll eindeutig einem Stand zugeordnet werden kann.</summary>
    public static string Text
    {
        get
        {
            var full = App.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Short;
            var plus = full.IndexOf('+');
            return plus < 0 || full.Length < plus + 8 ? full : full[..(plus + 8)];
        }
    }
}
