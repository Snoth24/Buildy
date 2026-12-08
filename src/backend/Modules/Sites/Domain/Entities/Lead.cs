using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.Events;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class Lead : AggregateRoot<Guid>, ITenantOwned
{
    private Lead()
    {
    }

    private Lead(
        Guid id,
        Guid tenantId,
        Guid websiteId,
        Guid? pageId,
        Guid? formId,
        LeadSource source,
        string dataJson,
        DateTimeOffset now)
        : base(id)
    {
        TenantId = tenantId;
        WebsiteId = websiteId;
        PageId = pageId;
        FormId = formId;
        Source = source;
        Status = LeadStatus.New;
        DataJson = dataJson;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public Guid TenantId { get; private set; }
    public Guid WebsiteId { get; private set; }
    public Guid? PageId { get; private set; }
    public Guid? FormId { get; private set; }
    public LeadSource Source { get; private set; }
    public LeadStatus Status { get; private set; }
    public string DataJson { get; private set; } = "{}";
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Lead Capture(
        Guid tenantId,
        Guid websiteId,
        LeadSource source,
        string dataJson,
        Guid? pageId = null,
        Guid? formId = null,
        DateTimeOffset? now = null)
    {
        var ts = now ?? DateTimeOffset.UtcNow;
        var lead = new Lead(
            Guid.NewGuid(),
            tenantId,
            websiteId,
            pageId,
            formId,
            source,
            string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson,
            ts);

        lead.AddDomainEvent(new LeadCapturedDomainEvent(lead.Id, websiteId, tenantId, source.ToString().ToLowerInvariant()));
        return lead;
    }
}
