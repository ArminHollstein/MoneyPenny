namespace MoneyPenny.App.Infrastructure.Updates;

/// <summary>Neuestes veröffentlichtes Release: Version, Tag wie auf GitHub (z. B. „v0.6.0“) und Link zur Release-Seite.</summary>
public sealed record ReleaseInfo(Version Version, string Tag, Uri PageUrl, DateTimeOffset? PublishedAt);

/// <summary>Versionsvergleich zwischen installierter Version und Release-Tag – reine Logik ohne Netz.</summary>
public static class UpdateCheck
{
    /// <summary>
    /// "v0.6.0", "0.6" oder "0.6.0" → 0.6.0; <c>null</c> bei allem anderen, auch Vorabversionen wie "0.6.0-beta".
    /// Fehlende Stellen gelten als 0, damit "0.6" und "0.6.0" gleich sind.
    /// </summary>
    public static Version? ParseVersion(string? text)
    {
        var trimmed = text?.Trim().TrimStart('v', 'V');
        if (string.IsNullOrEmpty(trimmed) || !Version.TryParse(trimmed, out var version))
        {
            return null;
        }
        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }

    /// <summary>Ist das Release neuer als die installierte Version? Ungültige Angaben gelten nie als neuer.</summary>
    public static bool IsNewer(string? releaseTag, string installedVersion) =>
        ParseVersion(releaseTag) is { } release && ParseVersion(installedVersion) is { } installed && release > installed;
}
