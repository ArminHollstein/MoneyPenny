using MoneyPenny.Import.Csv;

namespace MoneyPenny.Import.Tests;

public class CsvTokenizerTests
{
    [Fact]
    public void SplitsSimpleLinesAndTrims()
    {
        var records = CsvTokenizer.Tokenize("a; b ;c\r\n1;2;3", ";");

        Assert.Equal(["a", "b", "c"], records[0].Cells);
        Assert.Equal(["1", "2", "3"], records[1].Cells);
    }

    [Fact]
    public void QuotedFieldsKeepDelimitersQuotesAndLineBreaks()
    {
        var records = CsvTokenizer.Tokenize("x;\"Zweck; mit \"\"Zitat\"\"\nzweite Zeile\";y\nnext;row;z", ";");

        Assert.Equal(2, records.Count);
        Assert.Equal("Zweck; mit \"Zitat\"\nzweite Zeile", records[0].Cells[1]);
        Assert.Equal(3, records[1].LineNumber);
    }

    [Fact]
    public void SkipsBlankLinesButCountsThem()
    {
        var records = CsvTokenizer.Tokenize("a;b\n\n;\nc;d\n", ";");

        Assert.Equal([1, 4], records.Select(r => r.LineNumber));
    }

    [Fact]
    public void KeepsEmptyCells()
    {
        Assert.Equal(["1", "", "3"], CsvTokenizer.Tokenize("1;;3", ";")[0].Cells);
    }
}
