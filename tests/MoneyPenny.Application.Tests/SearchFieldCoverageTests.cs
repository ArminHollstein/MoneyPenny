using System.Globalization;
using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

/// <summary>Jedes Feld einer Buchung ist über das Suchfeld erreichbar – und ein neues Feld fällt hier sofort auf.</summary>
public class SearchFieldCoverageTests
{
    private const int Wohnen = 1, Strom = 2, Lebensmittel = 3, Gehalt = 4;

    private static readonly CategoryClassifier Categories = new(new CategoryHierarchy(
    [
        new Category { Id = Wohnen, Name = "Wohnen", IsFixedCost = true },
        new Category { Id = Strom, Name = "Strom", ParentId = Wohnen },
        new Category { Id = Lebensmittel, Name = "Lebensmittel" },
        new Category { Id = Gehalt, Name = "Gehalt", Direction = CategoryDirection.Income },
    ]));

    private static Transaction Booking(decimal amount = -50m, int? category = null, string date = "2026-11-05",
        TransactionKind kind = TransactionKind.Regular)
    {
        var t = Transaction.Create(1, DateOnly.Parse(date), amount, "Händler", "Zweck", category, kind);
        t.Account = new Account { Id = 1, Name = "Girokonto" };
        return t;
    }

    private static bool Matches(string query, Transaction t) => SearchQuery.Parse(query).Matches(t, Categories);

    private static SearchQueryException Error(string query) =>
        Assert.Throws<SearchQueryException>(() => SearchQuery.Parse(query));

    // ----- Vollständigkeit -----

    private const string Technical = "-";

    /// <summary>Eigenschaft der Buchung → Kennung, über die sie durchsuchbar ist; „-“ = rein technisch.</summary>
    private static readonly Dictionary<string, string> TransactionProperties = new()
    {
        ["Id"] = Technical, ["AccountId"] = Technical, ["ImportBatchId"] = Technical, ["ImportHash"] = Technical,
        ["RecurringTransactionId"] = Technical, ["SingleCategoryId"] = Technical,
        ["Account"] = "ko", ["BookingDate"] = "d", ["ValueDate"] = "w", ["Amount"] = "b", ["Counterparty"] = "e",
        ["CounterpartyIban"] = "iban", ["Purpose"] = "z", ["BookingText"] = "bt", ["Notes"] = "n", ["Kind"] = "art",
        ["ImportBatch"] = "import", ["CreatedAt"] = "angelegt", ["ModifiedAt"] = "geändert", ["LastChangedAt"] = "geändert",
        ["Splits"] = "k", ["Tags"] = "t", ["IsSplit"] = "aufgeteilt", ["IsCategorized"] = "ohne",
        ["CountsAsIncomeOrExpense"] = "art", ["IsPending"] = "vorgemerkt",
    };

    private static readonly Dictionary<string, string> SplitProperties = new()
    {
        ["Id"] = Technical, ["TransactionId"] = Technical, ["CategoryId"] = Technical,
        ["Amount"] = "art", ["Category"] = "k", ["Note"] = "n",
    };

    [Theory]
    [MemberData(nameof(PropertyMaps))]
    public void EveryProperty_IsSearchableOrExplicitlyTechnical(Type entity, Dictionary<string, string> map)
    {
        var properties = entity.GetProperties().Select(p => p.Name).ToHashSet();

        Assert.Empty(properties.Except(map.Keys));
        Assert.Empty(map.Keys.Except(properties));
        Assert.All(map.Values.Where(key => key != Technical), key => Assert.NotNull(SearchFields.Find(key)));
    }

    public static TheoryData<Type, Dictionary<string, string>> PropertyMaps() => new()
    {
        { typeof(Transaction), TransactionProperties },
        { typeof(TransactionSplit), SplitProperties },
    };

    // ----- Art -----

    [Fact]
    public void Type_FollowsTheSignOfTheAmount_EvenForRefundsAndOddCategories()
    {
        var refund = Booking(30m, Strom);
        var salary = Booking(3000m, Gehalt);
        var salaryReversal = Booking(-3000m, Gehalt);

        Assert.True(Matches("art:ein", refund));
        Assert.False(Matches("art:aus", refund));
        Assert.True(Matches("art:ein", salary));
        Assert.True(Matches("art:aus", salaryReversal));
        Assert.True(Matches("art:aus", Booking(-5m)));
        Assert.True(Matches("art:ein", Booking(5m)));
        Assert.True(Matches("art:ein", Booking(0m)));
    }

    [Fact]
    public void Type_SeparatesTransfersAndSecurityTrades()
    {
        var transfer = Booking(-500m, kind: TransactionKind.Transfer);
        var trade = Booking(-500m, kind: TransactionKind.SecurityTrade);

        Assert.True(Matches("art:umb", transfer));
        Assert.True(Matches("art:wp", trade));
        Assert.False(Matches("art:aus", transfer));
        Assert.False(Matches("art:aus", trade));
        Assert.False(Matches("art:ein", Booking(500m, kind: TransactionKind.Transfer)));
    }

