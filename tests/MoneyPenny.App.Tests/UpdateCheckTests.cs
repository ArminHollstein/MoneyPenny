using System.Net;
using System.Net.Http;
using System.Text;
using MoneyPenny.App.Infrastructure.Updates;

namespace MoneyPenny.App.Tests;

public class UpdateCheckTests
{
    [Theory]
    [InlineData("v0.6.0", "0.5.0", true)]
    [InlineData("v0.5.1", "0.5.0", true)]
    [InlineData("v1.0", "0.9.9", true)]
    [InlineData("v0.5.0", "0.5.0", false)]
    [InlineData("0.5", "0.5.0", false)]
    [InlineData("v0.4.9", "0.5.0", false)]
    [InlineData("v0.6.0-beta", "0.5.0", false)]
    [InlineData("neu", "0.5.0", false)]
    [InlineData(null, "0.5.0", false)]
    [InlineData("v0.6.0", "", false)]
    public void IsNewer_ComparesVersions_AndIgnoresInvalidTags(string? tag, string installed, bool expected) =>
        Assert.Equal(expected, UpdateCheck.IsNewer(tag, installed));

    [Fact]
    public async Task GetLatest_ReadsTagLinkAndDate()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"tag_name":"v0.6.0","html_url":"https://github.com/ArminHollstein/MoneyPenny/releases/tag/v0.6.0","published_at":"2026-12-20T10:00:00Z","body":"x"}""");

        var release = await new GitHubReleaseSource(new HttpClient(handler)).GetLatestAsync();

        Assert.Equal(new ReleaseInfo(new Version(0, 6, 0), "v0.6.0",
            new Uri("https://github.com/ArminHollstein/MoneyPenny/releases/tag/v0.6.0"), new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero)),
            release);
        Assert.Equal(GitHubReleaseSource.LatestReleaseApi, handler.Request!.RequestUri);
        Assert.Contains("application/vnd.github+json", handler.Request.Headers.Accept.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLatest_WithoutAnyRelease_ReturnsNull()
    {
        var release = await new GitHubReleaseSource(new HttpClient(new StubHandler(HttpStatusCode.NotFound, "{}"))).GetLatestAsync();

        Assert.Null(release);
    }

    [Fact]
    public async Task GetLatest_LinkOutsideGitHub_FallsBackToReleasesPage()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"tag_name":"v0.6.0","html_url":"http://example.com/setup.exe"}""");

        var release = await new GitHubReleaseSource(new HttpClient(handler)).GetLatestAsync();

        Assert.Equal(GitHubReleaseSource.ReleasesPage, release!.PageUrl);
    }

    [Fact]
    public async Task GetLatest_RateLimited_Throws()
    {
        var source = new GitHubReleaseSource(new HttpClient(new StubHandler(HttpStatusCode.Forbidden, "{}")));

        await Assert.ThrowsAsync<HttpRequestException>(() => source.GetLatestAsync());
    }

    private sealed class StubHandler(HttpStatusCode status, string json) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
