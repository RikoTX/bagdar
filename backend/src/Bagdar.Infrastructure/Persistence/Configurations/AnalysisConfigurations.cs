using Bagdar.Domain.Analyses;
using Bagdar.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class AnalysisResultConfiguration : IEntityTypeConfiguration<AnalysisResult>
{
    public void Configure(EntityTypeBuilder<AnalysisResult> builder)
    {
        builder.ToTable("analysis_results", t => t.HasCheckConstraint("ck_analysis_results_version", "version >= 1"));
        builder.Property(a => a.Tool).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.ParametersJson).HasColumnName("parameters").HasColumnType("jsonb");
        builder.Property(a => a.SourcesJson).HasColumnName("sources").HasColumnType("jsonb");
        builder.Property(a => a.ResultJson).HasColumnName("result").HasColumnType("jsonb");
        builder.Property(a => a.AiExplanationJson).HasColumnName("ai_explanation").HasColumnType("jsonb");
        builder.Property(a => a.InputHash).HasMaxLength(64);
        builder.Property(a => a.FormulaVersion).HasMaxLength(20);
        builder.Property(a => a.ReviewComment).HasMaxLength(2000);

        // Одна версия с данным номером в серии.
        builder.HasIndex(a => new { a.SeriesId, a.Version }).IsUnique();
        builder.HasIndex(a => new { a.BusinessId, a.Status });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ApprovalConfiguration : IEntityTypeConfiguration<Approval>
{
    public void Configure(EntityTypeBuilder<Approval> builder)
    {
        builder.ToTable("approvals");
        builder.Property(a => a.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Comment).HasMaxLength(2000);
        builder.HasIndex(a => a.AnalysisResultId).IsUnique();
        builder.HasOne<AnalysisResult>().WithMany().HasForeignKey(a => a.AnalysisResultId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
