using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

public class SearchQueryTests
{
    private const int Wohnen = 1, Strom = 2, Lebensmittel = 3, Gehalt = 4;

    private static readonly CategoryClassifier Categories = new(new CategoryHierarchy(
    [
        new Category { Id = Wohnen, Name = "Wohnen", IsFixedCost = true },
        new Category { Id = Strom, Name = "Strom", ParentId = Wohnen },
        new Category { Id = Lebensmittel, Name = "Lebensmittel" },
        new Category { Id = Gehalt, Name = "Gehalt", Direction = CategoryDirection.Income },
    ]));

    private static readonly Account Giro = new() { Id = 1, Name = "Girokonto" };

    private static Transaction Booking(string counterparty = "x", decimal amount = -50m, int? category = null,
        string purpose = "", string? notes = null, string? bookingText = null, string? iban = null, params string[] tags)
    {
        var t = Transaction.Create(1, new DateOnly(2026, 11, 5), amount, counterparty, purpose, category);
        t.Account = Giro;
        t.Notes = notes;
        t.BookingText = bookingText;
        t.CounterpartyIban = iban;
        t.Tags = tags.Select(n => new Tag { Name = n }).ToList();
        return t;
    }

    private static bool Matches(string query, Transaction t) => SearchQuery.Parse(query).Matches(t, Categories);

    private static SearchQueryException Error(string query) =>
        Assert.Throws<SearchQueryException>(() => SearchQuery.Parse(query));

    // ----- wie bisher -----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyQuery_MatchesEverything(string? query) =>
        Assert.True(SearchQuery.Parse(query).Matches(Booking(), Categories));

    [Fact]
    public void PlainTerms_AreAndedAcrossAllFields()
    {
        var t = Booking("Stadtwerke Bonn", category: Strom, purpose: "Abschlag November");

        Assert.True(Matches("stadtwerke november", t));
        Assert.True(Matches("wohnen", t));
        Assert.True(Matches("giro", t));
        Assert.False(Matches("stadtwerke dezember", t));
    }

    [Theory]
    [InlineData("50,00")]
    [InlineData("-50")]
    [InlineData("50")]
    public void PlainAmount_MatchesAbsoluteAmount(string query) =>
        Assert.True(Matches(query, Booking(amount: -50m)));

    [Fact]
    public void PlainTerm_SearchesTagsNotesBookingTextAndIban()
    {
        Assert.True(Matches("urlaub", Booking(tags: "Urlaub 2026")));
        Assert.True(Matches("erstattet", Booking(notes: "Teilweise erstattet")));
        Assert.True(Matches("lastschrift", Booking(bookingText: "LASTSCHRIFT")));
        Assert.True(Matches("de89", Booking(iban: "DE89370400440532013000")));
    }

    // ----- Kennungen -----

    [Fact]
    public void FieldPrefix_RestrictsToThatField()
    {
        var tagged = Booking("Reisebüro", tags: "Urlaub 2026");
        var named = Booking("Urlaub GmbH");

        Assert.True(Matches("t:urlaub", tagged));
        Assert.False(Matches("t:urlaub", named));
        Assert.True(Matches("e:urlaub", named));
        Assert.False(Matches("e:urlaub", tagged));
    }

    [Theory]
    [InlineData("T:urlaub")]
    [InlineData("tag:urlaub")]
    [InlineData("TAG:URLAUB")]
    public void FieldPrefix_IgnoresCase(string query) =>
        Assert.True(Matches(query, Booking(tags: "Urlaub")));

    [Fact]
    public void ExactMatch_RequiresWholeValue()
    {
        Assert.True(Matches("t:=urlaub", Booking(tags: "Urlaub")));
        Assert.False(Matches("t:=urlaub", Booking(tags: "Urlaub 2026")));
        Assert.True(Matches("t:=\"Urlaub 2026\"", Booking(tags: "Urlaub 2026")));
    }