    [Fact]
    public void Type_AllIncomeAndExpense_ExcludesTransfersAndTrades()
    {
        const string all = "art:ein | art:aus";

        Assert.True(Matches(all, Booking(-5m)));
        Assert.True(Matches(all, Booking(5m)));
        Assert.False(Matches(all, Booking(-5m, kind: TransactionKind.Transfer)));
        Assert.False(Matches(all, Booking(-5m, kind: TransactionKind.SecurityTrade)));
    }

    [Fact]
    public void Type_SplitBooking_CountsByItsTotalAmount()
    {
        var t = Booking(-100m);
        t.SetAmountAndSplits(-100m, [new SplitLine(-130m, Lebensmittel), new SplitLine(30m, Gehalt)]);

        Assert.True(Matches("art:aus", t));
        Assert.False(Matches("art:ein", t));
    }

    [Theory]
    [InlineData("art:xyz", 0)]
    [InlineData("rewe art:", 5)]
    public void Type_WithUnknownValue_ReportsError(string query, int position) =>
        Assert.Equal(position, Error(query).Position);

    // ----- Datum -----

    [Theory]
    [InlineData("d:5.11.2026", true)]
    [InlineData("d:05.11.2026", true)]
    [InlineData("d:2026-11-05", true)]
    [InlineData("d:11.2026", true)]
    [InlineData("d:2026-11", true)]
    [InlineData("d:2026", true)]
    [InlineData("d:2025", false)]
    [InlineData("d:12.2026", false)]
    [InlineData("d:4.11.2026", false)]
    [InlineData("d:1.11.2026..4.11.2026", false)]
    [InlineData("d:4.11.2026..6.11.2026", true)]
    [InlineData("d:6.11.2026..4.11.2026", true)]
    [InlineData("d:10.2026..11.2026", true)]
    [InlineData("d:>5.11.2026", false)]
    [InlineData("d:>4.11.2026", true)]
    [InlineData("d:>=5.11.2026", true)]
    [InlineData("d:<5.11.2026", false)]
    [InlineData("d:<6.11.2026", true)]
    [InlineData("d:<=5.11.2026", true)]
    [InlineData("d:>10.2026", true)]
    [InlineData("d:>11.2026", false)]
    [InlineData("datum:2026", true)]
    public void BookingDate_UnderstandsDaysMonthsYearsRangesAndComparisons(string query, bool expected) =>
        Assert.Equal(expected, Matches(query, Booking()));

    [Theory]
    [InlineData("d:31.2.2026")]
    [InlineData("d:abc")]
    [InlineData("d:>")]
    [InlineData("d:1.11.2026..")]
    [InlineData("d:/2026/")]
    public void BookingDate_WithInvalidValue_ReportsError(string query) =>
        Assert.Equal(0, Error(query).Position);

    [Theory]
    [InlineData("5.11.2026", true)]
    [InlineData("11.2026", true)]
    [InlineData("12.2026", false)]
    [InlineData("2026-11-05", true)]
    [InlineData("2026", false)] // ein einzelnes Jahr ohne Kennung ist eher ein Betrag oder Text
    public void PlainDate_SearchesBookingDate(string query, bool expected) =>
        Assert.Equal(expected, Matches(query, Booking()));

    [Fact]
    public void PlainDate_StillSearchesTextToo()
    {
        var t = Booking();
        t.Purpose = "Rechnung 12.2026";

        Assert.True(Matches("12.2026", t));
    }

    [Fact]
    public void ValueDate_CanBeSearchedAndChecked_ForEmpty()
    {
        var withoutValuta = Booking();
        var withValuta = Booking();
        withValuta.ValueDate = new DateOnly(2026, 11, 7);

        Assert.True(Matches("w:11.2026", withValuta));
        Assert.True(Matches("valuta:7.11.2026", withValuta));
        Assert.False(Matches("w:2026", withoutValuta));
        Assert.True(Matches("ohne:w", withoutValuta));
        Assert.False(Matches("ohne:w", withValuta));
    }

    [Fact]
    public void CreatedAndChanged_AreSearchableByDay()
    {
        var t = Booking();
        var today = DateTime.Today.ToString("d.M.yyyy", CultureInfo.InvariantCulture);
        t.ModifiedAt = new DateTime(2026, 3, 1, 12, 0, 0);

        Assert.True(Matches($"angelegt:{today}", t));
        Assert.False(Matches("angelegt:2020", t));
        Assert.True(Matches("geändert:3.2026", t));
        Assert.True(Matches("geaendert:1.3.2026", t));
        Assert.False(Matches("geändert:>=4.2026", t));
    }

    // ----- Import, aufgeteilt, leer -----

    [Fact]
    public void ImportFile_IsSearchableByPrefixAndInFreeText()
    {
        var imported = Booking();
        imported.ImportBatch = new ImportBatch { FileName = "Umsatz_2026-10.csv" };

        Assert.True(Matches("import:2026-10", imported));
        Assert.True(Matches("i:umsatz", imported));
        Assert.True(Matches("umsatz_2026", imported));
        Assert.False(Matches("import:umsatz", Booking()));
        Assert.True(Matches("ohne:import", Booking()));
        Assert.False(Matches("ohne:import", imported));
    }

