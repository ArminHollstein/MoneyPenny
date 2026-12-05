using MoneyPenny.Application.Receipts;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.Import.Tests;

/// <summary>Auswahl unter mehreren Lesarten über die Summenkontrolle – mit erfundenen Bontexten.</summary>
public class ReceiptRecognizerTests
{
    private static ReceiptText Text(ReceiptTextSource source, params string[] lines) =>
        new(lines.Select(l => l.Replace("|", TextLineBuilder.ColumnGap)).ToList(), source);

    private sealed class FakeReader(ReceiptText first, params ReceiptText[] variants) : IReceiptTextReader
    {
        public int VariantCalls { get; private set; }

        public Task<ReceiptText> ReadAsync(byte[] content, CancellationToken ct = default) => Task.FromResult(first);

        public Task<IReadOnlyList<ReceiptText>> ReadOcrVariantsAsync(byte[] content, CancellationToken ct = default)
        {
            VariantCalls++;
            return Task.FromResult<IReadOnlyList<ReceiptText>>(variants);
        }
    }

    private static readonly ReceiptText Balanced =
        Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Bananen|2,38 A", "Summe|3,47");

    [Fact]
    public async Task BalancedFirstReading_NeedsNoFurtherReadings()
    {
        var reader = new FakeReader(Text(ReceiptTextSource.PdfText, "ALDI", "Milch|1,09 A", "Bananen|2,38 A", "Summe|3,47", "28.11.26 10:00"));

        var draft = await new ReceiptRecognizer(reader, new ReceiptParser()).RecognizeAsync([]);

        Assert.Equal(ReceiptTextSource.PdfText, draft.Source);
        Assert.Equal(0, reader.VariantCalls);
    }

    [Fact]
    public async Task UnbalancedTextLayer_IsReplacedByTheBalancedOcrReading()
    {
        var reader = new FakeReader(
            Text(ReceiptTextSource.PdfText, "ALDI", "Milch|1 099 A", "Bananen|2,38 A", "Summe|3,47"),
            Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,e9 A", "Summe|3,47"),
            Balanced);

        var draft = await new ReceiptRecognizer(reader, new ReceiptParser()).RecognizeAsync([]);

        Assert.Equal(ReceiptTextSource.Ocr, draft.Source);
        Assert.True(draft.IsBalanced);
        Assert.Equal(2, draft.Items.Count);
    }

    [Fact]
    public async Task MissingDate_IsTakenFromAnotherReading_AndItsWarningDisappears()
    {
        var reader = new FakeReader(
            Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Summe|3,47", "Datum 28,11.2026"),
            Balanced);

        var draft = await new ReceiptRecognizer(reader, new ReceiptParser()).RecognizeAsync([]);

        Assert.True(draft.IsBalanced);
        Assert.Equal(new DateOnly(2026, 11, 28), draft.PurchaseDate);
        Assert.DoesNotContain(ReceiptDraft.NoDateWarning, draft.Warnings);
    }

    [Fact]
    public async Task WithoutBetterReading_TheFirstStays()
    {
        var first = Text(ReceiptTextSource.PdfText, "ALDI", "Milch|1,09 A", "Summe|3,47");
        var reader = new FakeReader(first, Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Summe|3,47"));

        var draft = await new ReceiptRecognizer(reader, new ReceiptParser()).RecognizeAsync([]);

        Assert.Equal(ReceiptTextSource.PdfText, draft.Source);
    }

    [Fact]
    public async Task NoSingleReadingBalances_TheCombinedOneWins()
    {
        var reader = new FakeReader(
            Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,", "Bananen|2,", "Summe|3,47"),
            Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Bananen|2,", "Summe|3,47"),
            Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,", "Bananen|2,38 A", "Summe|3,47"));

        var draft = await new ReceiptRecognizer(reader, new ReceiptParser()).RecognizeAsync([]);

        Assert.True(draft.IsBalanced);
        Assert.Equal([1.09m, 2.38m], draft.Items.Select(i => i.Amount));
        Assert.DoesNotContain(draft.Items, i => i.AmountFromTotal);
    }

    [Fact]
    public void Better_PrefersGenuinePricesOverOnesFilledFromTheTotal()
    {
        var parser = new ReceiptParser();
        var filled = parser.Parse(Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Kaffee", "Bananen|2,38 A", "Summe|8,46"));
        var genuine = parser.Parse(Text(ReceiptTextSource.Ocr, "ALDI", "Milch|1,09 A", "Kaffee|4,99 A", "Bananen|2,38 A", "Summe|8,46"));

        Assert.True(ReceiptRecognizer.Better(genuine, filled));
        Assert.False(ReceiptRecognizer.Better(filled, genuine));
    }
}
