using MoneyPenny.Application.Transactions.Search;

namespace MoneyPenny.Application.Tests;

/// <summary>Autovervollständigung im Suchfeld; <c>¦</c> markiert den Cursor.</summary>
public class SearchCompletionTests
{
    private const char Caret = '¦';

    private static readonly SearchCompletionData Data = new(new DateOnly(2026, 1, 15))
    {
        Categories =
        [
            new("Wohnen", "Wohnen", "#112233"),
            new("Strom", "Wohnen › Strom", "#445566"),
            new("Essen gehen", "Freizeit › Essen gehen"),
            new("Lebensmittel", "Lebensmittel"),
        ],
        Tags = ["Urlaub", "urlaub", "Steuer"],
        Accounts = ["Girokonto", "Tagesgeld"],
        ImportFiles = ["umsaetze-2026-01.csv"],
        Counterparties = Enumerable.Range(1, 30).Select(i => $"Laden {i}").ToList(),
    };

    private static (string Text, SearchCompletionResult Result) Suggest(string withCaret, bool requested = false)
    {
        var caret = withCaret.IndexOf(Caret);
        var text = withCaret.Remove(caret, 1);
        return (text, SearchCompletion.Suggest(text, caret, Data, requested));
    }

    private static string[] Keys(string withCaret, bool requested = false) =>
        Suggest(withCaret, requested).Result.Items.Select(i => i.InsertText).ToArray();

    private static string[] Values(string withCaret) => Keys(withCaret);

    // ----- Kennungen -----

    [Fact]
    public void Wortanfang_schlaegt_passende_Kennung_vor()
    {
        var (_, result) = Suggest("ka¦");

        var item = Assert.Single(result.Items);
        Assert.Equal("kat:", item.InsertText);
        Assert.Equal("k:  kat:", item.Label);
        Assert.Equal("Kategorie samt Oberkategorien", item.Description);
        Assert.Equal((0, 2), (result.Start, result.Length));
    }

    [Fact]
    public void Je_Feld_ein_Vorschlag_genaue_Kennung_zuerst()
    {
        Assert.Equal(["k:", "ko:", "kosten:"], Keys("k¦"));
        Assert.Equal(["b:", "bt:", "bon:"], Keys("b¦"));
    }

    [Fact]
    public void Gross_Kleinschreibung_ist_egal() => Assert.Equal(["kat:"], Keys("KA¦"));

    [Fact]
    public void Umlaut_und_Umschreibung()
    {
        Assert.Equal(["geändert:"], Keys("geä¦"));
        Assert.Equal(["geaendert:"], Keys("gea¦"));
    }

    [Fact]
    public void Freies_Suchwort_ohne_passende_Kennung_ergibt_nichts()
    {
        Assert.Empty(Keys("rewe¦"));
        Assert.Empty(Keys("ka¦ffee"));
        Assert.Empty(Keys("kaffee1¦"));
        Assert.Empty(Keys("12¦"));
    }

    [Fact]
    public void Ohne_getippten_Anfang_nur_auf_Anforderung()
    {
        Assert.Empty(Keys("rewe ¦"));
        Assert.Empty(Keys("¦"));

        var (_, result) = Suggest("rewe ¦", requested: true);
        Assert.Equal(SearchFields.All.Count, result.Items.Count);
        Assert.Equal((5, 0), (result.Start, result.Length));
    }

    // ----- Stelle im Suchtext -----

    [Theory]
    [InlineData("rewe ka¦", 5)]
    [InlineData("-ka¦", 1)]
    [InlineData("(rewe | ka¦", 8)]
    [InlineData("rewe|ka¦", 5)]
    [InlineData("rewe ODER ka¦", 10)]
    [InlineData("\"rewe markt\" ka¦", 13)]
    [InlineData("z:/^SEPA.*Miete/ ka¦", 17)]
    [InlineData("ka¦ rewe", 0)]
    public void Begriff_am_Cursor_wird_gefunden(string withCaret, int start)
    {
        var (_, result) = Suggest(withCaret);

        Assert.Equal("kat:", Assert.Single(result.Items).InsertText);
        Assert.Equal(start, result.Start);
    }

    [Theory]
    [InlineData("\"rewe ka¦")]
    [InlineData("\"rewe ka¦ markt\"")]
    [InlineData("z:/miete ka¦")]
    [InlineData("b:¦")]
    [InlineData("z:mie¦")]
    public void Kein_Kennungsvorschlag_in_Phrase_Regex_oder_Wert(string withCaret) => Assert.Empty(Keys(withCaret));

    // ----- Einsetzen -----

    [Fact]
    public void Einsetzen_ersetzt_den_Wortanfang_und_setzt_den_Cursor_dahinter()
    {
        var (text, result) = Suggest("rewe ka¦");

        Assert.Equal(("rewe kat:", 9), result.Apply(text, result.Items[0]));
    }

    [Fact]
    public void Vorhandener_Doppelpunkt_wird_mit_ersetzt()
    {
        var (text, result) = Suggest("ka¦:wohnen");

        Assert.Equal(("kat:wohnen", 4), result.Apply(text, result.Items[0]));
    }

