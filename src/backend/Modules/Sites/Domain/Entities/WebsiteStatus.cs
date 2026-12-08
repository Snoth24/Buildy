namespace Buildy.Modules.Sites.Domain.Entities;

public enum WebsiteStatus
{
    Draft = 0,
    Published = 1,
    Unpublished = 2,
    Archived = 3
}

public enum DomainStatus
{
    None = 0,
    Pending = 1,
    Verifying = 2,
    Verified = 3,
    Failed = 4,
    Disconnected = 5
}

public enum SslStatus
{
    None = 0,
    Pending = 1,
    Provisioning = 2,
    Active = 3,
    Failed = 4
}

public enum LeadSource
{
    Form = 0,
    Whatsapp = 1,
    Phone = 2,
    Email = 3,
    Manual = 4,
    Api = 5
}

public enum LeadStatus
{
    New = 0,
    Contacted = 1,
    Qualified = 2,
    Unqualified = 3,
    Converted = 4,
    Archived = 5
}
