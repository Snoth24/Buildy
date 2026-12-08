using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Buildy.Modules.Billing.Domain.Usage;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Persistence;

public class BillingDbContext : ModuleDbContext
{
    /// <summary>
    /// Typed options: with several module contexts registered, the non-generic DbContextOptions
    /// service resolves to whichever context was registered last.
    /// </summary>
    public BillingDbContext(
        DbContextOptions<BillingDbContext> options,
        ICurrentTenant currentTenant,
        IDomainEventDispatcher domainEventDispatcher)
        : this((DbContextOptions)options, currentTenant, domainEventDispatcher)
    {
    }

    /// <summary>For derived contexts (tests) that carry their own options type.</summary>
    protected BillingDbContext(
        DbContextOptions options,
        ICurrentTenant currentTenant,
        IDomainEventDispatcher domainEventDispatcher)
        : base(options, currentTenant, domainEventDispatcher)
    {
    }

    protected override string SchemaName => "billing";

    public DbSet<BillingPlan> Plans => Set<BillingPlan>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<BillingPayment> Payments => Set<BillingPayment>();

    public DbSet<BillingUsage> Usages => Set<BillingUsage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BillingPlan>(entity =>
        {
            entity.ToTable("Plans");
            entity.HasKey(plan => plan.Id);
            entity.HasIndex(plan => plan.Code).IsUnique();
            entity.Property(plan => plan.Code).HasMaxLength(32).IsRequired();
            entity.Property(plan => plan.Name).HasMaxLength(100).IsRequired();
            entity.Property(plan => plan.Currency).HasMaxLength(3).IsRequired();
            entity.Property(plan => plan.MonthlyPriceMinorUnits).IsRequired();
            entity.HasData(BuiltInPlans.All);
        });

        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.ToTable("Subscriptions");
            entity.HasKey(subscription => subscription.Id);
            entity.HasIndex(subscription => subscription.TenantId).IsUnique();
            entity.HasAlternateKey(subscription => new { subscription.TenantId, subscription.Id });
            entity.HasIndex(subscription => subscription.PendingPaymentReference)
                .IsUnique()
                .HasFilter("[PendingPaymentReference] IS NOT NULL");
            entity.Property(subscription => subscription.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(subscription => subscription.PendingPaymentReference).HasMaxLength(80);
            entity.HasOne<BillingPlan>()
                .WithMany()
                .HasForeignKey(subscription => subscription.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<BillingPlan>()
                .WithMany()
                .HasForeignKey(subscription => subscription.PendingPlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingPayment>(entity =>
        {
            entity.ToTable("Payments");
            entity.HasKey(payment => payment.Id);
            entity.HasIndex(payment => payment.ProviderReference).IsUnique();
            entity.HasIndex(payment => new { payment.TenantId, payment.Status, payment.DueAt });
            entity.Property(payment => payment.ProviderReference).HasMaxLength(80).IsRequired();
            entity.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
            entity.Property(payment => payment.Instructions).HasMaxLength(500).IsRequired();
            entity.Property(payment => payment.Purpose).HasConversion<string>().HasMaxLength(20);
            entity.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasOne<Subscription>()
                .WithMany()
                .HasForeignKey(payment => new { payment.TenantId, payment.SubscriptionId })
                .HasPrincipalKey(subscription => new { subscription.TenantId, subscription.Id })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<BillingPlan>()
                .WithMany()
                .HasForeignKey(payment => payment.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingUsage>(entity =>
        {
            entity.ToTable("Usage");
            entity.HasKey(usage => usage.Id);
            entity.HasIndex(usage => new
            {
                usage.TenantId,
                usage.LimitCode,
                usage.ScopeKey,
                usage.PeriodStart
            }).IsUnique();
            entity.Property(usage => usage.LimitCode).HasMaxLength(40).IsRequired();
            entity.Property(usage => usage.ScopeKey).HasMaxLength(100).IsRequired();
            entity.Property(usage => usage.ConcurrencyStamp).IsConcurrencyToken();
        });
    }
}
