using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Sites.Domain.Errors;

public static class SiteErrors
{
    public static readonly Error TenantRequired =
        new("Sites.TenantRequired", "A resolved tenant context is required for this operation.");

    public static readonly Error WebsiteNotFound =
        new("Sites.WebsiteNotFound", "The requested website was not found.");

    public static readonly Error PageNotFound =
        new("Sites.PageNotFound", "The requested page was not found.");

    public static readonly Error TemplateNotFound =
        new("Sites.TemplateNotFound", "The requested template was not found.");

    public static readonly Error InvalidSlug =
        new("Sites.InvalidSlug", "Subdomain slug must be 3-63 lowercase alphanumeric characters or hyphens.");

    public static readonly Error SlugAlreadyInUse =
        new("Sites.SlugAlreadyInUse", "The selected subdomain slug is already in use.");

    public static readonly Error PageSlugAlreadyInUse =
        new("Sites.PageSlugAlreadyInUse", "Another page in this website already uses that slug.");

    public static readonly Error CannotPublishWithoutPages =
        new("Sites.CannotPublishWithoutPages", "A website must contain at least one page before publishing.");

    public static readonly Error InvalidSectionType =
        new("Sites.InvalidSectionType", "Unsupported section type.");

    public static readonly Error InvalidSectionContent =
        new("Sites.InvalidSectionContent", "Section props and styles must be JSON objects within the allowed size.");

    public static readonly Error InvalidFormDefinition =
        new("Sites.InvalidFormDefinition", "The form must contain up to 20 unique fields with a supported type and valid name.");

    public static readonly Error InvalidLeadSubmission =
        new("Sites.InvalidLeadSubmission", "The submitted values do not match the published form.");

    public static readonly Error InvalidMediaFile =
        new("Sites.InvalidMediaFile", "The file must be a supported image with a valid content signature and size.");

    public static readonly Error MediaFileNotFound =
        new("Sites.MediaFileNotFound", "The requested media file was not found.");

    public static readonly Error InvalidMediaReference =
        new("Sites.InvalidMediaReference", "An image refers to a media file that does not exist in this account. Upload it again.");

    public static readonly Error LeadNotFound =
        new("Sites.LeadNotFound", "The requested lead was not found.");

    public static readonly Error TooManySections =
        new("Sites.TooManySections", "A page cannot contain more than 100 sections.");

    public static readonly Error PageVersionConflict =
        new("Sites.PageVersionConflict", "The page was modified by another session. Reload it or confirm overwriting it.");

    public static readonly Error InvalidCustomDomain =
        new("Sites.InvalidCustomDomain", "Enter a valid domain such as www.mynegocio.com, outside the platform domain.");

    public static readonly Error CustomDomainAlreadyInUse =
        new("Sites.CustomDomainAlreadyInUse", "That domain is already connected to another website.");

    public static readonly Error WebsiteAlreadyHasCustomDomain =
        new("Sites.WebsiteAlreadyHasCustomDomain", "This website already has a custom domain. Disconnect it first.");

    public static readonly Error CustomDomainNotConnected =
        new("Sites.CustomDomainNotConnected", "This website has no custom domain connected.");

    public static Error PlanLimitExceeded(string reason) =>
        new("Sites.PlanLimitExceeded", reason);

    /// <summary>Canvas (Stencils) props with an unsupported object type, a value out of range or bad JSON.</summary>
    public static Error InvalidCanvasContent(string reason) =>
        new("Sites.InvalidCanvasContent", reason);

    public static Error Validation(string message) =>
        new("Sites.Validation", message);
}
