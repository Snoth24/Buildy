using System.Security.Cryptography;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Domains;

public sealed record ConnectCustomDomainCommand(Guid WebsiteId, string CustomDomain)
    : ICommand<Result<DomainVerificationResultDto>>;

public sealed record VerifyCustomDomainCommand(Guid WebsiteId) : ICommand<Result<DomainVerificationResultDto>>;

public sealed record DisconnectCustomDomainCommand(Guid WebsiteId) : ICommand<Result>;

public sealed record DnsRecordDto(string Type, string Name, string Value);

/// <summary>
/// State of a custom domain plus the DNS records the customer must create: the TXT record proves
/// ownership, the CNAME routes traffic to the platform. Statuses are lowercase (portal contract).
/// </summary>
public sealed record DomainVerificationResultDto(
    string CustomDomain,
    string Status,
    string SslStatus,
    DnsRecordDto VerificationRecord,
    DnsRecordDto RoutingRecord,
    DateTimeOffset? VerifiedAt);

internal static class CustomDomainDtos
{
    public static DomainVerificationResultDto From(Website website, SitesOptions options)
    {
        var domain = website.CustomDomain!;
        return new DomainVerificationResultDto(
            domain,
            website.CustomDomainStatus.ToString().ToLowerInvariant(),
            website.SslStatus.ToString().ToLowerInvariant(),
            new DnsRecordDto("TXT", VerificationRecordName(domain, options), website.CustomDomainVerificationToken ?? string.Empty),
            new DnsRecordDto("CNAME", domain, options.ResolveCustomDomainTarget()),
            website.CustomDomainVerifiedAtUtc);
    }

    public static string VerificationRecordName(string domain, SitesOptions options) =>
        $"{options.DomainVerificationPrefix.Trim().Trim('.')}.{domain}";
}

/// <summary>Connects a custom domain (pending until verified). Counts against PlanLimit.CustomDomains.</summary>
public sealed class ConnectCustomDomainHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    SitesOptions options,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<ConnectCustomDomainCommand, Result<DomainVerificationResultDto>>
{
    public async Task<Result<DomainVerificationResultDto>> Handle(ConnectCustomDomainCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.TenantRequired);
        }

        if (!HostNames.TryNormalizeCustomDomain(command.CustomDomain, options.BaseDomain, out var domain))
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.InvalidCustomDomain);
        }

        var website = await repository.GetWebsiteAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        if (website.CustomDomain is not null)
        {
            return string.Equals(website.CustomDomain, domain, StringComparison.Ordinal)
                ? Result<DomainVerificationResultDto>.Success(CustomDomainDtos.From(website, options)) // idempotent retry
                : Result<DomainVerificationResultDto>.Failure(SiteErrors.WebsiteAlreadyHasCustomDomain);
        }

        if (await repository.CustomDomainExistsAsync(domain, website.Id, cancellationToken))
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.CustomDomainAlreadyInUse);
        }

        if (await SitePlanLimits.CheckCustomDomainAsync(planLimitService, cancellationToken) is { } limitError)
        {
            return Result<DomainVerificationResultDto>.Failure(limitError);
        }

        var token = "buildy-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var connect = website.ConnectCustomDomain(domain, token, DateTimeOffset.UtcNow);
        if (connect.IsFailure)
        {
            return Result<DomainVerificationResultDto>.Failure(connect.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await SitePlanLimits.RegisterCustomDomainAsync(planLimitService, cancellationToken);
        await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.DomainConnected,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string> { ["domain"] = domain }),
            cancellationToken);

        return Result<DomainVerificationResultDto>.Success(CustomDomainDtos.From(website, options));
    }
}

/// <summary>
/// Checks the TXT record. On success the domain is served (status verified) and HTTPS is left to
/// the edge (sslStatus pending). A failed check marks a pending domain as failed; it can be retried.
/// </summary>
public sealed class VerifyCustomDomainHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IDomainVerifier verifier,
    SitesOptions options,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<VerifyCustomDomainCommand, Result<DomainVerificationResultDto>>
{
    public async Task<Result<DomainVerificationResultDto>> Handle(VerifyCustomDomainCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        if (website.CustomDomain is null || website.CustomDomainVerificationToken is null)
        {
            return Result<DomainVerificationResultDto>.Failure(SiteErrors.CustomDomainNotConnected);
        }

        if (website.CustomDomainStatus == DomainStatus.Verified)
        {
            return Result<DomainVerificationResultDto>.Success(CustomDomainDtos.From(website, options));
        }

        var now = DateTimeOffset.UtcNow;
        var found = await verifier.HasTxtRecordAsync(
            CustomDomainDtos.VerificationRecordName(website.CustomDomain, options),
            website.CustomDomainVerificationToken,
            cancellationToken);

        if (found)
        {
            website.MarkCustomDomainVerified(now);
        }
        else
        {
            website.MarkCustomDomainVerificationFailed(now);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);

        if (found)
        {
            await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);
            await auditLogger.LogAsync(
                new AuditEntry(
                    AuditActions.DomainVerified,
                    "Website",
                    website.Id.ToString(),
                    new Dictionary<string, string> { ["domain"] = website.CustomDomain }),
                cancellationToken);
        }

        return Result<DomainVerificationResultDto>.Success(CustomDomainDtos.From(website, options));
    }
}

/// <summary>Removes the custom domain; the site stays available on its free subdomain.</summary>
public sealed class DisconnectCustomDomainHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<DisconnectCustomDomainCommand, Result>
{
    public async Task<Result> Handle(DisconnectCustomDomainCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result.Failure(SiteErrors.WebsiteNotFound);
        }

        var domain = website.CustomDomain;
        var disconnect = website.DisconnectCustomDomain(DateTimeOffset.UtcNow);
        if (disconnect.IsFailure)
        {
            return disconnect;
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        await SitePlanLimits.ReleaseCustomDomainAsync(planLimitService, cancellationToken);
        await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);

        // AuditActions has no "domain.disconnected" yet (requested to Agent A): logged as a settings change.
        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SettingsChanged,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string> { ["change"] = "domain.disconnected", ["domain"] = domain! }),
            cancellationToken);

        return Result.Success();
    }
}
