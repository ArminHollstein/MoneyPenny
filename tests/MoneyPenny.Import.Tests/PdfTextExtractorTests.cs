using MoneyPenny.Import.Pdf;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MoneyPenny.Import.Tests;

public class PdfTextExtractorTests
{
    [Fact]
    public void JoinsWordsOfOneRow_LeftToRight_AndKeepsRowsTopDown()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        // Die Standardschrift des PDF-Writers kennt keine Umlaute, daher "Stk.".
        // Absichtlich nicht in Lesereihenfolge geschrieben und mit leicht versetzter Grundlinie.
        page.AddText("2,5", 10, new PdfPoint(400, 700), font);
        page.AddText("Nominale", 10, new PdfPoint(50, 700), font);
        page.AddText("Kurs", 10, new PdfPoint(50, 685), font);
        page.AddText("Stk.", 10, new PdfPoint(200, 701), font);
        page.AddText("EUR", 10, new PdfPoint(200, 685), font);
        page.AddText("42,2199", 10, new PdfPoint(400, 685), font);

        var lines = PdfTextExtractor.ExtractLines(builder.Build());

        Assert.Equal(["Nominale Stk. 2,5", "Kurs EUR 42,2199"], lines);
    }
}
