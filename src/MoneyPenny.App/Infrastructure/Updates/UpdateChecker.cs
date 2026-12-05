using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MoneyPenny.App.Infrastructure.Updates;

/// <summary>
/// Sucht nach einer neuen Version – beim Start nur mit Einwilligung und höchstens einmal am Tag, über „Nach Updates suchen“
/// sofort. Meldungen landen in der Glocke; „Herunterladen“ öffnet die Release-Seite, installiert wird nichts automatisch.
/// </summary>
public sealed class UpdateChecker(AppSettingsStore settings, GitHubReleaseSource source, DialogService dialogs, ILogger<UpdateChecker> log)
{
    /// <summary>Beim Start: einmalig um Einwilligung bitten oder, falls erlaubt, nachsehen. Scheitert nie sichtbar.</summary>
    public async Task CheckOnStartupAsync()
    {
        switch (UpdatePolicy.OnStartup(settings.Current, DateTime.Now))
        {
            case StartupUpdateAction.AskConsent:
                AskConsent();
                break;
            case StartupUpdateAction.Check:
                await CheckAsync(manual: false);
                break;
        }
    }

    /// <summary>Knopf „Nach Updates suchen“: prüft sofort und meldet auch „aktuell“ oder einen Fehler.</summary>
    public Task CheckNowAsync() => CheckAsync(manual: true);

    private void AskConsent()
    {
        settings.Current.UpdateConsentAsked = true;
        settings.Save();
        dialogs.ShowInfo("Nach Updates suchen?",
            "MoneyPenny kann beim Start bei GitHub nachsehen, ob es eine neue Version gibt. Dabei gehen nur die Anfrage und die "
            + "Programmversion an GitHub, keine deiner Daten. Später änderbar unter Einstellungen → Sicherheit.",
            new MessageAction("Erlauben", AllowAndCheckAsync));
    }

    private async Task AllowAndCheckAsync()
    {
        settings.Current.UpdateCheckAllowed = true;
        settings.Save();
        await CheckAsync(manual: false);
    }

    private async Task CheckAsync(bool manual)
    {
        ReleaseInfo? release;
        try
        {
            release = await source.GetLatestAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning(ex, "Update-Prüfung fehlgeschlagen");
            if (manual)
            {
                dialogs.ShowWarning("Update-Prüfung nicht möglich", "GitHub ist gerade nicht erreichbar. Später noch einmal versuchen.");
            }
            return;
        }

        settings.Current.LastUpdateCheckAt = DateTime.Now;
        if (UpdatePolicy.ShouldNotify(release, AppVersion.Short, settings.Current.NotifiedVersion, manual))
        {
            settings.Current.NotifiedVersion = release!.Version.ToString();
            ShowNewVersion(release);
        }
        else if (manual)
        {
            dialogs.ShowSuccess($"MoneyPenny ist aktuell ({AppVersion.Short}).");
        }
        settings.Save();
    }

    private void ShowNewVersion(ReleaseInfo release) =>
        dialogs.ShowInfo($"Neue Version {release.Version}",
            $"MoneyPenny {release.Version} ist verfügbar (installiert: {AppVersion.Short}). „Herunterladen“ öffnet die Release-Seite; "
            + "dort die Setup.exe laden und über die installierte Version installieren – die Daten bleiben erhalten.",
            new MessageAction("Herunterladen", () =>
            {
                Browser.Open(release.PageUrl.AbsoluteUri);
                return Task.CompletedTask;
            }));
}
