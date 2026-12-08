namespace Buildy.BuildingBlocks.Domain.Security;

public static class AuditActions
{
    public const string UserRegistered = "user.registered";
    public const string UserLogin = "user.login";
    public const string PlanChanged = "plan.changed";
    public const string SiteCreated = "site.created";
    public const string SiteUpdated = "site.updated";
    public const string SiteDuplicated = "site.duplicated";
    public const string SiteDeleted = "site.deleted";
    public const string SitePublished = "site.published";
    public const string SiteUnpublished = "site.unpublished";
    public const string DomainConnected = "domain.connected";
    public const string DomainVerified = "domain.verified";
    public const string LeadCaptured = "lead.captured";
    public const string MediaUploaded = "media.uploaded";
    public const string MediaDeleted = "media.deleted";
    public const string SettingsChanged = "settings.changed";
    public const string AiDraftGenerated = "ai.draft.generated";
}
