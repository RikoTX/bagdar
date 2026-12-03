using Bagdar.Domain.Crisis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class IncidentConfiguration : IEntityTypeConfiguration<Incident>
{
    public void Configure(EntityTypeBuilder<Incident> builder)
    {
        builder.ToTable("incidents");
        builder.Property(i => i.Title).HasMaxLength(200);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.SuggestedLevel).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.SuggestedLevelReason).HasMaxLength(500);
        builder.Property(i => i.Level).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.FaultType).HasConversion<string>().HasMaxLength(30);
        builder.Property(i => i.What).HasMaxLength(2000);
        builder.Property(i => i.WhenText).HasMaxLength(500);
        builder.Property(i => i.Where).HasMaxLength(500);
        builder.Property(i => i.WhoAffected).HasMaxLength(1000);
        builder.Property(i => i.Evidence).HasMaxLength(2000);
        builder.Property(i => i.ActionsTaken).HasMaxLength(2000);
        builder.Property(i => i.Remedy).HasMaxLength(2000);
        builder.Property(i => i.Measures).HasMaxLength(2000);
        builder.Property(i => i.Contact).HasMaxLength(500);
        builder.HasIndex(i => new { i.BusinessId, i.Status, i.CreatedAt });
        builder.HasIndex(i => i.ConversationId);
    }
}

internal sealed class IncidentStepConfiguration : IEntityTypeConfiguration<IncidentStep>
{
    public void Configure(EntityTypeBuilder<IncidentStep> builder)
    {
        builder.ToTable("incident_steps");
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Notes).HasMaxLength(4000);
        builder.HasIndex(s => new { s.IncidentId, s.Number }).IsUnique();
        builder.HasOne<Incident>().WithMany().HasForeignKey(s => s.IncidentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PlaybookConfiguration : IEntityTypeConfiguration<Bagdar.Domain.Playbooks.Playbook>
{
    public void Configure(EntityTypeBuilder<Bagdar.Domain.Playbooks.Playbook> builder)
    {
        builder.ToTable("playbooks");
        builder.Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Note).HasMaxLength(1000);
        builder.HasIndex(p => new { p.BusinessId, p.Type, p.Version }).IsUnique();
    }
}
