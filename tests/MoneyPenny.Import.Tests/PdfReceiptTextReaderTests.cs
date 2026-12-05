using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using MoneyPenny.Import.Receipts;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MoneyPenny.Import.Tests;

public class PdfReceiptTextReaderTests
{
    private static readonly PdfReceiptTextReader Reader = new();

    [Fact]
    public void Read_DigitalReceipt_KeepsColumnsAndPageOrder()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Courier);
        var first = builder.AddPage(PageSize.A6);
        first.AddText("MUSTERLADEN", 10, new PdfPoint(20, 380), font);
        first.AddText("1,09", 10, new PdfPoint(220, 350), font);
        first.AddText("H-MILCH 1,5%", 10, new PdfPoint(20, 350), font);
        var second = builder.AddPage(PageSize.A6);
        second.AddText("SUMME", 10, new PdfPoint(20, 380), font);
        second.AddText("3,47", 10, new PdfPoint(220, 380), font);

        var text = Reader.Read(builder.Build());

        Assert.Equal(ReceiptTextSource.PdfText, text.Source);
        Assert.Equal(["MUSTERLADEN", "H-MILCH 1,5%" + TextLineBuilder.ColumnGap + "1,09", "SUMME" + TextLineBuilder.ColumnGap + "3,47"],
            text.Lines);
    }

    [Fact]
    public void Read_PdfWithoutText_IsEmpty()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(PageSize.A6);

        Assert.True(Reader.Read(builder.Build()).IsEmpty);
    }

    [Fact]
    public void Read_DamagedPdf_ReportsDomainError()
    {
        Assert.Throws<DomainException>(() => Reader.Read("%PDF-1.7 kaputt"u8.ToArray()));
    }
}
