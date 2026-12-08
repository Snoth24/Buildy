namespace Buildy.BuildingBlocks.Domain.Security;

public static class Permissions
{
    public const string SitesRead = "sites.read";
    public const string SitesWrite = "sites.write";
    public const string SitesPublish = "sites.publish";
    public const string SitesDelete = "sites.delete";
    public const string LeadsRead = "leads.read";
    public const string MediaManage = "media.manage";
    public const string DomainsManage = "domains.manage";
    public const string AiUse = "ai.use";
    public const string BillingManage = "billing.manage";
    public const string UsersManage = "users.manage";

    public static IReadOnlyCollection<string> All { get; } = Array.AsReadOnly(new[]
    {
        SitesRead,
        SitesWrite,
        SitesPublish,
        SitesDelete,
        LeadsRead,
        MediaManage,
        DomainsManage,
        AiUse,
        BillingManage,
        UsersManage
    });
}
