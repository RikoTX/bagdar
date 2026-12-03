using Bagdar.Domain.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("posts");
        builder.Property(p => p.Format).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Goal).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Segment).HasMaxLength(300);
        builder.Property(p => p.Offer).HasMaxLength(300);
        builder.Property(p => p.CodeWord).HasMaxLength(40);
        builder.Property(p => p.Topic).HasMaxLength(300);
        builder.Property(p => p.AiDraft).HasMaxLength(4000);
        builder.Property(p => p.FinalText).HasMaxLength(4000);
        builder.Property(p => p.Link).HasMaxLength(500);

        // Кодовое слово уникально в бизнесе (FR-1102)
        builder.HasIndex(p => new { p.BusinessId, p.CodeWord }).IsUnique();
        builder.HasIndex(p => new { p.BusinessId, p.PublishOn });
    }
}

internal sealed class PostMetricConfiguration : IEntityTypeConfiguration<PostMetric>
{
    public void Configure(EntityTypeBuilder<PostMetric> builder)
    {
        builder.ToTable("post_metrics");
        builder.Property(m => m.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.SkipRate3s).HasPrecision(5, 2);
        builder.Property(m => m.AverageWatchSeconds).HasPrecision(8, 2);
        builder.HasOne<Post>().WithMany().HasForeignKey(m => m.PostId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => new { m.PostId, m.SnapshotOn });
    }
}

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("expenses");
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Campaign).HasMaxLength(200);
        builder.Property(e => e.Note).HasMaxLength(500);
        builder.HasOne<Post>().WithMany().HasForeignKey(e => e.PostId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.BusinessId, e.SpentOn });
    }
}

internal sealed class WeeklyReportConfiguration : IEntityTypeConfiguration<WeeklyReport>
{
    public void Configure(EntityTypeBuilder<WeeklyReport> builder)
    {
        builder.ToTable("weekly_reports");
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.DataJson).HasColumnType("jsonb");
        builder.HasIndex(r => new { r.BusinessId, r.CreatedAt });
    }
}

internal sealed class DecisionConfiguration : IEntityTypeConfiguration<Decision>
{
    public void Configure(EntityTypeBuilder<Decision> builder)
    {
        builder.ToTable("decisions");
        builder.Property(d => d.RuleCode).HasMaxLength(20);
        builder.Property(d => d.Recommendation).HasMaxLength(500);
        builder.Property(d => d.HumanDecision).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.Comment).HasMaxLength(1000);
        builder.Property(d => d.Outcome).HasMaxLength(1000);
        builder.HasOne<Post>().WithMany().HasForeignKey(d => d.PostId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => new { d.PostId, d.CreatedAt });
    }
}
