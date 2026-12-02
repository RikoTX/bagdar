using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class BusinessConfiguration : IEntityTypeConfiguration<Business>
{
    public void Configure(EntityTypeBuilder<Business> builder)
    {
        builder.ToTable("businesses", t => t.HasCheckConstraint("ck_businesses_autonomy_stage", "autonomy_stage BETWEEN 1 AND 3"));
        builder.Property(b => b.Name).HasMaxLength(200);
        builder.Property(b => b.Niche).HasMaxLength(200);
        builder.Property(b => b.City).HasMaxLength(100);
        builder.Property(b => b.WhatsAppNumber).HasMaxLength(32);
        builder.Property(b => b.InstagramUsername).HasMaxLength(30);
        builder.Property(b => b.TelegramUsername).HasMaxLength(32);
        builder.Property(b => b.ScheduleJson).HasColumnName("schedule").HasColumnType("jsonb");
        builder.Property(b => b.Delivery).HasMaxLength(2000);
        builder.Property(b => b.Payment).HasMaxLength(2000);
        builder.Property(b => b.Tone).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.FieldUpdatedAtJson).HasColumnName("field_updated_at").HasColumnType("jsonb");
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("memberships");
        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);

        // Первая версия: один пользователь — один бизнес (раздел 3).
        builder.HasIndex(m => m.UserId).IsUnique();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
        {
            t.HasCheckConstraint("ck_products_price", "price >= 0");
            t.HasCheckConstraint("ck_products_direct_cost", "direct_cost >= 0");
        });
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.Variant).HasMaxLength(200);
    }
}

internal sealed class FaqItemConfiguration : IEntityTypeConfiguration<FaqItem>
{
    public void Configure(EntityTypeBuilder<FaqItem> builder)
    {
        builder.ToTable("faq_items");
        builder.Property(f => f.Question).HasMaxLength(500);
        builder.Property(f => f.Answer).HasMaxLength(2000);
        builder.Property(f => f.Language).HasMaxLength(10);
    }
}

internal sealed class PromotionConfiguration : IEntityTypeConfiguration<Promotion>
{
    public void Configure(EntityTypeBuilder<Promotion> builder)
    {
        builder.ToTable("promotions", t => t.HasCheckConstraint("ck_promotions_period", "ends_on IS NULL OR starts_on IS NULL OR ends_on >= starts_on"));
        builder.Property(p => p.Title).HasMaxLength(200);
        builder.Property(p => p.Terms).HasMaxLength(1000);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.Property(a => a.ActorType).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Action).HasMaxLength(100);
        builder.Property(a => a.ObjectType).HasMaxLength(100);
        builder.Property(a => a.AiProposalJson).HasColumnName("ai_proposal").HasColumnType("jsonb");
        builder.Property(a => a.BeforeJson).HasColumnName("before").HasColumnType("jsonb");
        builder.Property(a => a.AfterJson).HasColumnName("after").HasColumnType("jsonb");
        builder.HasIndex(a => new { a.BusinessId, a.CreatedAt });
    }
}

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("invitations");
        builder.Property(i => i.Name).HasMaxLength(200);
        builder.Property(i => i.Email).HasMaxLength(256);
        builder.Property(i => i.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.TokenHash).HasMaxLength(64);
        builder.HasIndex(i => i.TokenHash).IsUnique();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(i => i.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
