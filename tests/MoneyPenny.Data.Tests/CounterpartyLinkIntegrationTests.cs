using MoneyPenny.Application.Counterparties;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Data.Tests;

public class CounterpartyLinkIntegrationTests
{
    [Fact]
    public async Task Save_StoresNormalizedUrl_AndFindsItForOtherSpellings()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new CounterpartyLinkService(db.Factory);

        await service.SaveAsync("Beispiel Shop GmbH", "shop.example.de/konto");

        Assert.Equal("https://shop.example.de/konto", await service.GetUrlAsync("  BEISPIEL  SHOP gmbh"));
        Assert.Null(await service.GetUrlAsync("Anderer Händler"));
    }

    [Fact]
    public async Task Save_OverwritesExistingUrl_AndEmptyInputRemovesIt()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new CounterpartyLinkService(db.Factory);

        await service.SaveAsync("Beispiel Shop GmbH", "https://alt.example.de");
        await service.SaveAsync("Beispiel Shop GmbH", "https://neu.example.de");
        Assert.Equal("https://neu.example.de/", await service.GetUrlAsync("Beispiel Shop GmbH"));

        await service.SaveAsync("Beispiel Shop GmbH", " ");
        Assert.Null(await service.GetUrlAsync("Beispiel Shop GmbH"));
    }

    [Fact]
    public async Task Save_RejectsInvalidUrlAndMissingCounterparty()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new CounterpartyLinkService(db.Factory);

        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync("Beispiel Shop GmbH", "kein url"));
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync("  ", "https://shop.example.de"));
    }
}
