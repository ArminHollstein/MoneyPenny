using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Persistence.Configurations;

internal sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> b)
    {
        b.Property(x => x.Merchant).HasMaxLength(200);
        // Wird die Buchung gelöscht, bleibt der Bon samt Artikeln und Preisen erhalten – nur ohne Verknüpfung.
        // Ein Bon gehört immer zu einer Buchung: Verschwindet sie (auch mit ihrem Konto), verschwindet er mit.
        b.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Images).WithOne().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.TransactionId);
        b.HasIndex(x => x.PurchaseDate);
        b.Ignore(x => x.ItemsTotal);
        b.Ignore(x => x.Difference);
    }
}

internal sealed class ReceiptItemConfiguration : IEntityTypeConfiguration<ReceiptItem>
{
    public void Configure(EntityTypeBuilder<ReceiptItem> b)
    {
        b.Property(x => x.Text).HasMaxLength(200);
        b.Property(x => x.Quantity).HasConversion(new ScaledDecimalConverter(ScaledDecimalConverter.Quantity));
        b.HasOne(x => x.Article).WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => x.ArticleId);
        b.Ignore(x => x.UnitPriceOrAmount);
    }
}

/// <summary>Die Wortlisten liegen als JSON-Spalten (Primitive Collections von EF Core).</summary>
internal sealed class ReceiptProfileConfiguration : IEntityTypeConfiguration<ReceiptProfile>
{
    public void Configure(EntityTypeBuilder<ReceiptProfile> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Ignore(x => x.IsBuiltIn);
    }
}

internal sealed class ReceiptFileConfiguration : IEntityTypeConfiguration<ReceiptFile>
{
    public void Configure(EntityTypeBuilder<ReceiptFile> b)
    {
        b.Property(x => x.Hash).HasMaxLength(64);
        b.HasIndex(x => x.Hash).IsUnique();
        // Wird der Bon gelöscht, bleibt die Datei bekannt (dann wie ignoriert) – sie soll nicht erneut auftauchen.
        b.HasOne(x => x.Receipt).WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.SetNull);
        b.Ignore(x => x.IsIgnored);
    }
}

internal sealed class ReceiptImageConfiguration : IEntityTypeConfiguration<ReceiptImage>
{
    public void Configure(EntityTypeBuilder<ReceiptImage> b)
    {
        b.Property(x => x.MediaType).HasMaxLength(100);
    }
}

internal sealed class ArticleConfiguration : IEntityTypeConfiguration<Article>
{
    public void Configure(EntityTypeBuilder<Article> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Key).HasMaxLength(200);
        b.Property(x => x.MerchantKey).HasMaxLength(200);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.Key, x.MerchantKey });
        b.HasMany(x => x.Aliases).WithOne().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Verschwindet einer der beiden Artikel (gelöscht oder zusammengeführt), entfällt auch die Markierung.</summary>
internal sealed class DismissedArticlePairConfiguration : IEntityTypeConfiguration<DismissedArticlePair>
{
    public void Configure(EntityTypeBuilder<DismissedArticlePair> b)
    {
        b.HasOne<Article>().WithMany().HasForeignKey(x => x.FirstArticleId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Article>().WithMany().HasForeignKey(x => x.SecondArticleId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.FirstArticleId, x.SecondArticleId }).IsUnique();
    }
}

internal sealed class ArticleAliasConfiguration : IEntityTypeConfiguration<ArticleAlias>
{
    public void Configure(EntityTypeBuilder<ArticleAlias> b)
    {
        b.Property(x => x.Key).HasMaxLength(200);
        b.Property(x => x.MerchantKey).HasMaxLength(200);
        b.HasIndex(x => new { x.Key, x.MerchantKey });
    }
}
