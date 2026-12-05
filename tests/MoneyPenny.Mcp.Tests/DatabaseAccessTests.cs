using System.Runtime.InteropServices;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.Mcp.Tests;

public sealed class DatabaseAccessTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"moneypenny-mcp-test-{Guid.NewGuid():N}.db");

    public DatabaseAccessTests() => File.WriteAllText(_file, "x");

    public void Dispose() => File.Delete(_file);

    private static HelloUnlockResult Cancelled => new(HelloUnlockStatus.Cancelled);

    private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private (DatabaseAccess Access, ListLogger<DatabaseAccess> Log) Create(
        FakeHelloVault hello, FakeReadOnlySession session, string? databasePath = null)
    {
        var log = new ListLogger<DatabaseAccess>();
        return (new DatabaseAccess(hello, session, new DatabaseOptions { DatabasePath = databasePath ?? _file }, log), log);
    }

    [Fact]
    public async Task FirstCall_UnlocksOnce_FurtherCallsReuseTheOpenDatabase()
    {
        var hello = new FakeHelloVault();
        var session = new FakeReadOnlySession(UnlockResult.Success);
        var (access, _) = Create(hello, session);

        await access.EnsureOpenAsync();
        await access.EnsureOpenAsync();
        await access.EnsureOpenAsync();

        Assert.Equal(1, hello.UnlockCalls);
        Assert.Equal(1, session.OpenCalls);
        Assert.Equal(FakeHelloVault.TestPassword, session.LastPassword);
    }

    [Fact]
    public async Task CancelledHello_FailsWithMessage_AndNextCallAsksAgain()
    {
        var hello = new FakeHelloVault().Returns(Cancelled);
        var session = new FakeReadOnlySession(UnlockResult.Success);
        var (access, _) = Create(hello, session);

        var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());
        Assert.Contains("abgebrochen", error.Message);
        Assert.Equal(0, session.OpenCalls);

        await access.EnsureOpenAsync();

        Assert.Equal(2, hello.UnlockCalls);
        Assert.Equal(1, session.OpenCalls);
    }

    [Fact]
    public async Task ConcurrentCalls_ShareOneHelloDialog()
    {
        var hello = new FakeHelloVault { Gate = NewGate() };
        var session = new FakeReadOnlySession(UnlockResult.Success);
        var (access, _) = Create(hello, session);

        var calls = Enumerable.Range(0, 5).Select(_ => access.EnsureOpenAsync()).ToList();
        hello.Gate.SetResult();
        await Task.WhenAll(calls);

        Assert.Equal(1, hello.UnlockCalls);
        Assert.Equal(1, session.OpenCalls);
    }

    [Fact]
    public async Task ConcurrentCalls_AllFailWhenHelloIsCancelled_AndLaterCallRetries()
    {
        var gate = NewGate();
        var hello = new FakeHelloVault { Gate = gate }.Returns(Cancelled);
        var (access, _) = Create(hello, new FakeReadOnlySession(UnlockResult.Success));

        var calls = Enumerable.Range(0, 3).Select(_ => access.EnsureOpenAsync()).ToList();
        gate.SetResult();

        foreach (var call in calls)
        {
            await Assert.ThrowsAsync<DatabaseUnavailableException>(() => call);
        }
        Assert.Equal(1, hello.UnlockCalls);

        await access.EnsureOpenAsync();
        Assert.Equal(2, hello.UnlockCalls);
    }

    [Fact]
    public async Task CallerCancellation_DoesNotAbortTheAttemptForOthers()
    {
        var hello = new FakeHelloVault { Gate = NewGate() };
        var (access, _) = Create(hello, new FakeReadOnlySession(UnlockResult.Success));
        using var cancel = new CancellationTokenSource();

        var impatient = access.EnsureOpenAsync(cancel.Token);
        var patient = access.EnsureOpenAsync();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient);
        hello.Gate.SetResult();
        await patient;

        Assert.Equal(1, hello.UnlockCalls);
    }

    [Theory]
    [InlineData(UnlockResult.WrongPassword, "passt nicht mehr")]
    [InlineData(UnlockResult.CreatedByNewerVersion, "neueren")]
    [InlineData(UnlockResult.RequiresUpdate, "MoneyPenny einmal starten")]
    [InlineData(UnlockResult.DatabaseMissing, "nicht gefunden")]
    public async Task DatabaseRejected_ReportsReason(UnlockResult result, string expectedText)
    {
        var (access, _) = Create(new FakeHelloVault(), new FakeReadOnlySession(result));

        var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());

        Assert.Contains(expectedText, error.Message);
    }

    [Fact]
    public async Task MissingDatabaseFile_FailsBeforeHello()
    {
        var hello = new FakeHelloVault();
        var (access, _) = Create(hello, new FakeReadOnlySession(UnlockResult.Success), Path.Combine(Path.GetTempPath(), "gibt-es-nicht.db"));

        var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());

        Assert.Contains("nicht gefunden", error.Message);
        Assert.Equal(0, hello.UnlockCalls);
    }

    [Fact]
    public async Task HelloNotSupportedOrNotSetUp_ExplainsWhatToDo()
    {
        var (notSupported, _) = Create(new FakeHelloVault { IsSupported = false }, new FakeReadOnlySession(UnlockResult.Success));
        var (notSetUp, _) = Create(new FakeHelloVault { IsEnabled = false }, new FakeReadOnlySession(UnlockResult.Success));

        var first = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => notSupported.EnsureOpenAsync());
        var second = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => notSetUp.EnsureOpenAsync());

        Assert.Contains("auf diesem PC nicht eingerichtet", first.Message);
        Assert.Contains("Einstellungen › Sicherheit", second.Message);
    }

    [Fact]
    public async Task HelloKeyMissing_AsksToSetUpAgain()
    {
        var hello = new FakeHelloVault().Returns(new HelloUnlockResult(HelloUnlockStatus.KeyMissing));
        var (access, _) = Create(hello, new FakeReadOnlySession(UnlockResult.Success));

        var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());

        Assert.Contains("neu einrichten", error.Message);
    }

    [Fact]
    public async Task ComException_FromHello_BecomesAMessageInsteadOfACrash()
    {
        var hello = new FakeHelloVault { Throws = new COMException("per Richtlinie gesperrt", unchecked((int)0x80070005)) };
        var (access, _) = Create(hello, new FakeReadOnlySession(UnlockResult.Success));

        var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());

        Assert.Contains("nicht nutzbar", error.Message);
    }

    /// <summary>Meldungen gehen an das Modell (Cloud), das Log liegt im Benutzerprofil: weder Passwort noch Pfad gehören hinein.</summary>
    [Fact]
    public async Task MessagesNeverContainPasswordOrPath_AndLogNeverContainsPassword()
    {
        var failures = new[]
        {
            (Hello: new FakeHelloVault().Returns(Cancelled), Result: UnlockResult.Success),
            (Hello: new FakeHelloVault(), Result: UnlockResult.WrongPassword),
            (Hello: new FakeHelloVault(), Result: UnlockResult.RequiresUpdate),
            (Hello: new FakeHelloVault(), Result: UnlockResult.DatabaseMissing),
        };

        foreach (var (hello, result) in failures)
        {
            var (access, log) = Create(hello, new FakeReadOnlySession(result));
            var error = await Assert.ThrowsAsync<DatabaseUnavailableException>(() => access.EnsureOpenAsync());

            Assert.DoesNotContain(FakeHelloVault.TestPassword, error.Message);
            Assert.DoesNotContain(Path.GetTempPath(), error.Message);
            Assert.DoesNotContain(FakeHelloVault.TestPassword, string.Join('\n', log.Messages));
        }

        var (successful, successLog) = Create(new FakeHelloVault(), new FakeReadOnlySession(UnlockResult.Success));
        await successful.EnsureOpenAsync();
        Assert.DoesNotContain(FakeHelloVault.TestPassword, string.Join('\n', successLog.Messages));
    }
}
