using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tests;

/// <summary>Alle Namen sind erfunden.</summary>
public sealed class MaskedTextFilterTests
{
    private readonly TransactionMasker _masker = new(CounterpartyClassifier.CreateDefault(), new PseudonymRegistry());

    private MaskedTransaction Masked(string counterparty, string purpose = "", string category = "Wohnen › Miete",
        string? bookingText = "Überweisung") =>
        _masker.Mask(new TransactionListItem(1, 10, "Girokonto", new DateOnly(2026, 11, 3), null, counterparty, purpose,
            "Geheime Notiz", -500m, TransactionKind.Regular, category, null, true, false, ["Fix"], null, null, bookingText));

    private static bool Matches(MaskedTransaction t, string text) => MaskedTextFilter.Matches(t, MaskedTextFilter.Terms(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoSearchText_MatchesEverything(string? text) => Assert.True(Matches(Masked("Stadtwerke Musterstadt GmbH"), text!));

    [Theory]
    [InlineData("stadtwerke")]
    [InlineData("STADTWERKE musterstadt")]
    [InlineData("abschlag")]
    [InlineData("wohnen")]
    [InlineData("Miete")]
    [InlineData("fix")]
    [InlineData("überweisung")]
    public void VisibleTextMatches_IgnoringCase(string text) =>
        Assert.True(Matches(Masked("Stadtwerke Musterstadt GmbH", "Abschlag November"), text));

    [Fact]
    public void AllTermsMustMatch()
    {
        var transaction = Masked("Stadtwerke Musterstadt GmbH", "Abschlag November");

        Assert.True(Matches(transaction, "stadtwerke november"));
        Assert.False(Matches(transaction, "stadtwerke dezember"));
    }

    [Fact]
    public void PersonsRealName_IsNotFound_BecauseItIsNotVisible()
    {
        var transaction = Masked("Max Mustermann", "Miete von Max Mustermann");

        Assert.False(Matches(transaction, "Mustermann"));
        Assert.False(Matches(transaction, "Max"));
        Assert.True(Matches(transaction, "Gegenseite"));
    }

    /// <summary>
    /// Das Orakel, vor dem die Regel schützt: Mit Regex oder Kennungen ließe sich ein maskierter Name Buchstabe für
    /// Buchstabe erraten. Hier ist alles bloßer Text und trifft nichts.
    /// </summary>
    [Theory]
    [InlineData("z:/^M/")]
    [InlineData("/Muster.*/")]
    [InlineData("g:Mustermann")]
    [InlineData("^Max")]
    [InlineData(".*")]
    [InlineData("M*")]
    [InlineData("[M]ustermann")]
    [InlineData("Muster?ann")]
    public void RegexAndOperatorSyntax_IsPlainText_AndCannotProbeMaskedNames(string text)
    {
        var transaction = Masked("Max Mustermann", "Miete von Max Mustermann");

        Assert.False(Matches(transaction, text));
    }

    [Fact]
    public void NoteAndFullIban_AreNeverSearchable()
    {
        var transaction = Masked("Stadtwerke Musterstadt GmbH");

        Assert.False(Matches(transaction, "Geheime"));
        Assert.False(Matches(transaction, "Notiz"));
    }
}
