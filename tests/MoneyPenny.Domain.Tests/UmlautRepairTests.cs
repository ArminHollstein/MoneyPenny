using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Domain.Tests;

public class UmlautRepairTests
{
    private const char X = '�';

    [Fact]
    public void Analyze_ListsDamagedWordsWithCountsAndVocabularySuggestions()
    {
        var damaged = UmlautRepair.Analyze(
            [$"B{X}ckerei M{X}ller", $"M{X}ller GmbH", "ohne Schaden"],
            ["Bäckerei Müller", "Müller", "Möller"]);

        Assert.Equal([($"M{X}ller", 2, "Müller"), ($"B{X}ckerei", 1, "Bäckerei")],
            damaged.Select(d => (d.Word, d.Count, d.Suggestion)));
    }

    [Fact]
    public void Suggest_FallsBackToCommonWordsAndKeepsCase()
    {
        var empty = new Dictionary<string, int>();

        Assert.Equal("Empfänger", UmlautRepair.Suggest($"Empf{X}nger", empty));
        Assert.Equal("UMSÄTZE", UmlautRepair.Suggest($"UMS{X}TZE", empty));
        Assert.Equal("straße", UmlautRepair.Suggest($"stra{X}e", empty));
        Assert.Null(UmlautRepair.Suggest($"Xy{X}zq", empty));
    }

    [Fact]
    public void Suggest_DoesNotUseWordsWithAsciiLetterAtDamagedPosition()
    {
        var vocabulary = new Dictionary<string, int> { ["Muller"] = 5, ["Müller"] = 1 };

        Assert.Equal("Müller", UmlautRepair.Suggest($"M{X}ller", vocabulary));
    }

    [Fact]
    public void Suggest_PrefersMostFrequentVocabularyWord()
    {
        var vocabulary = new Dictionary<string, int> { ["Möller"] = 1, ["Müller"] = 7 };

        Assert.Equal("Müller", UmlautRepair.Suggest($"M{X}ller", vocabulary));
    }

    [Fact]
    public void Apply_ReplacesLongestSearchFirst()
    {
        Replacement[] replacements = [new($"M{X}ller", "Müller"), new($"M{X}ller-Th{X}rgau", "Müller-Thurgau")];

        Assert.Equal("Wein Müller-Thurgau von Müller", UmlautRepair.Apply($"Wein M{X}ller-Th{X}rgau von M{X}ller", replacements));
        Assert.Equal("unverändert", UmlautRepair.Apply("unverändert", replacements));
    }
}

public class FingerprintFoldingTests
{
    [Fact]
    public void DamagedRepairedAndOriginalText_ShareFingerprint_LegacyDoesNot()
    {
        var day = new DateOnly(2025, 1, 16);
        var original = new FingerprintSource(day, -20m, "Bäckerei Müller", "Brötchen");
        var damaged = new FingerprintSource(day, -20m, "B�ckerei M�ller", "Br�tchen");

        Assert.Equal(ImportFingerprint.ComputeAll(1, [original]), ImportFingerprint.ComputeAll(1, [damaged]));
        Assert.NotEqual(ImportFingerprint.ComputeAllLegacy(1, [original]), ImportFingerprint.ComputeAllLegacy(1, [damaged]));
    }
}