    [Fact]
    public void Split_YesAndNo()
    {
        var split = Booking(-100m);
        split.SetAmountAndSplits(-100m, [new SplitLine(-60m, Lebensmittel), new SplitLine(-40m, Strom)]);

        Assert.True(Matches("aufgeteilt:ja", split));
        Assert.False(Matches("aufgeteilt:nein", split));
        Assert.True(Matches("aufgeteilt:nein", Booking()));
        Assert.Equal(0, Error("aufgeteilt:vielleicht").Position);
    }

    private static readonly SearchContext WithReceipt = new(Categories,
        new Dictionary<int, IReadOnlyList<string>> { [42] = ["Kaffee gemahlen", "KAFFEE GEM. 500G"] });

    private static Transaction BookingWithId(int id)
    {
        var t = Booking();
        t.Id = id;
        return t;
    }

    [Fact]
    public void Receipt_YesAndNo_AndArticleTexts()
    {
        var withReceipt = BookingWithId(42);
        var without = BookingWithId(7);

        Assert.True(SearchQuery.Parse("bon:ja").Matches(withReceipt, WithReceipt));
        Assert.False(SearchQuery.Parse("bon:ja").Matches(without, WithReceipt));
        Assert.True(SearchQuery.Parse("bon:nein").Matches(without, WithReceipt));
        Assert.True(SearchQuery.Parse("artikel:kaffee").Matches(withReceipt, WithReceipt));
        Assert.True(SearchQuery.Parse("artikel:/500G$/").Matches(withReceipt, WithReceipt));
        Assert.False(SearchQuery.Parse("artikel:tee").Matches(withReceipt, WithReceipt));
        Assert.True(SearchQuery.Parse("ohne:artikel").Matches(without, WithReceipt));
        Assert.Equal(0, Error("bon:vielleicht").Position);
    }

    [Fact]
    public void PlainTerm_AlsoFindsArticlesOfTheReceipt()
    {
        Assert.True(SearchQuery.Parse("kaffee").Matches(BookingWithId(42), WithReceipt));
        Assert.False(SearchQuery.Parse("kaffee").Matches(BookingWithId(7), WithReceipt));
    }

    [Fact]
    public void WithoutReceiptData_ReceiptFieldsFindNothing()
    {
        Assert.False(Matches("bon:ja", BookingWithId(42)));
        Assert.False(Matches("artikel:kaffee", BookingWithId(42)));
    }

    [Fact]
    public void Pending_YesAndNo()
    {
        var pending = Booking();
        pending.MarkPending();

        Assert.True(Matches("vorgemerkt:ja", pending));
        Assert.False(Matches("vorgemerkt:nein", pending));
        Assert.True(Matches("vorgemerkt:nein", Booking()));
        Assert.Equal(0, Error("vorgemerkt:bald").Position);
    }

    [Fact]
    public void Without_Category_MatchesOnlyUncategorizedRegularBookings()
    {
        Assert.True(Matches("ohne:k", Booking()));
        Assert.False(Matches("ohne:k", Booking(category: Lebensmittel)));
        Assert.False(Matches("ohne:k", Booking(kind: TransactionKind.Transfer)));
        Assert.True(Matches("ohne:kat", Booking()));
    }

    [Fact]
    public void Without_TextFields_MatchesBookingsWithoutAnyValue()
    {
        var tagged = Booking();
        tagged.Tags = [new Tag { Name = "Urlaub" }];
        var noted = Booking();
        noted.Notes = "Notiz";
        var splitNote = Booking(-100m);
        splitNote.SetAmountAndSplits(-100m, [new SplitLine(-100m, null, "nur am Split")]);

        Assert.True(Matches("ohne:t", Booking()));
        Assert.False(Matches("ohne:t", tagged));
        Assert.True(Matches("ohne:n", Booking()));
        Assert.False(Matches("ohne:n", noted));
        Assert.False(Matches("ohne:n", splitNote));
        Assert.True(Matches("ohne:iban", Booking()));
        Assert.True(Matches("ohne:bt", Booking()));
        Assert.True(Matches("-ohne:t", tagged));
    }

    [Theory]
    [InlineData("ohne:b")]
    [InlineData("ohne:xyz")]
    [InlineData("ohne:d")]
    public void Without_UnsupportedField_ReportsError(string query) =>
        Assert.Contains("möglich sind", Error(query).Message);

    [Fact]
    public void FreeText_AlsoFindsFieldsAddedLater_ThroughTheRegistry()
    {
        var t = Booking();
        t.ImportBatch = new ImportBatch { FileName = "kontoauszug.pdf" };
        t.BookingText = "DAUERAUFTRAG";

        Assert.True(Matches("kontoauszug", t));
        Assert.True(Matches("dauerauftrag", t));
    }
}