    [Fact]
    public void EachTextField_HasItsPrefix()
    {
        var t = Booking("Rewe", category: Strom, purpose: "Einkauf", notes: "Notiz", bookingText: "Kartenzahlung",
            iban: "DE02120300000000202051", tags: "Haushalt");

        Assert.True(Matches("z:einkauf", t));
        Assert.True(Matches("zweck:einkauf", t));
        Assert.True(Matches("bt:karte", t));
        Assert.True(Matches("n:notiz", t));
        Assert.True(Matches("k:wohnen", t));
        Assert.True(Matches("k:strom", t));
        Assert.True(Matches("ko:giro", t));
        Assert.True(Matches("iban:DE02", t));
        Assert.False(Matches("z:rewe", t));
    }

    [Fact]
    public void Notes_IncludeSplitNotes()
    {
        var t = Booking(amount: -100m);
        t.SetAmountAndSplits(-100m, [new SplitLine(-60m, Lebensmittel), new SplitLine(-40m, Strom, "Nachzahlung")]);

        Assert.True(Matches("n:nachzahlung", t));
    }

    [Theory]
    [InlineData("12:30")]
    [InlineData("abc:def")]
    public void UnknownPrefix_IsSearchedAsText(string query)
    {
        Assert.True(Matches(query, Booking(purpose: $"Termin {query} Uhr")));
        Assert.False(Matches(query, Booking(purpose: "anderes")));
    }

    // ----- Phrasen und Regex -----

    [Fact]
    public void QuotedPhrase_KeepsSpaces()
    {
        Assert.True(Matches("\"rewe markt\"", Booking("REWE Markt GmbH")));
        Assert.False(Matches("\"rewe markt\"", Booking("Rewe City Markt")));
        Assert.True(Matches("e:\"rewe markt\"", Booking("REWE Markt GmbH")));
    }

    [Fact]
    public void Regex_IsCaseInsensitiveAndFieldSpecific()
    {
        var t = Booking(purpose: "SEPA-Lastschrift Miete November");

        Assert.True(Matches("z:/^sepa.*miete/", t));
        Assert.False(Matches("z:/^miete/", t));
        Assert.True(Matches("/lastschrift\\s+miete/", t));
    }

    [Fact]
    public void Regex_MayContainSpacesAndEscapedSlash()
    {
        Assert.True(Matches("z:/a b/", Booking(purpose: "xa by")));
        Assert.True(Matches("z:/1\\/2/", Booking(purpose: "Anteil 1/2")));
    }

    // ----- Logik -----

    [Theory]
    [InlineData("rewe | edeka")]
    [InlineData("rewe ODER edeka")]
    [InlineData("rewe OR edeka")]
    public void Or_MatchesEitherTerm(string query)
    {
        Assert.True(Matches(query, Booking("Rewe")));
        Assert.True(Matches(query, Booking("Edeka")));
        Assert.False(Matches(query, Booking("Aldi")));
    }

    [Theory]
    [InlineData("rewe UND bonn")]
    [InlineData("rewe AND bonn")]
    [InlineData("rewe bonn")]
    public void And_RequiresBothTerms(string query)
    {
        Assert.True(Matches(query, Booking("Rewe Bonn")));
        Assert.False(Matches(query, Booking("Rewe Köln")));
    }

    [Theory]
    [InlineData("-t:urlaub")]
    [InlineData("NICHT t:urlaub")]
    [InlineData("NOT t:urlaub")]
    public void Not_ExcludesMatches(string query)
    {
        Assert.False(Matches(query, Booking(tags: "Urlaub")));
        Assert.True(Matches(query, Booking()));
    }

    [Fact]
    public void LowercaseOperatorWords_AreSearchedAsText()
    {
        Assert.True(Matches("oder", Booking(purpose: "Miete oder Pacht")));
        Assert.False(Matches("oder", Booking(purpose: "Miete")));
    }

    [Fact]
    public void And_BindsStrongerThanOr()
    {
        // „a b | c“ = „(a b) | c“
        Assert.True(Matches("rewe bonn | edeka", Booking("Edeka Köln")));
        Assert.False(Matches("rewe bonn | edeka", Booking("Rewe Köln")));
    }

