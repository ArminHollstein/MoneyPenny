using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Platform.Security;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Windows Hello mit vorgegebenen Antworten; zählt die Dialoge und kann einen Aufruf anhalten.</summary>
internal sealed class FakeHelloVault : IHelloVault
{
    public const string TestPassword = "geheim-4711-passwort";

    private readonly Queue<HelloUnlockResult> _results = new();

    public bool IsEnabled { get; set; } = true;
    public bool IsSupported { get; set; } = true;
    public COMException? Throws { get; set; }

    /// <summary>Hält <see cref="UnlockAsync"/> an, bis der Test sie freigibt (für gleichzeitige Aufrufe).</summary>
    public TaskCompletionSource? Gate { get; set; }

    public int UnlockCalls { get; private set; }

    /// <summary>Antworten in der Reihenfolge der Aufrufe; ist die Liste leer, gilt Erfolg mit dem Testpasswort.</summary>
    public FakeHelloVault Returns(params HelloUnlockResult[] results)
    {
        foreach (var result in results)
        {
            _results.Enqueue(result);
        }
        return this;
    }

    public Task<bool> IsHelloSupportedAsync() => Task.FromResult(IsSupported);

    public async Task<HelloUnlockResult> UnlockAsync()
    {
        UnlockCalls++;
        if (Gate is not null)
        {
            await Gate.Task;
        }
        if (Throws is not null)
        {
            throw Throws;
        }
        return _results.Count > 0 ? _results.Dequeue() : new HelloUnlockResult(HelloUnlockStatus.Success, TestPassword);
    }

    public Task DisableAsync()
    {
        IsEnabled = false;
        return Task.CompletedTask;
    }
}

/// <summary>Datenbank-Sitzung mit vorgegebenem Ergebnis.</summary>
internal sealed class FakeReadOnlySession(UnlockResult result) : IReadOnlyDatabaseSession
{
    public int OpenCalls { get; private set; }
    public string? LastPassword { get; private set; }

    public Task<UnlockResult> OpenReadOnlyAsync(string password, CancellationToken ct = default)
    {
        OpenCalls++;
        LastPassword = password;
        return Task.FromResult(result);
    }
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Add(formatter(state, exception) + exception);
}

/// <summary>Feste Uhr, damit „heute“ in den Tests nicht davonläuft.</summary>
internal sealed class FixedTimeProvider(DateOnly today) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
