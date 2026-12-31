using Microsoft.Extensions.Logging.Abstractions;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.App.Tests;

/// <summary>
/// Entsperren mit Windows Hello. Hello wird nur abgeschaltet, wenn die Hinterlegung wirklich wertlos ist – nicht, wenn etwa eine
/// ältere App-Version eine schon aktualisierte Datenbank nicht öffnen kann (so geschehen am 29.11.2026).
/// </summary>
public class LoginViewModelTests
{
    private const string StoredPassword = "hinterlegtes-passwort";

    private sealed class FakeHello(HelloUnlockStatus status) : IHelloVault
    {
        public bool IsEnabled { get; private set; } = true;
        public int DisableCalls { get; private set; }

        public Task<bool> IsHelloSupportedAsync() => Task.FromResult(true);

        public Task<HelloUnlockResult> UnlockAsync() =>
            Task.FromResult(new HelloUnlockResult(status, status == HelloUnlockStatus.Success ? StoredPassword : null));

        public Task DisableAsync()
        {
            DisableCalls++;
            IsEnabled = false;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDatabase(UnlockResult result) : IDatabaseSession
    {
        public string? LastPassword { get; private set; }
        public string DatabasePath => @"C:\Beispiel\moneypenny.db";
        public bool DatabaseExists => true;
        public bool IsUnlocked { get; private set; }
        public string? LastUpdateCopy => null;
        public string? LastRestoreCopy => null;
        public int ResplitReceiptBookings => 0;

        public Task CreateAsync(string password, CancellationToken ct = default) => Task.CompletedTask;

        public Task<UnlockResult> UnlockAsync(string password, CancellationToken ct = default)
        {
            LastPassword = password;
            IsUnlocked = result == UnlockResult.Success;
            return Task.FromResult(result);
        }

        public Task<bool> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default) => Task.FromResult(false);

        public Task<bool> VerifyPasswordAsync(string password, CancellationToken ct = default) =>
            Task.FromResult(result == UnlockResult.Success);
    }

    private static (LoginViewModel Login, FakeHello Hello, FakeDatabase Database, Func<bool> Unlocked) Create(
        HelloUnlockStatus hello, UnlockResult database)
    {
        var fakeHello = new FakeHello(hello);
        var fakeDatabase = new FakeDatabase(database);
        var login = new LoginViewModel(fakeDatabase, fakeHello, NullLogger<LoginViewModel>.Instance);
        var unlocked = false;
        login.Unlocked += () => unlocked = true;
        return (login, fakeHello, fakeDatabase, () => unlocked);
    }

    [Fact]
    public async Task Hello_Success_UnlocksWithStoredPassword()
    {
        var (login, hello, database, unlocked) = Create(HelloUnlockStatus.Success, UnlockResult.Success);

        await login.StartAsync();

        Assert.True(unlocked());
        Assert.Equal(StoredPassword, database.LastPassword);
        Assert.Equal(0, hello.DisableCalls);
        Assert.Null(login.ErrorMessage);
    }

    [Fact]
    public async Task DatabaseOfNewerVersion_KeepsHello_AndShowsTheRealReason()
    {
        var (login, hello, _, unlocked) = Create(HelloUnlockStatus.Success, UnlockResult.CreatedByNewerVersion);

        await login.StartAsync();

        Assert.False(unlocked());
        Assert.Equal(0, hello.DisableCalls);
        Assert.True(login.CanUseHello);
        Assert.Contains("neueren MoneyPenny-Version", login.ErrorMessage);
    }

    [Fact]
    public async Task MissingDatabase_KeepsHello()
    {
        var (login, hello, _, _) = Create(HelloUnlockStatus.Success, UnlockResult.DatabaseMissing);

        await login.StartAsync();

        Assert.Equal(0, hello.DisableCalls);
        Assert.Contains("nicht gefunden", login.ErrorMessage);
    }

    [Theory]
    [InlineData(HelloUnlockStatus.Success, UnlockResult.WrongPassword)] // Passwort inzwischen geändert
    [InlineData(HelloUnlockStatus.KeyMissing, UnlockResult.Success)]    // Hello in Windows zurückgesetzt
    public async Task WorthlessDeposit_DisablesHello(HelloUnlockStatus helloStatus, UnlockResult databaseResult)
    {
        var (login, hello, _, unlocked) = Create(helloStatus, databaseResult);

        await login.StartAsync();

        Assert.False(unlocked());
        Assert.Equal(1, hello.DisableCalls);
        Assert.False(login.CanUseHello);
        Assert.Contains("nicht mehr eingerichtet", login.ErrorMessage);
    }

    [Theory]
    [InlineData(HelloUnlockStatus.Cancelled)]
    [InlineData(HelloUnlockStatus.Unavailable)]
    public async Task CancelledOrUnavailable_KeepsHello(HelloUnlockStatus helloStatus)
    {
        var (login, hello, _, unlocked) = Create(helloStatus, UnlockResult.Success);

        await login.StartAsync();

        Assert.False(unlocked());
        Assert.Equal(0, hello.DisableCalls);
    }

    [Fact]
    public async Task PasswordEntry_ShowsMessage_AndNeverTouchesHello()
    {
        var (login, hello, _, unlocked) = Create(HelloUnlockStatus.Cancelled, UnlockResult.WrongPassword);
        login.Password = "falsch";

        await login.SubmitCommand.ExecuteAsync(null);

        Assert.False(unlocked());
        Assert.Equal("Das Passwort ist falsch.", login.ErrorMessage);
        Assert.Equal("", login.Password);
        Assert.Equal(0, hello.DisableCalls);
    }
}
