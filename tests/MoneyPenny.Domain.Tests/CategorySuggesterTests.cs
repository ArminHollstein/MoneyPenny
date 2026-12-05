using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Domain.Tests;

public class CategorySuggesterTests
{
    private const int Lebensmittel = 10;
    private const int Drogerie = 20;
    private const int Erstattung = 30;

    private const string ShopIban = "DE89370400440532013000";
    private const string OtherIban = "DE02120300000000202051";

    private static readonly DateOnly Today = new(2026, 11, 2);

    /// <summary>Feste Schwellen, damit die Verhaltenstests nicht von den gemessenen Standardwerten abhängen.</summary>
    private static readonly CategorySuggesterOptions Options = new() { MinCount = 3, MinShare = 0.8 };

    private static CategorizedBooking Learned(int categoryId, string counterparty = "Musterladen GmbH", string? iban = null,
        decimal amount = -20m, DateOnly? date = null) =>
        new(date ?? Today, amount, counterparty, iban, "Einkauf", null, categoryId);

    private static BookingFacts Booking(string counterparty = "Musterladen", string? iban = null, decimal amount = -15m,
        DateOnly? date = null) =>
        new(date ?? Today, amount, counterparty, iban, "Einkauf", null);

    private static IEnumerable<CategorizedBooking> Times(int count, CategorizedBooking booking) => Enumerable.Repeat(booking, count);

    private static CategorySuggester Suggester(params IEnumerable<CategorizedBooking>[] history) =>
        CategorySuggester.FromHistory(history.SelectMany(h => h), Options);

    [Fact]
    public void NoSuggestionBelowMinCount()
    {
        var suggester = Suggester(Times(2, Learned(Lebensmittel)));

        Assert.Null(suggester.Suggest(Booking()));
    }

