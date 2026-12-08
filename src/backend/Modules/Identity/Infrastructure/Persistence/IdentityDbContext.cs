using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.BuildingBlocks.Domain.Security;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.Persistence;

public class IdentityDbContext : IdentityUserContext<BuildyUser, Guid>
{
    private readonly ICurrentTenant _currentTenant;

    /// <summary>
    /// Typed options: with several module contexts registered, the non-generic DbContextOptions
    /// service resolves to whichever context was registered last.
    /// </summary>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options, ICurrentTenant currentTenant)
        : this((DbContextOptions)options, currentTenant)
    {
    }

    /// <summary>For derived contexts (tests) that carry their own options type.</summary>
    protected IdentityDbContext(DbContextOptions options, ICurrentTenant currentTenant)
        : base(options)
    {
        _currentTenant = currentTenant;
    }

    public Guid? CurrentTenantId => _currentTenant.TenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PlatformFeatureFlag> PlatformFeatureFlags => Set<PlatformFeatureFlag>();

    internal DbSet<PlatformAuditLog> PlatformAuditLogs => Set<PlatformAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("identity");
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BuildyUser>(entity =>
        {
            entity.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.CreatedAt).IsRequired();
            entity.HasIndex(user => user.NormalizedEmail)
                .HasDatabaseName("EmailIndex")
                .IsUnique()
                .HasFilter("[NormalizedEmail] IS NOT NULL");
        });

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("Tenants");
            entity.HasKey(tenant => tenant.Id);
            entity.Property(tenant => tenant.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(tenant => tenant.Name);
            entity.Property(tenant => tenant.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(tenant => tenant.StatusReason).HasMaxLength(Tenant.MaxStatusReasonLength);
            entity.HasIndex(tenant => new { tenant.Status, tenant.CreatedAt });
            entity.Ignore(tenant => tenant.IsSuspended);
        });

        modelBuilder.Entity<TenantMembership>(entity =>
        {
            entity.ToTable("TenantMemberships");
            entity.HasKey(membership => membership.Id);
            entity.Property(membership => membership.Role).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(membership => new { membership.TenantId, membership.UserId }).IsUnique();
            entity.HasIndex(membership => new { membership.UserId, membership.IsActive });
            entity.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(membership => membership.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<BuildyUser>()
                .WithMany()
                .HasForeignKey(membership => membership.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasKey(token => token.Id);
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(token => token.UserSecurityStamp).HasMaxLength(36).IsRequired();
            entity.Property(token => token.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(32);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.TenantId, token.UserId, token.ExpiresAt });
            entity.HasOne<BuildyUser>()
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlatformFeatureFlag>(entity =>
        {
            entity.ToTable("FeatureFlags", "platform");
            entity.HasKey(flag => flag.Name);
            entity.Property(flag => flag.Name).HasMaxLength(100);
            entity.HasData(new PlatformFeatureFlag
            {
                Name = PlatformFeatureFlagNames.RedisCacheEnabled,
                IsEnabled = false
            });
        });

        modelBuilder.Entity<PlatformAuditLog>(entity =>
        {
            entity.ToTable("AuditLogs", "platform");
            entity.HasKey(auditLog => auditLog.Id);
            entity.Property(auditLog => auditLog.Permission).HasMaxLength(100).IsRequired();
            entity.Property(auditLog => auditLog.Action).HasMaxLength(100).IsRequired();
            entity.Property(auditLog => auditLog.ResourceType).HasMaxLength(100).IsRequired();
            entity.Property(auditLog => auditLog.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(auditLog => auditLog.Outcome).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(auditLog => auditLog.Reason).HasMaxLength(500);
            entity.Property(auditLog => auditLog.CorrelationId).HasMaxLength(128).IsRequired();
            entity.HasIndex(auditLog => new
            {
                auditLog.Category,
                auditLog.OccurredAtUtc,
                auditLog.Id
            });
            entity.HasIndex(auditLog => new
            {
                auditLog.TargetTenantId,
                auditLog.OccurredAtUtc
            });
            entity.HasIndex(auditLog => new
            {
                auditLog.TargetUserId,
                auditLog.OccurredAtUtc
            });
        });

        TenantPersistenceConventions.ApplyQueryFilters(modelBuilder, this, nameof(CurrentTenantId));
    }

    public override int SaveChanges()
    {
        ValidateTenantWrites();
        ValidatePlatformAuditWrites();
        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateTenantWrites();
        ValidatePlatformAuditWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ValidateTenantWrites();
        ValidatePlatformAuditWrites();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ValidateTenantWrites();
        ValidatePlatformAuditWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateTenantWrites()
    {
        TenantPersistenceConventions.ValidateWrites(ChangeTracker, _currentTenant.TenantId);
    }

    private void ValidatePlatformAuditWrites()
    {
        if (ChangeTracker.Entries<PlatformAuditLog>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Platform audit records are append-only.");
        }
    }
}
