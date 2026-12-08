using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.Modules.Sites.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Sites.Infrastructure.Persistence;

public class SitesDbContext : ModuleDbContext
{
    /// <summary>
    /// Typed options: with several module contexts registered, the non-generic DbContextOptions
    /// service resolves to whichever context was registered last (Tarea 15B).
    /// </summary>
    public SitesDbContext(
        DbContextOptions<SitesDbContext> options,
        ICurrentTenant currentTenant,
        IDomainEventDispatcher domainEventDispatcher)
        : this((DbContextOptions)options, currentTenant, domainEventDispatcher)
    {
    }

    /// <summary>For derived contexts (tests) that carry their own options type.</summary>
    protected SitesDbContext(
        DbContextOptions options,
        ICurrentTenant currentTenant,
        IDomainEventDispatcher domainEventDispatcher)
        : base(options, currentTenant, domainEventDispatcher)
    {
    }

    protected override string SchemaName => "sites";

    public DbSet<Website> Websites => Set<Website>();
    public DbSet<Template> Templates => Set<Template>();
    public DbSet<Page> Pages => Set<Page>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Component> Components => Set<Component>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();
    public DbSet<LeadNotificationReceipt> LeadNotifications => Set<LeadNotificationReceipt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Website>(entity =>
        {
            entity.ToTable("Websites");
            entity.HasKey(w => w.Id);
            entity.Property(w => w.Id).ValueGeneratedNever();
            entity.Property(w => w.Name).HasMaxLength(150).IsRequired();
            entity.Property(w => w.Slug).HasMaxLength(63).IsRequired();
            entity.Property(w => w.Description).HasMaxLength(500);
            entity.Property(w => w.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(w => w.PublishedUrl).HasMaxLength(300);
            entity.Property(w => w.CustomDomain).HasMaxLength(255);
            entity.Property(w => w.CustomDomainStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(w => w.CustomDomainVerificationToken).HasMaxLength(120);
            entity.Property(w => w.SslStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(w => w.GlobalStylesJson).IsRequired();
            entity.Property(w => w.SeoJson).IsRequired();
            entity.Property(w => w.SettingsJson).IsRequired();
            entity.Property(w => w.WhatsAppJson).IsRequired();
            entity.Property(w => w.PublishedSnapshotJson);

            // The slug is the public free subdomain ({slug}.{BaseDomain}): unique across all tenants.
            entity.HasIndex(w => w.Slug).IsUnique();
            entity.HasIndex(w => new { w.TenantId, w.Status });
            // A custom domain points to one website across the platform (public host resolution).
            entity.HasIndex(w => w.CustomDomain).IsUnique().HasFilter("[CustomDomain] IS NOT NULL");

            entity.HasMany(w => w.Pages)
                .WithOne()
                .HasForeignKey(p => p.WebsiteId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(w => w.Pages).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Page>(entity =>
        {
            entity.ToTable("Pages");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).ValueGeneratedNever();
            entity.Property(p => p.Title).HasMaxLength(150).IsRequired();
            entity.Property(p => p.Slug).HasMaxLength(120).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(500);
            entity.Property(p => p.SeoTitle).HasMaxLength(200).IsRequired();
            entity.Property(p => p.SeoDescription).HasMaxLength(500).IsRequired();
            entity.Property(p => p.SeoKeywords).HasMaxLength(500).IsRequired();
            entity.Property(p => p.OgImageUrl).HasMaxLength(500);
            // Optimistic concurrency for the builder: a stale save fails instead of overwriting.
            entity.Property(p => p.UpdatedAtUtc).IsConcurrencyToken();

            entity.HasIndex(p => new { p.TenantId, p.WebsiteId, p.Slug }).IsUnique();
            entity.HasIndex(p => new { p.WebsiteId, p.Order });

            entity.HasMany(p => p.Sections)
                .WithOne()
                .HasForeignKey(s => s.PageId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(p => p.Sections).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Section>(entity =>
        {
            entity.ToTable("Sections");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Id).ValueGeneratedNever();
            entity.Property(s => s.Type).HasMaxLength(40).IsRequired();
            entity.Property(s => s.Name).HasMaxLength(120);
            entity.Property(s => s.PropsJson).IsRequired();
            entity.Property(s => s.StylesJson).IsRequired();

            entity.HasIndex(s => new { s.TenantId, s.PageId, s.Order });

            entity.HasMany(s => s.Components)
                .WithOne()
                .HasForeignKey(c => c.SectionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(s => s.Components).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Component>(entity =>
        {
            entity.ToTable("Components");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).ValueGeneratedNever();
            entity.Property(c => c.Type).HasMaxLength(40).IsRequired();
            entity.Property(c => c.Name).HasMaxLength(120);
            entity.Property(c => c.PropsJson).IsRequired();
            entity.Property(c => c.StylesJson).IsRequired();

            entity.HasIndex(c => new { c.TenantId, c.SectionId, c.Order });
        });

        modelBuilder.Entity<Template>(entity =>
        {
            entity.ToTable("Templates");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).ValueGeneratedNever();
            entity.Property(t => t.Name).HasMaxLength(100).IsRequired();
            entity.Property(t => t.DisplayName).HasMaxLength(150).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(500).IsRequired();
            entity.Property(t => t.Category).HasMaxLength(50).IsRequired();
            entity.Property(t => t.PreviewImageUrl).HasMaxLength(500).IsRequired();
            entity.Property(t => t.ThumbnailUrl).HasMaxLength(500).IsRequired();
            entity.Property(t => t.Version).HasMaxLength(20).IsRequired();
            entity.HasIndex(t => t.Name).IsUnique();
            entity.HasIndex(t => new { t.IsActive, t.Category });
            // System templates (global catalog, not tenant-owned) with fixed ids, created by the migration.
            entity.HasData(TemplateSeeder.CreateDefaultTemplates());
        });

        modelBuilder.Entity<Lead>(entity =>
        {
            entity.ToTable("Leads");
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Id).ValueGeneratedNever();
            entity.Property(l => l.Source).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(l => l.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(l => l.DataJson).IsRequired();
            entity.Property(l => l.Notes).HasMaxLength(1000);
            entity.HasIndex(l => new { l.TenantId, l.WebsiteId, l.CreatedAtUtc });
        });

        modelBuilder.Entity<MediaFile>(entity =>
        {
            entity.ToTable("MediaFiles");
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Id).ValueGeneratedNever();
            entity.Property(m => m.FileName).HasMaxLength(255).IsRequired();
            entity.Property(m => m.OriginalName).HasMaxLength(255).IsRequired();
            entity.Property(m => m.MimeType).HasMaxLength(100).IsRequired();
            entity.Property(m => m.BlobPath).HasMaxLength(500).IsRequired();
            entity.Property(m => m.Url).HasMaxLength(500).IsRequired();
            entity.Property(m => m.AltText).HasMaxLength(255);
            entity.HasIndex(m => new { m.TenantId, m.WebsiteId });
        });

        modelBuilder.Entity<LeadNotificationReceipt>(entity =>
        {
            entity.ToTable("LeadNotifications");
            entity.HasKey(r => r.IdempotencyKey);
            entity.Property(r => r.IdempotencyKey).HasMaxLength(80);
            entity.HasIndex(r => r.LeadId);
        });

        base.OnModelCreating(modelBuilder);
    }
}
