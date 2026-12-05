using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.App.Tests;

/// <summary>Vorbelegung des Formate-Dialogs; Speichern prüfen die Tests von <see cref="ReceiptProfileService"/>.</summary>
public class ReceiptProfileEditorTests
{
    private static ReceiptProfileEditorViewModel Editor() => new(new ReceiptProfileService(null!));

    [Fact]
    public void BuiltInProfile_OpensAsCopy_WithItsWords()
    {
        var editor = Editor();

        editor.Initialize(BuiltInReceiptProfiles.All.Single(p => p.Name == "Lidl"));

        Assert.True(editor.IsCopy);
        Assert.Equal("Kassenbon-Format anpassen", editor.Title);
        Assert.Equal(("Lidl", "LIDL", "LIDL PLUS", ""), (editor.Name, editor.KeywordsText, editor.DiscountLabelsText, editor.TotalLabelsText));
    }

    [Fact]
    public void NewProfile_TakesTheTemplateFromTheReceipt_AndShowsTheStandardWords()
    {
        var editor = Editor();

        editor.Initialize(null, new ReceiptProfileInput("Bäckerei Musterkorn", ["Bäckerei Musterkorn"], [], [], [], []));

        Assert.False(editor.IsCopy);
        Assert.Equal("Neues Kassenbon-Format", editor.Title);
        Assert.Equal(("Bäckerei Musterkorn", "Bäckerei Musterkorn"), (editor.Name, editor.KeywordsText));
        Assert.StartsWith("Standard: ZU ZAHLEN, ", editor.DefaultTotalText);
    }
}
