using Bagdar.Domain.Market;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class CompetitorConfiguration : IEntityTypeConfiguration<Competitor>
{
    public void Configure(EntityTypeBuilder<Competitor> builder)
    {
        builder.ToTable("competitors");
        builder.Property(c => c.Name).HasMaxLength(200);
        builder.Property(c => c.Account).HasMaxLength(300);

        // Строка «наш бизнес» в сравнении одна
        builder.HasIndex(c => c.BusinessId).IsUnique().HasFilter("is_self");
        builder.HasMany(c => c.Values).WithOne().HasForeignKey(v => v.CompetitorId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CompetitorValueConfiguration : IEntityTypeConfiguration<CompetitorValue>
{
    public void Configure(EntityTypeBuilder<CompetitorValue> builder)
    {
        builder.ToTable("competitor_values");
        builder.Property(v => v.Criterion).HasConversion<string>().HasMaxLength(30);
        builder.Property(v => v.Source).HasConversion<string>().HasMaxLength(30);
        builder.Property(v => v.Number).HasPrecision(18, 2);
        builder.Property(v => v.Text).HasMaxLength(500);
        builder.HasIndex(v => new { v.CompetitorId, v.Criterion }).IsUnique();
    }
}

internal sealed class PartnerConfiguration : IEntityTypeConfiguration<Partner>
{
    public void Configure(EntityTypeBuilder<Partner> builder)
    {
        builder.ToTable("partners");
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.Account).HasMaxLength(300);
        builder.Property(p => p.Niche).HasMaxLength(200);
        builder.Property(p => p.City).HasMaxLength(100);
        builder.Property(p => p.SharedAudienceReason).HasMaxLength(500);
        builder.Property(p => p.Notes).HasMaxLength(1000);
        builder.Property(p => p.ProposalStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.ProposalDraft).HasMaxLength(2000);
        builder.Property(p => p.ProposalText).HasMaxLength(2000);
        builder.HasIndex(p => new { p.BusinessId, p.CreatedAt });
    }
}
