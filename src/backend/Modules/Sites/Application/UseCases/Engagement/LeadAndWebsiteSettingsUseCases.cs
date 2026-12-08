using System.Text.Json;
using System.Text.RegularExpressions;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Engagement;

public sealed record GetWebsiteFormsQuery(Guid WebsiteId) : IQuery<Result<IReadOnlyList<FormDto>>>;

public sealed record GetLeadsQuery(Guid? WebsiteId, int Page, int PageSize)
    : IQuery<Result<PaginatedResult<LeadDto>>>;

public sealed record GetLeadByIdQuery(Guid LeadId) : IQuery<Result<LeadDto>>;

public sealed record CapturePublicLeadCommand(
    Guid WebsiteId,
    Guid? PageId,
    Guid? FormId,
    IReadOnlyDictionary<string, JsonElement> Data) : ICommand<Result<LeadDto>>;

public sealed record GetWhatsAppConfigQuery(Guid WebsiteId) : IQuery<Result<WhatsAppConfigDto>>;

public sealed record UpdateWhatsAppConfigCommand(Guid WebsiteId, UpdateWhatsAppConfigRequest Request)
    : ICommand<Result<WhatsAppConfigDto>>;

public sealed class GetWebsiteFormsHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository) : IQueryHandler<GetWebsiteFormsQuery, Result<IReadOnlyList<FormDto>>>
{
    public async Task<Result<IReadOnlyList<FormDto>>> Handle(
        GetWebsiteFormsQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<IReadOnlyList<FormDto>>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(query.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<IReadOnlyList<FormDto>>.Failure(SiteErrors.WebsiteNotFound);
        }

        var forms = new List<FormDto>();
        foreach (var page in website.Pages)
        {
            foreach (var section in page.Sections.Where(section => section.Type == SectionTypes.Form))
            {
                using var propsDocument = JsonDocument.Parse(section.PropsJson);
                if (!SiteFormDefinition.TryParse(propsDocument.RootElement, out var fields))
                {
                    return Result<IReadOnlyList<FormDto>>.Failure(SiteErrors.InvalidFormDefinition);
                }

                var submissions = await repository.CountLeadsForFormAsync(section.Id, cancellationToken);
                forms.Add(new FormDto(
                    section.Id,
                    website.Id,
                    page.Id,
                    section.Id,
                    Guid.Empty.ToString(),
                    JsonObjects.Parse(section.PropsJson).TryGetProperty("title", out var title) &&
                    title.ValueKind == JsonValueKind.String
                        ? title.GetString() ?? "Formulario"
                        : "Formulario",
                    fields.Select((field, index) => new FormFieldDto(
                        field.Name,
                        field.Type,
                        field.Label,
                        field.IsRequired,
                        index)).ToArray(),
                    new FormSettingsDto(
                        JsonObjects.Parse(section.PropsJson).TryGetProperty("submitText", out var submitText) &&
                        submitText.ValueKind == JsonValueKind.String
                            ? submitText.GetString() ?? "Enviar"
                            : "Enviar",
                        "Gracias por contactarnos.",
                        "No se pudo enviar el formulario."),
                    submissions,
                    section.CreatedAtUtc,
                    section.UpdatedAtUtc));
            }
        }

        return Result<IReadOnlyList<FormDto>>.Success(forms);
    }
}

public sealed class GetLeadsHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository) : IQueryHandler<GetLeadsQuery, Result<PaginatedResult<LeadDto>>>
{
    public async Task<Result<PaginatedResult<LeadDto>>> Handle(
        GetLeadsQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<PaginatedResult<LeadDto>>.Failure(SiteErrors.TenantRequired);
        }

        if (query.WebsiteId is Guid websiteId &&
            await repository.GetWebsiteAsync(websiteId, cancellationToken) is null)
        {
            return Result<PaginatedResult<LeadDto>>.Failure(SiteErrors.WebsiteNotFound);
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var leads = await repository.ListLeadsAsync(query.WebsiteId, page, pageSize, cancellationToken);
        var total = await repository.CountLeadsAsync(query.WebsiteId, cancellationToken);
        var pages = (int)Math.Ceiling(total / (double)pageSize);
        var result = new PaginatedResult<LeadDto>(
            leads.Select(ToDto).ToArray(),
            page,
            pageSize,
            total,
            pages);

        return Result<PaginatedResult<LeadDto>>.Success(result);
    }

