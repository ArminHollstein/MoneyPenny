using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Updates;

namespace MoneyPenny.App.Tests;

public class UpdatePolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 9, 0, 0);

    private static readonly ReleaseInfo Release = new(new Version(0, 6, 0), "v0.6.0",
        new Uri("https://github.com/ArminHollstein/MoneyPenny/releases/tag/v0.6.0"), null);

    [Fact]
    public void OnStartup_NotYetAsked_AsksOnce()
    {
        Assert.Equal(StartupUpdateAction.AskConsent, UpdatePolicy.OnStartup(new AppSettings(), Now));
        Assert.Equal(StartupUpdateAction.None, UpdatePolicy.OnStartup(new AppSettings { UpdateConsentAsked = true }, Now));
    }

    [Fact]
    public void OnStartup_Declined_NeverChecks() =>
        Assert.Equal(StartupUpdateAction.None, UpdatePolicy.OnStartup(new AppSettings { UpdateCheckAllowed = false }, Now));

    [Theory]
    [InlineData(null, StartupUpdateAction.Check)]
    [InlineData(2, StartupUpdateAction.None)]
    [InlineData(23, StartupUpdateAction.None)]
    [InlineData(25, StartupUpdateAction.Check)]
    public void OnStartup_Allowed_ChecksAtMostOncePerDay(int? hoursSinceLastCheck, StartupUpdateAction expected)
    {
        var settings = new AppSettings
        {
            UpdateCheckAllowed = true,
            LastUpdateCheckAt = hoursSinceLastCheck is { } hours ? Now.AddHours(-hours) : null,
        };

        Assert.Equal(expected, UpdatePolicy.OnStartup(settings, Now));
    }

    [Theory]
    [InlineData("0.5.0", null, false, true)]
    [InlineData("0.5.0", "0.5.1", false, true)]
    [InlineData("0.5.0", "0.6.0", false, false)]
    [InlineData("0.5.0", "0.6.0", true, true)]
    [InlineData("0.6.0", null, true, false)]
    [InlineData("0.7.0", null, false, false)]
    public void ShouldNotify_OncePerVersion_UnlessCheckedByHand(string installed, string? notified, bool manual, bool expected) =>
        Assert.Equal(expected, UpdatePolicy.ShouldNotify(Release, installed, notified, manual));

    [Fact]
    public void ShouldNotify_WithoutRelease_IsFalse() =>
        Assert.False(UpdatePolicy.ShouldNotify(null, "0.5.0", null, manual: true));
}
