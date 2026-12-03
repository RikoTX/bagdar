using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.Property(c => c.Name).HasMaxLength(200);
        builder.Property(c => c.Phone).HasMaxLength(32);
        builder.Property(c => c.WhatsAppId).HasMaxLength(32);
        builder.Property(c => c.TelegramId).HasMaxLength(32);
        builder.Property(c => c.TelegramUsername).HasMaxLength(64);
        builder.Property(c => c.Language).HasMaxLength(10);
        builder.HasIndex(c => new { c.BusinessId, c.WhatsAppId }).IsUnique().HasFilter("whats_app_id IS NOT NULL");
        builder.HasIndex(c => new { c.BusinessId, c.TelegramId }).IsUnique().HasFilter("telegram_id IS NOT NULL");
    }
}

internal sealed class ConsentConfiguration : IEntityTypeConfiguration<Consent>
{
    public void Configure(EntityTypeBuilder<Consent> builder)
    {
        builder.ToTable("consents");
        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Source).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<Customer>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.BusinessId, c.CustomerId, c.DecidedAt });
    }
}

internal sealed class ChannelAccountConfiguration : IEntityTypeConfiguration<ChannelAccount>
{
    public void Configure(EntityTypeBuilder<ChannelAccount> builder)
    {
        builder.ToTable("channel_accounts");
        builder.Property(a => a.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.ExternalId).HasMaxLength(64);
        builder.Property(a => a.DisplayName).HasMaxLength(64);
        builder.Property(a => a.VerifiedName).HasMaxLength(200);
        builder.Property(a => a.EncryptedToken).HasMaxLength(2000);
        builder.Property(a => a.WebhookSecretHash).HasMaxLength(64);

        // Один номер или бот — один бизнес: по нему входящее событие находит, чей это клиент
        builder.HasIndex(a => new { a.Channel, a.ExternalId }).IsUnique();
        builder.HasIndex(a => a.WebhookSecretHash).IsUnique().HasFilter("webhook_secret_hash IS NOT NULL");
    }
}

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversations");
        builder.Property(c => c.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.HandoffReason).HasMaxLength(500);
        builder.Property(c => c.HandoffKind).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Situation).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(c => new { c.BusinessId, c.CustomerId, c.Channel }).IsUnique();
        builder.HasIndex(c => new { c.BusinessId, c.LastMessageAt });
        builder.HasIndex(c => c.ChannelAccountId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages");
        builder.Property(m => m.Author).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.DeliveryStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Text).HasMaxLength(4096);
        builder.Property(m => m.ExternalId).HasMaxLength(256);
        builder.Property(m => m.DeliveryError).HasMaxLength(500);

        // Идемпотентность: повторный вебхук с тем же wamid не создаёт второе сообщение (AC-16)
        builder.HasIndex(m => m.ExternalId).IsUnique().HasFilter("external_id IS NOT NULL");
        builder.HasIndex(m => new { m.ConversationId, m.SentAt });
        builder.HasOne<Conversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        builder.ToTable("webhook_events");
        builder.Property(e => e.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Payload).HasColumnType("jsonb");
        builder.Property(e => e.Error).HasMaxLength(2000);
        builder.HasIndex(e => new { e.Status, e.CreatedAt });
    }
}

internal sealed class ActionRequestConfiguration : IEntityTypeConfiguration<Bagdar.Domain.Agent.ActionRequest>
{
    public void Configure(EntityTypeBuilder<Bagdar.Domain.Agent.ActionRequest> builder)
    {
        builder.ToTable("action_requests");
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.DraftText).HasMaxLength(4096);
        builder.Property(a => a.FinalText).HasMaxLength(4096);
        builder.Property(a => a.Reason).HasMaxLength(500);
        builder.Property(a => a.Error).HasMaxLength(1000);
        builder.HasIndex(a => new { a.BusinessId, a.Status, a.CreatedAt });
        builder.Property(a => a.Template).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(a => a.ConversationId);
        builder.HasIndex(a => a.IncidentId);
    }
}

internal sealed class AiCallConfiguration : IEntityTypeConfiguration<Bagdar.Domain.Agent.AiCall>
{
    public void Configure(EntityTypeBuilder<Bagdar.Domain.Agent.AiCall> builder)
    {
        builder.ToTable("ai_calls");
        builder.Property(a => a.Context).HasMaxLength(50);
        builder.Property(a => a.Model).HasMaxLength(200);
        builder.Property(a => a.Errors).HasMaxLength(2000);
        builder.HasIndex(a => new { a.BusinessId, a.CreatedAt });
    }
}

internal sealed class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> builder)
    {
        builder.ToTable("leads", t => t.HasCheckConstraint("ck_leads_amount", "amount >= 0"));
        builder.Property(l => l.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Temperature).HasConversion<string>().HasMaxLength(10);
        builder.Property(l => l.PromoCode).HasMaxLength(100);
        builder.Property(l => l.Need).HasMaxLength(1000);
        builder.Property(l => l.TemperatureReason).HasMaxLength(500);
        builder.Property(l => l.NextStep).HasMaxLength(500);
        builder.Property(l => l.RefusalReason).HasMaxLength(500);
        builder.HasIndex(l => new { l.BusinessId, l.Stage });
        builder.HasIndex(l => l.ConversationId);
        builder.HasOne<Conversation>().WithMany().HasForeignKey(l => l.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Customer>().WithMany().HasForeignKey(l => l.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => l.PostId);
        builder.HasOne<Bagdar.Domain.Content.Post>().WithMany().HasForeignKey(l => l.PostId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales", t => t.HasCheckConstraint("ck_sales_amount", "amount > 0"));
        builder.HasIndex(s => s.LeadId);
        builder.HasOne<Lead>().WithMany().HasForeignKey(s => s.LeadId).OnDelete(DeleteBehavior.Cascade);
    }
}
