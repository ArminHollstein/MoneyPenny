using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.Data.Tests;

/// <summary>Eigene Händlerformate speichern und beim Einlesen anwenden – mit erfundenem Händler.</summary>
public class ReceiptProfileServiceTests
{
    private static readonly ReceiptProfileInput Musterladen =
        new("Musterladen", ["Musterladen"], ["Betrag"], ["Sparpreis"], [], ["Payback"]);

    private sealed class FakeReader(params string[] lines) : IReceiptTextReader
    {
        public Task<ReceiptText> ReadAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult(new ReceiptText(lines.Select(l => l.Replace("|", TextLineBuilder.ColumnGap)).ToList(), ReceiptTextSource.Ocr));

        public Task<IReadOnlyList<ReceiptText>> ReadOcrVariantsAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReceiptText>>([]);
    }

    private sealed class FakeImages : IReceiptImagePreparer
    {
        public Task<PreparedImage> PrepareAsync(byte[] content, CancellationToken ct = default) =>
            Task.FromResult(new PreparedImage(content, "image/jpeg"));
    }

    [Fact]
    public async Task OwnProfiles_AreSavedChangedAndDeleted_AndListedBeforeTheBuiltInOnes()
    {
        await using var db = await TestDatabase.CreateAsync();
        var service = new ReceiptProfileService(db.Factory);

        var id = await service.SaveAsync(null, Musterladen);
        await service.SaveAsync(null, Musterladen with { Name = "Anderer Markt", Keywords = ["Anderer Markt"] });
        await service.SaveAsync(id, Musterladen with { DepositLabels = ["Kiste"] });

        var all = await service.GetAllAsync();
        Assert.Equal(["Anderer Markt", "Musterladen", "Lidl", "Aldi", "Edeka"], all.Select(p => p.Name));
        Assert.Equal(["KISTE"], all[1].DepositLabels);
        Assert.Equal(["BETRAG"], all[1].TotalLabels);
        await Assert.ThrowsAsync<DomainException>(() => service.SaveAsync(null, Musterladen with { Name = " musterladen " }));

        await service.DeleteAsync(id);

        Assert.Equal(["Anderer Markt", "Lidl", "Aldi", "Edeka"], (await service.GetAllAsync()).Select(p => p.Name));
    }

    [Fact]
    public async Task Prepare_ReadsTheReceiptWithTheOwnProfile()
    {
        await using var db = await TestDatabase.CreateAsync();
        var receipts = new ReceiptService(db.Factory, new ReceiptRecognizer(new FakeReader(
            "MUSTERLADEN Filiale 7", "Milch|1,09 A", "Sparpreis|-0,10", "Payback-Punkte|12,00", "Betrag|0,99", "28.11.2026 14:23"),
            new ReceiptParser()), new FakeImages());

        var before = (await receipts.PrepareAsync([1])).Draft;
        await new ReceiptProfileService(db.Factory).SaveAsync(null, Musterladen);
        var after = (await receipts.PrepareAsync([1])).Draft;

        Assert.Equal(("Allgemein", (decimal?)null), (before.Layout, before.Total));
        Assert.Equal(("Musterladen", "Musterladen", (decimal?)0.99m, true), (after.Layout, after.Merchant, after.Total, after.IsBalanced));
        Assert.Equal([DraftItemKind.Article, DraftItemKind.Discount], after.Items.Select(i => i.Kind));
    }
}
