using MoneyPenny.Domain.Counterparties;

namespace MoneyPenny.Domain.Tests;

public class CounterpartyWebTests
{
    [Fact]
    public void KeyOf_IgnoresCaseAndSurplusWhitespace()
    {
        Assert.Equal(CounterpartyWeb.KeyOf("Beispiel Shop GmbH"), CounterpartyWeb.KeyOf("  beispiel   shop gmbh "));
    }

    [Theory]
    [InlineData("shop.example.de", "https://shop.example.de/")]
    [InlineData("  https://shop.example.de/konto/bestellungen ", "https://shop.example.de/konto/bestellungen")]
    [InlineData("http://shop.example.de", "http://shop.example.de/")]
    public void TryNormalizeUrl_AcceptsAndCompletesAddresses(string input, string expected)
    {
        Assert.True(CounterpartyWeb.TryNormalizeUrl(input, out var url));
        Assert.Equal(expected, url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("kein url")]
    [InlineData("localhost")]
    [InlineData("ftp://shop.example.de")]
    [InlineData("javascript:alert(1)")]
    public void TryNormalizeUrl_RejectsInvalidInput(string? input)
    {
        Assert.False(CounterpartyWeb.TryNormalizeUrl(input, out var url));
        Assert.Equal("", url);
    }

    [Fact]
    public void SearchUrl_EncodesCounterpartyForGoogle()
    {
        Assert.Equal("https://www.google.com/search?q=M%C3%BCller%20%26%20S%C3%B6hne", CounterpartyWeb.SearchUrl("Müller & Söhne", "egal"));
    }

    [Fact]
    public void SearchUrl_FallsBackToShortenedPurpose()
    {
        var url = CounterpartyWeb.SearchUrl(" ", new string('a', 100));

        Assert.Equal("https://www.google.com/search?q=" + new string('a', 60), url);
    }

    [Fact]
    public void SearchUrl_IsNullWithoutAnyText()
    {
        Assert.Null(CounterpartyWeb.SearchUrl(null, " "));
    }
}
