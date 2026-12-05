using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoneyPenny.Domain.Counterparties;

namespace MoneyPenny.Data.Persistence.Configurations;

internal sealed class CounterpartyLinkConfiguration : IEntityTypeConfiguration<CounterpartyLink>
{
    public void Configure(EntityTypeBuilder<CounterpartyLink> b)
    {
        b.Property(x => x.Key).HasMaxLength(500).IsRequired();
        b.Property(x => x.Url).HasMaxLength(2000).IsRequired();
        b.HasIndex(x => x.Key).IsUnique();
    }
}
