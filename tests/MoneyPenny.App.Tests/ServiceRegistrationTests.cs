using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Platform.Logging;

namespace MoneyPenny.App.Tests;

public sealed class ServiceRegistrationTests
{
    /// <summary>
    /// Fängt fehlende Registrierungen (z. B. ein neuer Service, der im Konstruktor eines ViewModels steht, aber nicht
    /// in <see cref="AppServiceRegistration"/>), die sonst erst beim Öffnen der Seite als Absturz auffallen.
    /// </summary>
    [Fact]
    public void Alle_registrierten_Typen_lassen_sich_aus_dem_Container_aufloesen()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Im Host registriert, nicht in AddMoneyPennyApp.
        services.AddSingleton(new FileLoggerProvider(Path.Combine(Path.GetTempPath(), "MoneyPenny.App.Tests")));
        services.AddMoneyPennyApp(new StartupOptions("test.db", null));

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });

        Assert.NotNull(provider);
    }
}
