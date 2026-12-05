using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace MoneyPenny.App.Infrastructure.Updates;

/// <summary>
/// Fragt bei GitHub nach dem neuesten veröffentlichten Release (ohne Entwürfe und Vorabversionen). Übertragen werden nur die
/// Anfrage selbst und der User-Agent mit der Programmversion – keine Daten aus MoneyPenny.
/// </summary>
public sealed class GitHubReleaseSource(HttpClient http)
{
    public const string Repository = "ArminHollstein/MoneyPenny";

    public static readonly Uri LatestReleaseApi = new($"https://api.github.com/repos/{Repository}/releases/latest");

    /// <summary>Übersicht aller Releases – Rückfall, wenn die Antwort keinen brauchbaren Link enthält.</summary>
    public static readonly Uri ReleasesPage = new($"https://github.com/{Repository}/releases");

    /// <summary>Kurzer Timeout, damit eine langsame Verbindung den Start nicht aufhält; GitHub verlangt einen User-Agent.</summary>
    public static HttpClient CreateHttpClient(string appVersion)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"MoneyPenny/{appVersion}");
        return http;
    }

    /// <summary>
    /// Neuestes Release; <c>null</c>, wenn es noch keins gibt oder der Tag keine Version ist. Andere Fehler (offline, Limit
    /// überschritten) werfen eine <see cref="HttpRequestException"/> bzw. bei Zeitüberschreitung eine
    /// <see cref="TaskCanceledException"/>.
    /// </summary>
    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();

        var release = await response.Content.ReadFromJsonAsync<ReleaseResponse>(ct);
        if (release?.TagName is not { } tag || UpdateCheck.ParseVersion(tag) is not { } version)
        {
            return null;
        }
        return new ReleaseInfo(version, tag, SafePageUrl(release.HtmlUrl), release.PublishedAt);
    }

    /// <summary>Nur Links auf github.com per HTTPS werden geöffnet; alles andere führt zur Release-Übersicht.</summary>
    private static Uri SafePageUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com"
            ? uri
            : ReleasesPage;

    private sealed record ReleaseResponse(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl,
        [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt);
}
