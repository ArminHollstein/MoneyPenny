using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Data.Persistence.Configurations;

internal sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> b)
    {
        b.Property(x => x.Amount);
        b.Property(x => x.Counterparty).HasMaxLength(200);
        b.Property(x => x.CounterpartyIban).HasMaxLength(34);
        b.Property(x => x.Purpose).HasMaxLength(1000);
        b.Property(x => x.BookingText).HasMaxLength(100);
        b.Property(x => x.ImportHash).HasMaxLength(64);

        b.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(x => x.Splits).WithOne().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Tags).WithMany(x => x.Transactions).UsingEntity("TransactionTags");

        b.HasIndex(x => new { x.AccountId, x.BookingDate });
        b.HasIndex(x => x.BookingDate);
        b.HasIndex(x => x.ImportHash);

        b.Ignore(x => x.IsSplit);
        b.Ignore(x => x.IsCategorized);
        b.Ignore(x => x.SingleCategoryId);
        b.Ignore(x => x.CountsAsIncomeOrExpense);
    }
}

internal sealed class TransactionSplitConfiguration : IEntityTypeConfiguration<TransactionSplit>
{
    public void Configure(EntityTypeBuilder<TransactionSplit> b)
    {
        b.Property(x => x.Note).HasMaxLength(200);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> b)
    {
        b.HasOne(x => x.OutgoingTransaction).WithOne().HasForeignKey<Transfer>(x => x.OutgoingTransactionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.IncomingTransaction).WithOne().HasForeignKey<Transfer>(x => x.IncomingTransactionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.Property(x => x.Name).HasMaxLength(50).IsRequired().UseCollation("NOCASE");
        b.Property(x => x.Color).HasMaxLength(9);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class ImportProfileConfiguration : IEntityTypeConfiguration<ImportProfile>
{
    public void Configure(EntityTypeBuilder<ImportProfile> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
    }
}

internal sealed class TextReplacementConfiguration : IEntityTypeConfiguration<TextReplacement>
{
    public void Configure(EntityTypeBuilder<TextReplacement> b)
    {
        b.Property(x => x.Search).HasMaxLength(200).IsRequired();
        b.Property(x => x.Replacement).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.Search).IsUnique();
    }
}

/// <summary>Der alte Stand liegt als JSON in einer Spalte – er wird nur beim Rückgängigmachen als Ganzes gelesen.</summary>
internal sealed class PendingRestorePointConfiguration : IEntityTypeConfiguration<PendingRestorePoint>
{
    public void Configure(EntityTypeBuilder<PendingRestorePoint> b)
    {
        b.HasOne<Transaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Snapshot).HasConversion(
            snapshot => JsonSerializer.Serialize(snapshot, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<PendingSnapshot>(json, JsonSerializerOptions.Default)!);
        b.HasIndex(x => x.ImportBatchId);
    }
}

internal sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> b)
    {
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ImportProfile>().WithMany().HasForeignKey(x => x.ImportProfileId).OnDelete(DeleteBehavior.SetNull);
        b.Ignore(x => x.ChangedOpening);
    }
}