    [Fact]
    public void Vorschlag_der_nichts_aendert_entfaellt()
    {
        Assert.Empty(Keys("bon¦:ja"));
        Assert.Equal(["bon:"], Keys("bon¦"));
    }

    // ----- Werte nach dem Doppelpunkt -----

    [Fact]
    public void Nach_der_Kennung_folgen_sofort_die_Werte()
    {
        var (_, result) = Suggest("k:¦");

        Assert.Equal(["Wohnen", "Strom", "\"Essen gehen\"", "Lebensmittel"], result.Items.Select(i => i.InsertText));
        Assert.Equal((2, 0), (result.Start, result.Length));
        Assert.Equal(("Strom", "Wohnen › Strom", "#445566"), (result.Items[1].Label, result.Items[1].Description, result.Items[1].Color));
    }

    [Fact]
    public void Werte_werden_auf_das_Getippte_gefiltert_Anfang_zuerst()
    {
        Assert.Equal(["\"Essen gehen\"", "Wohnen", "Lebensmittel"], Values("kat:e¦"));
        Assert.Equal(["Tagesgeld", "Girokonto"], Values("ko:t¦"));
    }

    [Fact]
    public void Feste_Werte_je_Feld()
    {
        Assert.Equal(["ein", "aus", "umb", "wp", "wert"], Values("art:¦"));
        Assert.Equal(["fix", "var"], Values("kosten:¦"));
        Assert.Equal(["ja", "nein"], Values("aufgeteilt:¦"));
        Assert.Equal(["ja", "nein"], Values("bon:¦"));
    }

    [Fact]
    public void Ohne_schlaegt_nur_Felder_vor_die_leer_sein_koennen()
    {
        var values = Values("ohne:¦");

        Assert.Contains("k", values);
        Assert.Contains("t", values);
        Assert.Contains("w", values);
        Assert.DoesNotContain("b", values);
        Assert.DoesNotContain("d", values);
    }

    [Fact]
    public void Datum_heute_Monat_Vormonat_Jahr()
    {
        var (_, result) = Suggest("d:¦");

        Assert.Equal(["15.1.2026", "1.2026", "12.2025", "2026", "2025"], result.Items.Select(i => i.InsertText));
        Assert.Equal("Vormonat", result.Items[2].Description);
        Assert.Equal(["15.1.2026", "1.2026", "12.2025", "2026", "2025"], Values("geändert:¦"));
    }

    [Fact]
    public void Daten_aus_Tags_Konten_Importen_doppelte_nur_einmal()
    {
        Assert.Equal(["Urlaub", "Steuer"], Values("t:¦"));
        Assert.Equal(["umsaetze-2026-01.csv"], Values("import:2026¦"));
    }

    [Fact]
    public void Gegenseiten_hoechstens_zwanzig_nach_dem_Filtern()
    {
        Assert.Equal(SearchCompletion.MaxValues, Values("e:¦").Length);
        Assert.Equal(["\"Laden 3\"", "\"Laden 13\"", "\"Laden 23\"", "\"Laden 30\""], Values("e:3¦"));
    }

    [Fact]
    public void Ohne_Daten_nur_feste_Werte()
    {
        Assert.Empty(SearchCompletion.Suggest("k:", 2).Items);
        Assert.Equal(5, SearchCompletion.Suggest("art:", 4).Items.Count);
    }

    [Fact]
    public void Wert_mit_Leerzeichen_wird_in_Anfuehrungszeichen_eingesetzt()
    {
        var (text, result) = Suggest("rewe k:ess¦");

        Assert.Equal(("rewe k:\"Essen gehen\"", 20), result.Apply(text, result.Items.Single()));
    }

    [Fact]
    public void Offene_Phrase_wird_vervollstaendigt()
    {
        var (text, result) = Suggest("k:\"Essen ge¦");

        Assert.Equal(("k:\"Essen gehen\"", 15), result.Apply(text, result.Items.Single()));
    }

    [Fact]
    public void Genau_Zeichen_bleibt_stehen()
    {
        var (text, result) = Suggest("t:=url¦");

        Assert.Equal(("t:=Urlaub", 9), result.Apply(text, result.Items.Single()));
    }

    [Fact]
    public void Ganzer_Wert_wird_ersetzt_auch_mit_Cursor_in_der_Mitte()
    {
        var (text, result) = Suggest("k:Wo¦hn b:>5");

        Assert.Equal(("k:Wohnen b:>5", 8), result.Apply(text, result.Items.Single()));
    }

    [Theory]
    [InlineData("k:/Wo¦")]
    [InlineData("k:\"Wohnen\"¦")]
    [InlineData("art:ein¦")]
    [InlineData("k:xyz¦")]
    public void Keine_Wertvorschlaege_bei_Regex_fertiger_Phrase_fertigem_Wert_oder_ohne_Treffer(string withCaret) =>
        Assert.Empty(Values(withCaret));
}
