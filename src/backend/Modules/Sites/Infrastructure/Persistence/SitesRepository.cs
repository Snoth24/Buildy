using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Sites.Infrastructure.Persistence;

public sealed class SitesRepository(SitesDbContext dbContext) : ISitesRepository
{
    public Task<Website?> GetWebsiteAsync(Guid websiteId, CancellationToken ct = default) =>
        dbContext.Websites.FirstOrDefaultAsync(w => w.Id == websiteId, ct);

    public Task<Website?> GetWebsiteWithPagesAsync(Guid websiteId, CancellationToken ct = default) =>
        dbContext.Websites
            .Include(w => w.Pages)
                .ThenInclude(p => p.Sections)
                    .ThenInclude(s => s.Components)
            .AsSplitQuery()
            .FirstOrDefaultAsync(w => w.Id == websiteId, ct);

    public Task<Page?> GetPageWithSectionsAsync(Guid pageId, CancellationToken ct = default) =>
        dbContext.Pages
            .Include(p => p.Sections)
                .ThenInclude(s => s.Components)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == pageId, ct);

    public Task<Template?> GetTemplateAsync(Guid templateId, CancellationToken ct = default) =>
        dbContext.Templates.FirstOrDefaultAsync(t => t.Id == templateId && t.IsActive, ct);

    public async Task<IReadOnlyList<MediaFile>> ListMediaFilesAsync(
        Guid? websiteId,
        int page,
        int pageSize,
        CancellationToken ct = default) =>
        await dbContext.MediaFiles
            .Where(media => websiteId == null || media.WebsiteId == websiteId)
            .OrderByDescending(media => media.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

    public Task<int> CountMediaFilesAsync(Guid? websiteId, CancellationToken ct = default) =>
        dbContext.MediaFiles.CountAsync(media => websiteId == null || media.WebsiteId == websiteId, ct);

    public Task<MediaFile?> GetMediaFileAsync(Guid mediaFileId, CancellationToken ct = default) =>
        dbContext.MediaFiles.FirstOrDefaultAsync(media => media.Id == mediaFileId, ct);

    public Task<MediaFile?> GetPublicMediaFileAsync(Guid mediaFileId, CancellationToken ct = default) =>
        dbContext.MediaFiles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(media => media.Id == mediaFileId && media.WebsiteId != null)
            .Where(media => dbContext.Websites.IgnoreQueryFilters().Any(website => website.Id == media.WebsiteId))
            .FirstOrDefaultAsync(ct);

    public async Task AddMediaFileAsync(MediaFile mediaFile, CancellationToken ct = default) =>
        await dbContext.MediaFiles.AddAsync(mediaFile, ct);

    public void RemoveMediaFile(MediaFile mediaFile) =>
        dbContext.MediaFiles.Remove(mediaFile);

    public async Task<IReadOnlyList<Lead>> ListLeadsAsync(
        Guid? websiteId,
        int page,
        int pageSize,
        CancellationToken ct = default) =>
        await dbContext.Leads
            .Where(lead => websiteId == null || lead.WebsiteId == websiteId)
            .OrderByDescending(lead => lead.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

    public Task<Lead?> GetLeadAsync(Guid leadId, CancellationToken ct = default) =>
        dbContext.Leads.FirstOrDefaultAsync(lead => lead.Id == leadId, ct);

    public Task<int> CountLeadsAsync(Guid? websiteId, CancellationToken ct = default) =>
        dbContext.Leads.CountAsync(lead => websiteId == null || lead.WebsiteId == websiteId, ct);

    public Task<int> CountLeadsForFormAsync(Guid formId, CancellationToken ct = default) =>
        dbContext.Leads.CountAsync(lead => lead.FormId == formId, ct);

    public async Task AddLeadAsync(Lead lead, CancellationToken ct = default) =>
        await dbContext.Leads.AddAsync(lead, ct);

    public Task<bool> WebsiteSlugExistsAsync(string slug, Guid? excludeWebsiteId = null, CancellationToken ct = default) =>
        dbContext.Websites
            .IgnoreQueryFilters()
            .AnyAsync(
                w => w.Slug == slug && (!excludeWebsiteId.HasValue || w.Id != excludeWebsiteId.Value),
                ct);

    public Task<bool> CustomDomainExistsAsync(string domain, Guid? excludeWebsiteId = null, CancellationToken ct = default) =>
        dbContext.Websites
            .IgnoreQueryFilters()
            .AnyAsync(
                w => w.CustomDomain == domain && (!excludeWebsiteId.HasValue || w.Id != excludeWebsiteId.Value),
                ct);

    public async Task<Guid?> FindWebsiteIdForHostAsync(string? slug, string? customDomain, CancellationToken ct = default)
    {
        var websites = dbContext.Websites.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrEmpty(customDomain))
        {
            var byDomain = await websites
                .Where(w => w.CustomDomain == customDomain && w.CustomDomainStatus == DomainStatus.Verified)
                .Select(w => (Guid?)w.Id)
                .FirstOrDefaultAsync(ct);
            if (byDomain is not null)
            {
                return byDomain;
            }
        }

        return string.IsNullOrEmpty(slug)
            ? null
            : await websites.Where(w => w.Slug == slug).Select(w => (Guid?)w.Id).FirstOrDefaultAsync(ct);
    }

    public Task<PublishedSiteRecord?> GetPublishedSnapshotAsync(Guid websiteId, CancellationToken ct = default) =>
        dbContext.Websites
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(w => w.Id == websiteId && w.Status == WebsiteStatus.Published && w.PublishedSnapshotJson != null)
            .Select(w => new PublishedSiteRecord(
                w.Id,
                w.TenantId,
                w.PublishedSnapshotJson!,
                w.Slug,
                w.CustomDomainStatus == DomainStatus.Verified ? w.CustomDomain : null))
            .FirstOrDefaultAsync(ct);

    public Task<int> CountTenantWebsitesAsync(CancellationToken ct = default) =>
        dbContext.Websites.CountAsync(ct);

    public async Task AddWebsiteAsync(Website website, CancellationToken ct = default) =>
        await dbContext.Websites.AddAsync(website, ct);

    public void RemoveWebsite(Website website) =>
        dbContext.Websites.Remove(website);

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new SitesConcurrencyException(ex);
        }
    }
}
