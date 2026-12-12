using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Data.Persistence.Configurations;

internal sealed class BankConfiguration : IEntityTypeConfiguration<Bank>
{
    public void Configure(EntityTypeBuilder<Bank> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Bic).HasMaxLength(11);
        b.Property(x => x.Color).HasMaxLength(9);
    }
}

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Iban).HasMaxLength(34);
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.Color).HasMaxLength(9);
        b.Property(x => x.ContractNumber).HasMaxLength(50);
        b.Property(x => x.InterestRate).HasConversion(new ScaledDecimalConverter(ScaledDecimalConverter.Rate));
        b.HasOne(x => x.Bank).WithMany(x => x.Accounts).HasForeignKey(x => x.BankId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.IsLiability);
    }
}

internal sealed class BalanceCheckpointConfiguration : IEntityTypeConfiguration<BalanceCheckpoint>
{
    public void Configure(EntityTypeBuilder<BalanceCheckpoint> b)
    {
        b.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.ImportBatch).WithMany().HasForeignKey(x => x.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.AccountId, x.Date });
    }
}
