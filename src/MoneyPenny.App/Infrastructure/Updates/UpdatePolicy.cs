namespace MoneyPenny.App.Infrastructure.Updates;

public enum StartupUpdateAction
{
    /// <summary>Nichts tun: abgelehnt, nach einmaligem Hinweis unentschieden oder heute schon gefragt.</summary>
    None,

    /// <summary>Einmalig fragen, ob MoneyPenny nach Updates suchen darf.</summary>
    AskConsent,

    /// <summary>Bei GitHub nachsehen.</summary>
    Check,
}

/// <summary>Wann beim Start gefragt oder geprüft wird und wann eine neue Version gemeldet wird – reine Logik ohne Netz.</summary>
public static class UpdatePolicy
{
    /// <summary>Höchstens eine automatische Abfrage in diesem Abstand.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    public static StartupUpdateAction OnStartup(AppSettings settings, DateTime now) => settings.UpdateCheckAllowed switch
    {
        null => settings.UpdateConsentAsked ? StartupUpdateAction.None : StartupUpdateAction.AskConsent,
        false => StartupUpdateAction.None,
        true when settings.LastUpdateCheckAt is { } last && now - last < CheckInterval => StartupUpdateAction.None,
        true => StartupUpdateAction.Check,
    };

    /// <summary>
    /// Neue Version melden? Automatisch nur einmal je Version; beim Klick auf „Nach Updates suchen“ immer.
    /// </summary>
    public static bool ShouldNotify(ReleaseInfo? release, string installedVersion, string? notifiedVersion, bool manual) =>
        release is not null
        && UpdateCheck.IsNewer(release.Tag, installedVersion)
        && (manual || UpdateCheck.ParseVersion(notifiedVersion) != release.Version);
}
