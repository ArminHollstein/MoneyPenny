using MoneyPenny.Application.Receipts;

namespace MoneyPenny.Application.Tests;

public class TextLineBuilderTests
{
    private static PositionedWord Word(string text, double left, double top, double width = 40, double height = 10) =>
        new(text, left, top, width, height);

    [Fact]
    public void Build_JoinsWordsOfOneRow_LeftToRight_AndKeepsRowsTopDown()
    {
        var lines = TextLineBuilder.Build(
        [
            Word("1,09", 300, 41), Word("H-MILCH", 10, 40, 60), Word("SUMME", 10, 70), Word("1,5%", 75, 39), Word("3,47", 300, 71),
        ]);

        Assert.Equal(["H-MILCH 1,5%" + TextLineBuilder.ColumnGap + "1,09", "SUMME" + TextLineBuilder.ColumnGap + "3,47"], lines);
    }

    [Fact]
    public void Build_SeparatesNeighbouringRows_EvenWhenCloseTogether()
    {
        var lines = TextLineBuilder.Build([Word("A", 10, 0), Word("B", 10, 11), Word("C", 10, 22)]);

        Assert.Equal(["A", "B", "C"], lines);
    }

    [Fact]
    public void Build_KeepsPriceWithDescenderInTheArticleLine()
    {
        // Das Komma reicht unter die Grundlinie: Rahmen höher und tiefer als der des Artikels (Werte wie aus der Windows-OCR).
        var lines = TextLineBuilder.Build([Word("Milch", 40, 107, 86, 22), Word("1,09", 592, 109, 67, 31), Word("Bananen", 42, 169, 119, 20)]);

        Assert.Equal(["Milch  1,09", "Bananen"], lines);
    }

    [Fact]
    public void Build_StraightensSkewedPhoto()
    {
        // Bon um etwa 3° geneigt: Auf 300 Punkt Breite sinkt die Zeile um 15 – mehr als eine Zeilenhöhe.
        const double slope = 0.05;
        PositionedWord Skewed(string text, double left, double row) => Word(text, left, row + slope * (left + 20));

        var words = new[] { Skewed("Bananen", 10, 40), Skewed("2,38", 300, 40), Skewed("Pfand", 10, 52), Skewed("-0,25", 300, 52) };

        Assert.NotEqual(2, TextLineBuilder.Build(words).Count);
        Assert.Equal(["Bananen  2,38", "Pfand  -0,25"], TextLineBuilder.Build(words, slope));
    }

    [Fact]
    public void EstimateSlope_IsMedianOfLineGroups_IgnoringSingleWordsAndShortGroups()
    {
        IReadOnlyList<PositionedWord>[] groups =
        [
            [Word("a", 0, 0), Word("b", 200, 10)],     // 0,05
            [Word("c", 0, 50), Word("d", 200, 60)],    // 0,05
            [Word("e", 0, 100), Word("f", 200, 140)],  // 0,2 – Ausreißer
            [Word("g", 0, 200)],
            [Word("h", 0, 300), Word("i", 5, 330)],    // zu kurz
        ];

        Assert.Equal(0.05, TextLineBuilder.EstimateSlope(groups), 6);
        Assert.Equal(0, TextLineBuilder.EstimateSlope([]));
    }

    [Fact]
    public void Build_IgnoresEmptyWords()
    {
        Assert.Empty(TextLineBuilder.Build([Word(" ", 0, 0), Word("x", 0, 0, height: 0)]));
    }
}

public class ReceiptFileTypeTests
{
    [Fact]
    public void Detect_RecognizesFormatsByContent()
    {
        Assert.Equal(ReceiptFileKind.Pdf, ReceiptFileType.Detect("%PDF-1.7"u8));
        Assert.Equal(ReceiptFileKind.Jpeg, ReceiptFileType.Detect([0xFF, 0xD8, 0xFF, 0xE1]));
        Assert.Equal(ReceiptFileKind.Png, ReceiptFileType.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal(ReceiptFileKind.Heic, ReceiptFileType.Detect([0, 0, 0, 0x18, .. "ftypheic"u8, 0, 0]));
        Assert.Equal(ReceiptFileKind.Heic, ReceiptFileType.Detect([0, 0, 0, 0x18, .. "ftypmif1"u8, 0, 0]));
    }

    [Fact]
    public void Detect_IsUnknownForOtherOrShortContent()
    {
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFileType.Detect([0, 0, 0, 0x18, .. "ftypisom"u8, 0, 0])); // MP4-Video
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFileType.Detect("Hallo"u8));
        Assert.Equal(ReceiptFileKind.Unknown, ReceiptFileType.Detect([]));
    }

    [Fact]
    public void MediaTypeOf_NamesTheStoredType()
    {
        Assert.Equal("image/jpeg", ReceiptFileType.MediaTypeOf(ReceiptFileKind.Jpeg));
        Assert.Equal("application/pdf", ReceiptFileType.MediaTypeOf(ReceiptFileKind.Pdf));
    }
}
