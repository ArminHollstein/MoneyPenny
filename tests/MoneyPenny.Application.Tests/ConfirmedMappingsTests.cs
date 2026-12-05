using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Tests;

public class ConfirmedMappingsTests
{
    private static readonly string[] Header = ["Buchung", "Valuta", "Betrag"];

    [Fact]
    public void Confirm_StoresMappingPerHeader_IgnoringCaseAndWhitespace()
    {
        var profile = new ImportProfile();
        var columns = new CsvColumns { BookingDate = 0, Amount = 2 };

        ConfirmedMappings.Confirm(profile, Header, columns);

        Assert.Equal(columns, ConfirmedMappings.Find(profile, [" buchung", "VALUTA ", "Betrag"]));
        Assert.Null(ConfirmedMappings.Find(profile, ["Buchung", "Valuta", "Notiz", "Betrag"]));
    }

    [Fact]
    public void Confirm_ReplacesEarlierMappingForSameHeader()
    {
        var profile = new ImportProfile();
        ConfirmedMappings.Confirm(profile, Header, new CsvColumns { Amount = 1 });
        ConfirmedMappings.Confirm(profile, Header, new CsvColumns { Amount = 2 });

        Assert.Equal(2, ConfirmedMappings.Find(profile, Header)!.Amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("kaputt")]
    public void InvalidStoredJson_IsTreatedAsEmpty(string stored)
    {
        Assert.Null(ConfirmedMappings.Find(new ImportProfile { ConfirmedMappings = stored }, Header));
    }
}
