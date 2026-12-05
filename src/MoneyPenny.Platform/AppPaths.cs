namespace MoneyPenny.Platform;

/// <summary>Speicherorte unter <c>%LOCALAPPDATA%\MoneyPenny</c> – gemeinsam für App und MCP-Server.</summary>
public static class AppPaths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MoneyPenny");

    public static string DefaultDatabasePath => Path.Combine(DataFolder, "moneypenny.db");
    public static string SettingsPath => Path.Combine(DataFolder, "settings.json");
    public static string LogFolder => Path.Combine(DataFolder, "logs");
}
