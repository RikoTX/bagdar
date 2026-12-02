using System.Reflection;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Members;
using Bagdar.Domain.Sales;
using Bagdar.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Infrastructure.Persistence;

public sealed class BagdarDbContext : IdentityUserContext<AppUser, Guid>
{
    private static readonly MethodInfo ApplyBusinessFilterMethod = typeof(BagdarDbContext)
        .GetMethod(nameof(ApplyBusinessFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly IBusinessContext _businessContext;
    private readonly TimeProvider _timeProvider;

    public BagdarDbContext(
        DbContextOptions<BagdarDbContext> options,
        IBusinessContext businessContext,
        TimeProvider timeProvider)
        : base(options)
    {
        _businessContext = businessContext;
        _timeProvider = timeProvider;
    }

    public DbSet<Business> Businesses => Set<Business>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<FaqItem> FaqItems => Set<FaqItem>();

    public DbSet<Promotion> Promotions => Set<Promotion>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<AnalysisResult> AnalysisResults => Set<AnalysisResult>();

    public DbSet<Approval> Approvals => Set<Approval>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SalesDataset> SalesDatasets => Set<SalesDataset>();

    public DbSet<SaleRecord> SaleRecords => Set<SaleRecord>();

    /// <summary>Бизнес текущего запроса. EF подставляет значение в глобальные фильтры при каждом запросе.</summary>
    private Guid? CurrentBusinessId => _businessContext.BusinessId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasPostgresExtension("vector");

        builder.Entity<AppUser>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.Name).HasMaxLength(200);
        });
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        builder.ApplyConfigurationsFromAssembly(typeof(BagdarDbContext).Assembly);

        // Бизнес виден только сам себе, остальные данные — по business_id (DATA-9.0, ROLE-03).
        builder.Entity<Business>().HasQueryFilter(b => b.Id == CurrentBusinessId);

        foreach (var entityType in builder.Model.GetEntityTypes().ToList())
        {
            if (typeof(IBusinessScoped).IsAssignableFrom(entityType.ClrType))
            {
                ApplyBusinessFilterMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, [builder]);
            }
        }
    }

    private void ApplyBusinessFilter<TEntity>(ModelBuilder builder)
        where TEntity : class, IBusinessScoped
    {
        var entity = builder.Entity<TEntity>();
        entity.HasQueryFilter(e => e.BusinessId == CurrentBusinessId);
        entity.HasIndex(e => e.BusinessId);
        entity.HasOne<Business>()
            .WithMany()
            .HasForeignKey(e => e.BusinessId)
            .OnDelete(typeof(TEntity) == typeof(AuditLogEntry) ? DeleteBehavior.Restrict : DeleteBehavior.Cascade);
    }

    private void ApplyRules()
    {
        var now = _timeProvider.GetUtcNow();
        var currentBusinessId = _businessContext.BusinessId;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is AuditLogEntry && entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Журнал действий только дополняется: изменять и удалять записи нельзя (NFR-11).");
            }

            if (entry.Entity is Entity entity)
            {
                if (entry.State == EntityState.Added)
                {
                    entity.CreatedAt = now;
                    entity.UpdatedAt = now;
                }
                else if (entry.State == EntityState.Modified)
                {
                    entity.UpdatedAt = now;
                    entry.Property(nameof(Entity.CreatedAt)).IsModified = false;
                }
            }

            if (entry.Entity is IBusinessScoped scoped && entry.State is EntityState.Added or EntityState.Modified)
            {
                if (scoped.BusinessId == Guid.Empty)
                {
                    scoped.BusinessId = currentBusinessId
                        ?? throw new InvalidOperationException($"Нельзя сохранить {entry.Metadata.ClrType.Name}: бизнес не определён.");
                }
                else if (currentBusinessId is not null && scoped.BusinessId != currentBusinessId)
                {
                    throw new InvalidOperationException($"Нельзя сохранить {entry.Metadata.ClrType.Name} в чужой бизнес.");
                }
            }
        }
    }
}
