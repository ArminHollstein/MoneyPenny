using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen sind erfunden.</summary>
public sealed class PseudonymRegistryTests
{
    [Fact]
    public void NewNames_GetConsecutiveNumbersInOrderOfAppearance()
    {
        var registry = new PseudonymRegistry();

        Assert.Equal("Gegenseite #1", registry.For("Max Mustermann"));
        Assert.Equal("Gegenseite #2", registry.For("Erika Musterfrau"));
        Assert.Equal("Gegenseite #3", registry.For("Hans Beispiel"));
    }

    [Fact]
    public void SameName_ReturnsSamePseudonym()
    {
        var registry = new PseudonymRegistry();

        var first = registry.For("Max Mustermann");
        registry.For("Erika Musterfrau");

        Assert.Equal(first, registry.For("Max Mustermann"));
    }

    [Theory]
    [InlineData("MAX MUSTERMANN")]
    [InlineData("max mustermann")]
    [InlineData("  Max   Mustermann ")]
    public void CaseAndWhitespace_DoNotCreateNewPseudonyms(string spelling)
    {
        var registry = new PseudonymRegistry();
        var original = registry.For("Max Mustermann");

        Assert.Equal(original, registry.For(spelling));
        Assert.Equal("Gegenseite #2", registry.For("Erika Musterfrau"));
    }

    [Fact]
    public void DifferentOrderOfNameParts_AreDifferentPeopleToTheRegistry()
    {
        var registry = new PseudonymRegistry();

        Assert.NotEqual(registry.For("Max Mustermann"), registry.For("Mustermann, Max"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyName_GetsNoPseudonym_AndConsumesNoNumber(string name)
    {
        var registry = new PseudonymRegistry();

        Assert.Equal("(ohne Namen)", registry.For(name));
        Assert.Equal("Gegenseite #1", registry.For("Max Mustermann"));
    }

    [Fact]
    public void NewRegistry_StartsAgainAtOne() =>
        Assert.Equal("Gegenseite #1", new PseudonymRegistry().For("Max Mustermann"));

    [Fact]
    public async Task ParallelCalls_AssignEachNameExactlyOneUniqueNumber()
    {
        var registry = new PseudonymRegistry();
        var names = Enumerable.Range(0, 50).Select(i => $"Person {i}").ToArray();

        var results = await Task.WhenAll(Enumerable.Range(0, 400)
            .Select(i => Task.Run(() => (Name: names[i % names.Length], Pseudonym: registry.For(names[i % names.Length])))));

        var byName = results.GroupBy(r => r.Name).ToList();
        Assert.All(byName, g => Assert.Single(g.Select(r => r.Pseudonym).Distinct()));
        Assert.Equal(names.Length, byName.Select(g => g.First().Pseudonym).Distinct().Count());
    }
}
