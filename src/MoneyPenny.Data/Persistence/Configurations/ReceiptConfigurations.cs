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
        b.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.SetNull);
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
    }
}