    [Fact]
    public void Not_BindsStrongerThanAnd()
    {
        // „NICHT a b“ = „(NICHT a) b“
        Assert.True(Matches("NICHT rewe bonn", Booking("Edeka Bonn")));
        Assert.False(Matches("NICHT rewe bonn", Booking("Edeka Köln")));
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        Assert.True(Matches("(rewe | edeka) bonn", Booking("Edeka Bonn")));
        Assert.False(Matches("(rewe | edeka) bonn", Booking("Edeka Köln")));
        Assert.True(Matches("-(rewe | edeka)", Booking("Aldi")));
        Assert.False(Matches("-(rewe | edeka)", Booking("Rewe")));
    }

    // ----- Betrag -----

    [Theory]
    [InlineData("b:>100", -100.01, true)]
    [InlineData("b:>100", -100, false)]
    [InlineData("b:>=100", 100, true)]
    [InlineData("b:<20", -19.99, true)]
    [InlineData("b:<20", -20, false)]
    [InlineData("b:<=20", -20, true)]
    [InlineData("b:10..50", -10, true)]
    [InlineData("b:10..50", 50, true)]
    [InlineData("b:10..50", -50.01, false)]
    [InlineData("b:50..10", -30, true)]
    [InlineData("b:50", -50, true)]
    [InlineData("b:=50", -50, true)]
    [InlineData("betrag:1.234,56", -1234.56, true)]
    public void Amount_ComparesAbsoluteValue(string query, double amount, bool expected) =>
        Assert.Equal(expected, Matches(query, Booking(amount: (decimal)amount)));

    // ----- Kostenart -----

    [Fact]
    public void CostKind_UsesSameRuleAsReport()
    {
        Assert.True(Matches("kosten:fix", Booking(category: Strom)));
        Assert.False(Matches("kosten:fix", Booking(category: Lebensmittel)));
        Assert.True(Matches("kosten:var", Booking(category: Lebensmittel)));
        Assert.True(Matches("kosten:var", Booking()));
        Assert.False(Matches("kosten:var", Booking(amount: 3000m, category: Gehalt)));
    }

    [Fact]
    public void CostKind_MatchesSplitBookingUnderBothKinds()
    {
        var t = Booking(amount: -100m);
        t.SetAmountAndSplits(-100m, [new SplitLine(-60m, Lebensmittel), new SplitLine(-40m, Strom)]);

        Assert.True(Matches("kosten:fix", t));
        Assert.True(Matches("kosten:var", t));
    }

    [Fact]
    public void CostKind_IgnoresTransfers()
    {
        var transfer = Transaction.Create(1, new DateOnly(2026, 11, 1), -500m, "", "", kind: TransactionKind.Transfer);

        Assert.False(Matches("kosten:var", transfer));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("rewe", true)]
    [InlineData("rewe bonn", true)]
    [InlineData("t:urlaub", false)]
    [InlineData("rewe | edeka", false)]
    [InlineData("-rewe", false)]
    [InlineData("(rewe)", false)]
    [InlineData("/re.*/", false)]
    [InlineData("\"rewe markt\"", false)]
    [InlineData("(rewe", false)]
    public void IsPlainText_OnlyForSimpleTerms(string? text, bool expected) =>
        Assert.Equal(expected, SearchQuery.IsPlainText(text));

    // ----- Fehler -----

    [Theory]
    [InlineData("(rewe", 0)]
    [InlineData("rewe)", 4)]
    [InlineData("rewe ()", 5)]
    [InlineData("t:", 0)]
    [InlineData("rewe t: edeka", 5)]
    [InlineData("rewe ODER", 5)]
    [InlineData("| rewe", 0)]
    [InlineData("\"rewe", 0)]
    [InlineData("z:/abc", 2)]
    [InlineData("z:/(abc/", 0)]
    [InlineData("t:=/x/", 0)]
    [InlineData("b:abc", 0)]
    [InlineData("b:/1/", 0)]
    [InlineData("kosten:teuer", 0)]
    [InlineData("\"\"", 0)]
    public void InvalidQuery_ReportsPosition(string query, int position) =>
        Assert.Equal(position, Error(query).Position);

    [Fact]
    public void Error_MessageNamesPositionOneBased() =>
        Assert.Contains("Stelle 5", Error("rewe)").Message);
}
