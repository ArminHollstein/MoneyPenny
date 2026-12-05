using MoneyPenny.Application.Transactions;
using MoneyPenny.Application.Transactions.Search;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

public class TransactionFilterEvaluatorTests
{
    private static readonly CategoryHierarchy Categories = new(
    [
        new Category { Id = 1, Name = "Wohnen" },
        new Category { Id = 2, Name = "Strom", ParentId = 1 },
        new Category { Id = 3, Name = "Lebensmittel" },
    ]);

    private static readonly Account Giro = new() { Id = 1, Name = "Girokonto" };

    private static Transaction Booking(string counterparty, decimal amount = -50m, int? category = null,
        DateOnly? date = null, string purpose = "", params string[] tags)
    {
        var t = Transaction.Create(1, date ?? new DateOnly(2026, 11, 5), amount, counterparty, purpose, category);
        t.Account = Giro;
        t.Tags = tags.Select(n => new Tag { Name = n }).ToList();
        return t;
    }

    private static bool Matches(TransactionFilter filter, Transaction t) =>
        new TransactionFilterEvaluator(filter, Categories).Matches(t);

    [Fact]
    public void EmptyFilter_MatchesEverything()
    {
        Assert.True(Matches(new TransactionFilter(), Booking("x")));
    }

    [Fact]
    public void Search_RequiresAllTermsInAnyField()
    {
        var t = Booking("Stadtwerke Bonn", category: 2, purpose: "Abschlag November");

        Assert.True(Matches(new TransactionFilter { SearchText = "stadtwerke november" }, t));
        Assert.True(Matches(new TransactionFilter { SearchText = "wohnen" }, t));
        Assert.True(Matches(new TransactionFilter { SearchText = "giro" }, t));
        Assert.False(Matches(new TransactionFilter { SearchText = "stadtwerke dezember" }, t));
    }

    [Theory]
    [InlineData("50,00")]
    [InlineData("-50")]
    [InlineData("50")]
    public void Search_MatchesAbsoluteAmount(string term)
    {
        Assert.True(Matches(new TransactionFilter { SearchText = term }, Booking("x", -50m)));
    }

    [Fact]
    public void CategoryFilter_IncludesSubcategories()
    {
        var filter = new TransactionFilter { CategoryId = 1 };

        Assert.True(Matches(filter, Booking("x", category: 2)));
        Assert.False(Matches(filter, Booking("x", category: 3)));
        Assert.False(Matches(filter, Booking("x")));
    }

    [Fact]
    public void OnlyUncategorized_IgnoresTransfers()
    {
        var filter = new TransactionFilter { OnlyUncategorized = true };
        var transfer = Transaction.Create(1, new DateOnly(2026, 11, 1), 5m, "", "", kind: TransactionKind.Transfer);

        Assert.True(Matches(filter, Booking("x")));
        Assert.False(Matches(filter, Booking("x", category: 3)));
        Assert.False(Matches(filter, transfer));
    }

    [Fact]
    public void DateRangeAndAccount_AreApplied()
    {
        var filter = new TransactionFilter { AccountId = 1, Range = DateRange.Month(2026, 11) };

        Assert.True(Matches(filter, Booking("x", date: new DateOnly(2026, 11, 30))));
        Assert.False(Matches(filter, Booking("x", date: new DateOnly(2026, 12, 1))));
        Assert.False(Matches(filter with { AccountId = 2 }, Booking("x")));
    }

    [Fact]
    public void ArchivedAccount_IsHiddenWithoutAccountFilter()
    {
        var archived = Booking("x");
        archived.Account = new Account { Id = 1, Name = "Altes Konto", IsArchived = true };

        Assert.False(Matches(new TransactionFilter(), archived));
        Assert.True(Matches(new TransactionFilter { AccountId = 1 }, archived));
        Assert.True(Matches(new TransactionFilter { Ids = new HashSet<int> { archived.Id } }, archived));
        Assert.True(Matches(new TransactionFilter(), Booking("y")));
    }

    [Fact]
    public void AmountRange_UsesAbsoluteAmountAndIncludesLimits()
    {
        var filter = new TransactionFilter { MinAmount = 100m, MaxAmount = 200m };

        Assert.True(Matches(filter, Booking("x", -100m)));
        Assert.True(Matches(filter, Booking("x", 200m)));
        Assert.False(Matches(filter, Booking("x", -99.99m)));
        Assert.False(Matches(filter, Booking("x", 200.01m)));
    }

    [Fact]
    public void TypeFilter_SeparatesIncomeExpenseTransferAndSecurityTrade()
    {
        var transfer = Transaction.Create(1, new DateOnly(2026, 11, 1), -5m, "", "", kind: TransactionKind.Transfer);
        var trade = Transaction.Create(1, new DateOnly(2026, 11, 1), -500m, "", "", kind: TransactionKind.SecurityTrade);
        var income = Booking("x", 80m);
        var expense = Booking("x", -80m);

        Assert.True(Matches(new TransactionFilter { Type = TransactionType.Income }, income));
        Assert.False(Matches(new TransactionFilter { Type = TransactionType.Income }, expense));
        Assert.True(Matches(new TransactionFilter { Type = TransactionType.Expense }, expense));
        Assert.False(Matches(new TransactionFilter { Type = TransactionType.Expense }, trade));
        Assert.True(Matches(new TransactionFilter { Type = TransactionType.Transfer }, transfer));
        Assert.True(Matches(new TransactionFilter { Type = TransactionType.SecurityTrade }, trade));
        Assert.False(Matches(new TransactionFilter { Type = TransactionType.SecurityTrade }, transfer));
    }

    [Fact]
    public void Search_UnderstandsFieldPrefixAndLogic()
    {
        var tagged = Booking("Reisebüro", tags: "Urlaub");

        Assert.True(Matches(new TransactionFilter { SearchText = "t:=urlaub" }, tagged));
        Assert.False(Matches(new TransactionFilter { SearchText = "t:=urlaub" }, Booking("Urlaub GmbH")));
        Assert.True(Matches(new TransactionFilter { SearchText = "t:urlaub | e:rewe" }, tagged));
        Assert.False(Matches(new TransactionFilter { SearchText = "-t:urlaub" }, tagged));
    }

    [Fact]
    public void Search_WithInvalidText_Throws()
    {
        Assert.Throws<SearchQueryException>(() => Matches(new TransactionFilter { SearchText = "(rewe" }, Booking("x")));
    }
}
