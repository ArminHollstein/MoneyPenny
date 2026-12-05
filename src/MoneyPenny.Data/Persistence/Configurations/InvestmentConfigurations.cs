using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Data.Persistence.Configurations;

internal sealed class DepotConfiguration : IEntityTypeConfiguration<Depot>
{
    public void Configure(EntityTypeBuilder<Depot> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.DepotNumber).HasMaxLength(50);
        b.HasOne(x => x.Bank).WithMany().HasForeignKey(x => x.BankId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SettlementAccount).WithMany().HasForeignKey(x => x.SettlementAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SecurityConfiguration : IEntityTypeConfiguration<Security>
{
    public void Configure(EntityTypeBuilder<Security> b)
    {
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Isin).HasMaxLength(12).IsRequired();
        b.Property(x => x.Wkn).HasMaxLength(6);
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.Symbol).HasMaxLength(20);
        b.Property(x => x.FineWeightGrams).HasConversion(new ScaledDecimalConverter(ScaledDecimalConverter.Quantity));
        b.Property(x => x.TerPercent).HasConversion(new ScaledDecimalConverter(ScaledDecimalConverter.Rate));

        // Physische Edelmetalle haben keine ISIN (leerer Text) und dürfen mehrfach vorkommen.
        b.HasIndex(x => x.Isin).IsUnique().HasFilter("Isin <> ''");
    }
}

internal sealed class SecurityTransactionConfiguration : IEntityTypeConfiguration<SecurityTransaction>
{
    public void Configure(EntityTypeBuilder<SecurityTransaction> b)
    {
        var quantity = new ScaledDecimalConverter(ScaledDecimalConverter.Quantity);
        b.Property(x => x.Quantity).HasConversion(quantity);
        b.Property(x => x.Price).HasConversion(quantity);
        b.Property(x => x.SplitRatio).HasConversion(quantity);

        b.HasOne(x => x.Depot).WithMany().HasForeignKey(x => x.DepotId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Security).WithMany().HasForeignKey(x => x.SecurityId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.Volume);
        b.Ignore(x => x.ChangesQuantity);
        b.Ignore(x => x.RequiresSecurity);
        b.Ignore(x => x.CashAmount);
        b.Ignore(x => x.SettlementVolume);
        b.Ignore(x => x.CashKind);
        b.HasOne(x => x.CashTransaction).WithMany().HasForeignKey(x => x.CashTransactionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<SavingsPlan>().WithMany().HasForeignKey(x => x.SavingsPlanId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.DepotId, x.SecurityId, x.Date });
    }
}

internal sealed class SecurityPriceConfiguration : IEntityTypeConfiguration<SecurityPrice>
{
    public void Configure(EntityTypeBuilder<SecurityPrice> b)
    {
        b.Property(x => x.Price).HasConversion(new ScaledDecimalConverter(ScaledDecimalConverter.Quantity));
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.HasOne<Security>().WithMany().HasForeignKey(x => x.SecurityId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.SecurityId, x.Date, x.Source }).IsUnique();
    }
}

internal sealed class SavingsPlanConfiguration : IEntityTypeConfiguration<SavingsPlan>
{
    public void Configure(EntityTypeBuilder<SavingsPlan> b)
    {
        b.HasOne<Depot>().WithMany().HasForeignKey(x => x.DepotId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Security).WithMany().HasForeignKey(x => x.SecurityId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SavingsPlanSkipConfiguration : IEntityTypeConfiguration<SavingsPlanSkip>
{
    public void Configure(EntityTypeBuilder<SavingsPlanSkip> b)
    {
        b.HasOne<SavingsPlan>().WithMany().HasForeignKey(x => x.SavingsPlanId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.SavingsPlanId, x.DueDate }).IsUnique();
    }
}

internal sealed class TaxExemptionOrderConfiguration : IEntityTypeConfiguration<TaxExemptionOrder>
{
    public void Configure(EntityTypeBuilder<TaxExemptionOrder> b)
    {
        b.HasOne(x => x.Bank).WithMany().HasForeignKey(x => x.BankId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.BankId, x.Year }).IsUnique();
    }
}