    [Fact]
    public void SuggestsCategoryWithRealCountsAtMinCount()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel)));

        Assert.Equal(new CategorySuggestion(Lebensmittel, SuggestionSource.Counterparty, 3, 3, "MUSTERLADEN"),
            suggester.Suggest(Booking()));
    }

    [Fact]
    public void MinCountAppliesToTheWinningCategory()
    {
        var suggester = Suggester(
            Times(2, Learned(Lebensmittel)),
            Times(3, Learned(Drogerie, date: Today.AddYears(-10))));

        Assert.Null(suggester.Suggest(Booking()));
    }

    [Theory]
    [InlineData(4, 1, true)]   // 0,80
    [InlineData(9, 2, true)]   // 0,82
    [InlineData(7, 2, false)]  // 0,78
    [InlineData(3, 1, false)]  // 0,75
    public void MajorityMustReachMinShare(int majority, int minority, bool expected)
    {
        var suggester = Suggester(Times(majority, Learned(Lebensmittel)), Times(minority, Learned(Drogerie)));

        var suggestion = suggester.Suggest(Booking());

        Assert.Equal(expected, suggestion is not null);
        if (suggestion is not null)
        {
            Assert.Equal((Lebensmittel, majority, majority + minority), (suggestion.CategoryId, suggestion.Matching, suggestion.Total));
        }
    }

    [Fact]
    public void RecentBookingsWeighMoreSoResortingTakesEffect()
    {
        var suggester = Suggester(
            Times(4, Learned(Lebensmittel, date: Today.AddYears(-3))),
            Times(3, Learned(Drogerie, date: Today.AddDays(-10))));

        var suggestion = suggester.Suggest(Booking());

        Assert.NotNull(suggestion);
        Assert.Equal((Drogerie, 3, 7), (suggestion.CategoryId, suggestion.Matching, suggestion.Total));
    }

    [Fact]
    public void WithoutRecentResortingOldMajorityIsNotEnough()
    {
        var options = Options with { HalfLife = TimeSpan.FromDays(100_000) };
        var suggester = CategorySuggester.FromHistory(
            Times(4, Learned(Lebensmittel, date: Today.AddYears(-3)))
                .Concat(Times(3, Learned(Drogerie, date: Today.AddDays(-10)))),
            options);

        Assert.Null(suggester.Suggest(Booking()));
    }

    [Fact]
    public void IncomeAndExpensesLearnSeparately()
    {
        var expensesOnly = Suggester(Times(3, Learned(Lebensmittel)));
        Assert.Null(expensesOnly.Suggest(Booking(amount: 15m)));

        var both = Suggester(Times(3, Learned(Lebensmittel)), Times(3, Learned(Erstattung, amount: 5m)));
        Assert.Equal(Erstattung, both.Suggest(Booking(amount: 15m))?.CategoryId);
        Assert.Equal(Lebensmittel, both.Suggest(Booking(amount: -15m))?.CategoryId);
    }

    [Fact]
    public void ZeroAmountGetsNoSuggestion()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel)));

        Assert.Null(suggester.Suggest(Booking(amount: 0m)));
    }

    [Fact]
    public void IbanIsAskedBeforeCounterparty()
    {
        var suggester = Suggester(
            Times(3, Learned(Lebensmittel, iban: ShopIban)),
            Times(3, Learned(Drogerie)));

        var suggestion = suggester.Suggest(Booking(iban: "de89 3704 0044 0532 0130 00"));

        Assert.Equal(new CategorySuggestion(Lebensmittel, SuggestionSource.Iban, 3, 3, ShopIban), suggestion);
    }

    [Fact]
    public void FallsBackToCounterpartyWhenIbanIsUnknown()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel, "MUSTERLADEN GMBH FIL. 4711", ShopIban)));

        var suggestion = suggester.Suggest(Booking("Musterladen", OtherIban));

        Assert.Equal(SuggestionSource.Counterparty, suggestion?.Source);
        Assert.Equal(Lebensmittel, suggestion?.CategoryId);
    }

    [Fact]
    public void UndecidedIbanFallsBackToCounterparty()
    {
        var suggester = Suggester(
            Times(2, Learned(Lebensmittel, "Musterladen", ShopIban)),
            Times(2, Learned(Drogerie, "Musterladen", ShopIban)),
            Times(3, Learned(Lebensmittel, "Beispielmarkt", ShopIban)));

        var suggestion = suggester.Suggest(Booking("Beispielmarkt", ShopIban));

        Assert.Equal(new CategorySuggestion(Lebensmittel, SuggestionSource.Counterparty, 3, 3, "BEISPIELMARKT"), suggestion);
    }

    [Fact]
    public void EmptyCounterpartyKeySaysNothing()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel, "GmbH 12345")));

        Assert.Null(suggester.Suggest(Booking("GmbH 67890")));
    }

    [Fact]
    public void IntermediariesAreSkippedForIbanAndCounterparty()
    {
        const string payPal = "PayPal (Europe) S.a r.l. et Cie, S.C.A.";
        var suggester = Suggester(Times(5, Learned(Lebensmittel, payPal, ShopIban)));

        Assert.Null(suggester.Suggest(Booking(payPal, ShopIban)));
    }

    [Fact]
    public void IntermediaryBookingsDoNotTeachTheirIban()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel, "Klarna Bank AB", ShopIban)));

        Assert.Null(suggester.Suggest(Booking("Musterladen", ShopIban)));
    }

    [Theory]
    [InlineData("PayPal (Europe) S.a r.l. et Cie, S.C.A.")]
    [InlineData("PAYPAL *MUSTERSHOP")]
    [InlineData("Amazon Payments Europe S.C.A.")]
    [InlineData("Klarna Bank AB (publ)")]
    public void DefaultRegisterKnowsCommonIntermediaries(string counterparty) =>
        Assert.True(IntermediaryRegister.Default.IsIntermediary(Booking(counterparty)));

    [Theory]
    [InlineData("Musterladen")]
    [InlineData("Paypalmuster Shop")]
    public void DefaultRegisterIgnoresOrdinaryCounterparties(string counterparty) =>
        Assert.False(IntermediaryRegister.Default.IsIntermediary(Booking(counterparty)));

    [Theory]
    [InlineData("VISA PAYPAL *MUSTERSHOP", "MUSTERSHOP")]
    [InlineData("PAYPAL *MUSTERSHOP", "MUSTERSHOP")]
    [InlineData("PAYPAL *MUSTERSHOP 1234", "MUSTERSHOP 1234")]
    [InlineData("KLARNA*MUSTERSHOP", "MUSTERSHOP")]
    [InlineData("VISA AMAZON PAY *MUSTERSHOP", "MUSTERSHOP")]
    public void MerchantIsTakenFromBehindTheStar(string counterparty, string expected)
    {
        Assert.True(IntermediaryRegister.Default.TryGetMerchant(counterparty, out var merchant));
        Assert.Equal(expected, merchant);
    }

    [Theory]
    [InlineData("PayPal (Europe) S.a r.l. et Cie, S.C.A.")]
    [InlineData("VISA PAYPAL")]
    [InlineData("PAYPAL *")]
    [InlineData("PAYPAL * 4711")]
    [InlineData("VISA MUSTERSHOP *EXTRA")]
    [InlineData("Musterladen")]
    public void NoMerchantWithoutStarOrRest(string counterparty) =>
        Assert.False(IntermediaryRegister.Default.TryGetMerchant(counterparty, out _));

    [Theory]
    [InlineData("VISA MUSTERSHOP")]
    [InlineData("PAYPAL *MUSTERSHOP")]
    [InlineData("VISA PAYPAL *MUSTERSHOP 1234")]
    [InlineData("KLARNA*MUSTERSHOP")]
    public void MerchantVariantsShareOneKey(string counterparty) =>
        Assert.Equal("MUSTERSHOP", CounterpartyKey.Normalize(IntermediaryRegister.Default.TryGetMerchant(counterparty, out var m) ? m : counterparty));

    [Fact]
    public void SuggestsViaMerchantBehindIntermediary()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel, "VISA PAYPAL *MUSTERSHOP")));

        var suggestion = suggester.Suggest(Booking("PAYPAL *MUSTERSHOP 77"));

        Assert.NotNull(suggestion);
        Assert.Equal((Lebensmittel, SuggestionSource.Counterparty, 3, 3, "MUSTERSHOP", true),
            (suggestion.CategoryId, suggestion.Source, suggestion.Matching, suggestion.Total, suggestion.Key, suggestion.ViaIntermediary));
    }

    [Fact]
    public void DirectCardPaymentsAndIntermediaryPaymentsLearnTogether()
    {
        var suggester = Suggester(Times(2, Learned(Lebensmittel, "VISA MUSTERSHOP")), Times(1, Learned(Lebensmittel, "PAYPAL *MUSTERSHOP")));

        Assert.Equal(Lebensmittel, suggester.Suggest(Booking("VISA MUSTERSHOP"))?.CategoryId);
        Assert.Equal(Lebensmittel, suggester.Suggest(Booking("VISA PAYPAL *MUSTERSHOP"))?.CategoryId);
    }

    [Fact]
    public void IntermediaryWithoutMerchantStaysWithoutSuggestion()
    {
        var suggester = Suggester(Times(5, Learned(Lebensmittel, "PayPal (Europe) S.a r.l. et Cie, S.C.A.")));

        Assert.Null(suggester.Suggest(Booking("PayPal (Europe) S.a r.l. et Cie, S.C.A.")));
    }

    [Fact]
    public void IbanOfTheIntermediaryIsNotUsedEvenWithMerchant()
    {
        var suggester = Suggester(Times(5, Learned(Lebensmittel, "PAYPAL *MUSTERSHOP", ShopIban)));

        Assert.Null(suggester.Suggest(Booking("Anderer Laden", ShopIban)));
        Assert.Equal(SuggestionSource.Counterparty, suggester.Suggest(Booking("PAYPAL *MUSTERSHOP", ShopIban))?.Source);
    }

    [Fact]
    public void RegisterIsExtensibleWithoutChangingTheSuggester()
    {
        var history = Times(3, Learned(Lebensmittel, "Testpay Shop")).ToList();
        var register = new IntermediaryRegister([new CounterpartyIntermediaryRule("Testpay", "Testpay")]);

        Assert.Null(CategorySuggester.FromHistory(history, Options, register).Suggest(Booking("Testpay Shop")));
        Assert.NotNull(CategorySuggester.FromHistory(history, Options, IntermediaryRegister.None).Suggest(Booking("Testpay Shop")));
    }

    [Fact]
    public void LearnBeforeIgnoresBookingsOnOrAfterTheCutoff()
    {
        var suggester = Suggester(
            Times(2, Learned(Lebensmittel, date: Today.AddDays(-5))),
            Times(1, Learned(Lebensmittel, date: Today)));

        Assert.NotNull(suggester.Suggest(Booking()));
        Assert.Null(suggester.Suggest(Booking(), learnBefore: Today));
    }

    [Fact]
    public void LaterBookingsCountFullyWithoutCutoff()
    {
        var suggester = Suggester(
            Times(3, Learned(Lebensmittel, date: Today.AddYears(-3))),
            Times(3, Learned(Drogerie, date: Today.AddYears(2))));

        Assert.Equal(Drogerie, suggester.Suggest(Booking())?.CategoryId);
    }

    [Fact]
    public void WeightHalvesPerHalfLife()
    {
        var halfLife = TimeSpan.FromDays(365);

        Assert.Equal(1.0, CategoryVote.WeightOf(Today, Today, halfLife));
        Assert.Equal(0.5, CategoryVote.WeightOf(Today.AddDays(-365), Today, halfLife), 9);
        Assert.Equal(0.25, CategoryVote.WeightOf(Today.AddDays(-730), Today, halfLife), 9);
        Assert.Equal(1.0, CategoryVote.WeightOf(Today.AddDays(30), Today, halfLife));
    }

    [Theory]
    [InlineData("Split")]
    [InlineData("Transfer")]
    [InlineData("SecurityTrade")]
    [InlineData("Categorized")]
    public void NoSuggestionForBookingsRulesWouldNotCategorize(string variant)
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel)));
        var transaction = variant switch
        {
            "Split" => Split(),
            "Transfer" => Transaction.Create(1, Today, -15m, "Musterladen", "", kind: TransactionKind.Transfer),
            "SecurityTrade" => Transaction.Create(1, Today, -15m, "Musterladen", "", kind: TransactionKind.SecurityTrade),
            _ => Transaction.Create(1, Today, -15m, "Musterladen", "", categoryId: Drogerie),
        };

        Assert.Null(suggester.Suggest(transaction));
    }

    [Fact]
    public void SuggestsForRegularUncategorizedTransaction()
    {
        var suggester = Suggester(Times(3, Learned(Lebensmittel, iban: ShopIban)));
        var transaction = Transaction.Create(1, Today, -15m, "Unbekannt", "");
        transaction.CounterpartyIban = ShopIban;

        Assert.Equal(SuggestionSource.Iban, suggester.Suggest(transaction)?.Source);
    }

    [Fact]
    public void LearningBaseTakesOnlyRegularUnsplitCategorizedTransactions()
    {
        var categorized = Transaction.Create(1, Today, -15m, "Musterladen", "Einkauf", categoryId: Lebensmittel);
        categorized.CounterpartyIban = ShopIban;

        Assert.Equal(new CategorizedBooking(Today, -15m, "Musterladen", ShopIban, "Einkauf", null, Lebensmittel),
            CategorizedBooking.From(categorized));
        Assert.Null(CategorizedBooking.From(Transaction.Create(1, Today, -15m, "Musterladen", "")));
        Assert.Null(CategorizedBooking.From(Split()));
        Assert.Null(CategorizedBooking.From(
            Transaction.Create(1, Today, -15m, "Eigenes Konto", "", categoryId: Lebensmittel, kind: TransactionKind.Transfer)));
    }

    [Fact]
    public void DefaultsAreTheMeasuredThresholds() =>
        Assert.Equal((2, 0.9, TimeSpan.FromDays(365)),
            (CategorySuggesterOptions.Default.MinCount, CategorySuggesterOptions.Default.MinShare, CategorySuggesterOptions.Default.HalfLife));

    [Theory]
    [InlineData(0, 0.8, 365)]
    [InlineData(3, 0.0, 365)]
    [InlineData(3, 1.1, 365)]
    [InlineData(3, 0.8, 0)]
    public void OptionsRejectInvalidValues(int minCount, double minShare, int halfLifeDays) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new CategorySuggesterOptions
        {
            MinCount = minCount, MinShare = minShare, HalfLife = TimeSpan.FromDays(halfLifeDays),
        });

    private static Transaction Split()
    {
        var transaction = Transaction.Create(1, Today, -15m, "Musterladen", "");
        transaction.SetAmountAndSplits(-15m, [new SplitLine(-10m, Lebensmittel), new SplitLine(-5m, null)]);
        return transaction;
    }
}