    internal static LeadDto ToDto(Lead lead)
    {
        using var document = JsonDocument.Parse(lead.DataJson);
        return new LeadDto(
            lead.Id,
            lead.WebsiteId,
            lead.PageId,
            lead.FormId,
            document.RootElement.Clone(),
            lead.Source.ToString().ToLowerInvariant(),
            lead.Status.ToString().ToLowerInvariant(),
            lead.Notes,
            lead.CreatedAtUtc,
            lead.UpdatedAtUtc);
    }
}

public sealed class GetLeadByIdHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository) : IQueryHandler<GetLeadByIdQuery, Result<LeadDto>>
{
    public async Task<Result<LeadDto>> Handle(GetLeadByIdQuery query, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<LeadDto>.Failure(SiteErrors.TenantRequired);
        }

        var lead = await repository.GetLeadAsync(query.LeadId, cancellationToken);
        return lead is null
            ? Result<LeadDto>.Failure(SiteErrors.LeadNotFound)
            : Result<LeadDto>.Success(GetLeadsHandler.ToDto(lead));
    }
}

public sealed partial class CapturePublicLeadHandler(
    ICurrentTenant currentTenant,
    ITenantContextSetter tenantContextSetter,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger,
    TimeProvider timeProvider,
    ITenantStatusReader? tenantStatus = null) : ICommandHandler<CapturePublicLeadCommand, Result<LeadDto>>
{
    public async Task<Result<LeadDto>> Handle(
        CapturePublicLeadCommand command,
        CancellationToken cancellationToken)
    {
        if (command.WebsiteId == Guid.Empty || command.FormId is not Guid formId || formId == Guid.Empty)
        {
            return Result<LeadDto>.Failure(SiteErrors.InvalidLeadSubmission);
        }

        var publishedSite = await repository.GetPublishedSnapshotAsync(command.WebsiteId, cancellationToken);
        var snapshot = PublishedSiteSnapshot.FromJson(publishedSite?.SnapshotJson);
        if (publishedSite is null || snapshot is null || snapshot.WebsiteId != command.WebsiteId)
        {
            return Result<LeadDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        // SA-03: a suspended tenant's site is not served, so it does not take leads either.
        if (tenantStatus is not null && await tenantStatus.IsSuspendedAsync(publishedSite.TenantId, cancellationToken))
        {
            return Result<LeadDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var existingTenant = currentTenant.TenantId;
        if (existingTenant is Guid authenticatedTenant && authenticatedTenant != publishedSite.TenantId)
        {
            return Result<LeadDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var page = snapshot.Pages.FirstOrDefault(candidate =>
            (command.PageId is null || candidate.Id == command.PageId || candidate.Id == Guid.Empty) &&
            candidate.Sections.Any(section => section.Id == formId && section.Type == SectionTypes.Form));
        var section = page?.Sections.FirstOrDefault(candidate =>
            candidate.Id == formId && candidate.Type == SectionTypes.Form);
        if (page is null || section is null ||
            !SiteFormDefinition.TryParse(section.Props, out var fields) ||
            !TryNormalizeData(command.Data, fields, out var normalizedData))
        {
            return Result<LeadDto>.Failure(SiteErrors.InvalidLeadSubmission);
        }

        if (existingTenant is null)
        {
            tenantContextSetter.Set(publishedSite.TenantId);
        }

        var leadLimit = await planLimitService.CheckAsync(PlanLimit.LeadsPerMonth, 1, cancellationToken);
        if (!leadLimit.Allowed)
        {
            return Result<LeadDto>.Failure(
                SiteErrors.PlanLimitExceeded(leadLimit.Reason ?? "The monthly lead limit for the current plan has been reached."));
        }

        var lead = Lead.Capture(
            publishedSite.TenantId,
            publishedSite.WebsiteId,
            LeadSource.Form,
            JsonSerializer.Serialize(normalizedData),
            page.Id == Guid.Empty ? null : page.Id,
            formId);
        var usageReservedAt = timeProvider.GetUtcNow();
        await planLimitService.RegisterUsageAsync(PlanLimit.LeadsPerMonth, 1, cancellationToken);
        try
        {
            await repository.AddLeadAsync(lead, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception persistenceError)
        {
            try
            {
                await planLimitService.ReleaseUsageAsync(
                    PlanLimit.LeadsPerMonth,
                    1,
                    usageReservedAt,
                    CancellationToken.None);
            }
            catch (Exception releaseError)
            {
                throw new AggregateException("Lead persistence and monthly quota release both failed.", persistenceError, releaseError);
            }

            throw;
        }

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.LeadCaptured,
                "Lead",
                lead.Id.ToString(),
                new Dictionary<string, string>
                {
                    ["source"] = "form",
                    ["status"] = "new"
                }),
            cancellationToken);

        using var dataDocument = JsonDocument.Parse(lead.DataJson);
        return Result<LeadDto>.Success(new LeadDto(
            lead.Id,
            lead.WebsiteId,
            lead.PageId,
            lead.FormId,
            dataDocument.RootElement.Clone(),
            "form",
            "new",
            null,
            lead.CreatedAtUtc,
            lead.UpdatedAtUtc));
    }

    private static bool TryNormalizeData(
        IReadOnlyDictionary<string, JsonElement> data,
        IReadOnlyList<SiteFormField> fields,
        out Dictionary<string, string> normalized)
    {
        normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        if (data is null || data.Count > fields.Count || data.Keys.Any(key => fields.All(field => field.Name != key)))
        {
            return false;
        }

        foreach (var field in fields)
        {
            if (!data.TryGetValue(field.Name, out var value))
            {
                if (field.IsRequired)
                {
                    return false;
                }

                continue;
            }

            var raw = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null
            };
            if (raw is null)
            {
                return false;
            }

            var clean = SectionContentSanitizer.SanitizeText(raw.Trim());
            if (clean.Length > 2000 || (field.IsRequired && string.IsNullOrWhiteSpace(clean)))
            {
                return false;
            }

            if (clean.Length > 0 && field.Type == "email" && !EmailRegex().IsMatch(clean))
            {
                return false;
            }

            if (clean.Length > 0 && field.Type == "phone")
            {
                var digits = clean.Where(char.IsDigit).ToArray();
                if (digits.Length is < 7 or > 15)
                {
                    return false;
                }
            }

            normalized.Add(field.Name, clean);
        }

        return true;
    }

    [GeneratedRegex("^[^@\\s]{1,64}@[^@\\s.]+(?:\\.[^@\\s.]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();
}

public sealed class GetWhatsAppConfigHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository) : IQueryHandler<GetWhatsAppConfigQuery, Result<WhatsAppConfigDto>>
{
    public async Task<Result<WhatsAppConfigDto>> Handle(
        GetWhatsAppConfigQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteAsync(query.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var state = DeserializeWhatsApp(website.WhatsAppJson);
        return Result<WhatsAppConfigDto>.Success(ToDto(website, state));
    }

    internal static WhatsAppState DeserializeWhatsApp(string json) =>
        JsonSerializer.Deserialize<WhatsAppState>(json, WhatsAppState.JsonOptions) ?? new WhatsAppState();

    internal static WhatsAppConfigDto ToDto(Website website, WhatsAppState state) =>
        new(
            website.Id,
            website.Id,
            state.PhoneNumber,
            state.DefaultMessage,
            state.ButtonText,
            state.Position,
            state.ShowOnMobile,
            state.ShowOnDesktop,
            state.PrefillMessage,
            state.TrackClicks,
            state.IsActive,
            website.CreatedAtUtc,
            website.UpdatedAtUtc);
}

public sealed partial class UpdateWhatsAppConfigHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<UpdateWhatsAppConfigCommand, Result<WhatsAppConfigDto>>
{
    private static readonly HashSet<string> Positions = new(StringComparer.Ordinal)
    {
        "bottom-right",
        "bottom-left",
        "floating"
    };

    public async Task<Result<WhatsAppConfigDto>> Handle(
        UpdateWhatsAppConfigCommand command,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var old = GetWhatsAppConfigHandler.DeserializeWhatsApp(website.WhatsAppJson);
        var request = command.Request;
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.Validation("A WhatsApp phone number is required."));
        }

        var requestedPhone = request.PhoneNumber.Trim();
        if (!PhonePattern().IsMatch(requestedPhone))
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.Validation("Enter a valid WhatsApp phone number."));
        }

        var phone = new string(requestedPhone.Where(char.IsDigit).ToArray());
        var isActive = request.IsActive ?? old.IsActive;
        if ((isActive && phone.Length is < 8 or > 15) ||
            (!isActive && phone.Length is > 0 and (< 8 or > 15)))
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.Validation("WhatsApp phone numbers must contain 8 to 15 digits."));
        }

        var position = request.Position ?? old.Position;
        if (!Positions.Contains(position))
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.Validation("The WhatsApp button position is not supported."));
        }

        var buttonText = request.ButtonText is null
            ? old.ButtonText
            : SectionContentSanitizer.SanitizeText(request.ButtonText.Trim());
        var message = request.DefaultMessage is null
            ? old.DefaultMessage
            : SectionContentSanitizer.SanitizeText(request.DefaultMessage.Trim());
        if (buttonText.Length is 0 or > 50 || message is { Length: > 500 })
        {
            return Result<WhatsAppConfigDto>.Failure(SiteErrors.Validation("WhatsApp button text or message is too long."));
        }

        var state = old with
        {
            PhoneNumber = phone,
            DefaultMessage = message,
            ButtonText = buttonText,
            Position = position,
            ShowOnMobile = request.ShowOnMobile ?? old.ShowOnMobile,
            ShowOnDesktop = request.ShowOnDesktop ?? old.ShowOnDesktop,
            PrefillMessage = request.PrefillMessage ?? old.PrefillMessage,
            TrackClicks = request.TrackClicks ?? old.TrackClicks,
            IsActive = isActive
        };
        var json = JsonSerializer.Serialize(state, WhatsAppState.JsonOptions);
        var now = DateTimeOffset.UtcNow;
        PublishedSiteSnapshot? publishedSnapshot = null;
        if (website.Status == WebsiteStatus.Published)
        {
            publishedSnapshot = PublishedSiteSnapshot.FromJson(website.PublishedSnapshotJson);
            if (publishedSnapshot is null)
            {
                return Result<WhatsAppConfigDto>.Failure(
                    SiteErrors.Validation("The published website snapshot is invalid; publish the website again."));
            }
        }

        website.UpdateWhatsApp(json, now);
        if (publishedSnapshot is not null)
        {
            using var configDocument = JsonDocument.Parse(json);
            website.UpdatePublishedSnapshot(
                (publishedSnapshot with { WhatsApp = configDocument.RootElement.Clone() }).ToJson(),
                now);
        }

        await repository.SaveChangesAsync(cancellationToken);

        // The public site serves the cached snapshot: drop it so the new button shows at once.
        if (publishedSnapshot is not null)
        {
            await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: false, cancellationToken);
        }

        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SiteUpdated,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string> { ["field"] = "whatsapp" }),
            cancellationToken);

        return Result<WhatsAppConfigDto>.Success(GetWhatsAppConfigHandler.ToDto(website, state));
    }

    [GeneratedRegex("^[+0-9\\s().-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}

public sealed record WhatsAppState
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string PhoneNumber { get; init; } = string.Empty;
    public string? DefaultMessage { get; init; }
    public string ButtonText { get; init; } = "WhatsApp";
    public string Position { get; init; } = "bottom-right";
    public bool ShowOnMobile { get; init; } = true;
    public bool ShowOnDesktop { get; init; } = true;
    public bool PrefillMessage { get; init; } = true;
    public bool TrackClicks { get; init; }
    public bool IsActive { get; init; }
}
