using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// Cross-tenant reads and status changes of the platform admin panel (SA-03). This is the only
/// place in Identity that reads memberships of every tenant: each query says so with
/// <c>IgnoreQueryFilters()</c>, and the endpoints only reach it through the platform policies.
/// Paging, search and sort run in SQL; the list counts members and finds the owner with
/// correlated subqueries, so a page is one query.
/// </summary>
public sealed class PlatformTenantDirectory(
    IdentityDbContext dbContext,
    DbContextOptions<IdentityDbContext> dbContextOptions,
    ITenantStatusCache statusCache,
    IAuditLogger auditLogger,
    TimeProvider timeProvider,
    ITenantSubscriptionSummaryReader? subscriptions = null) : IPlatformTenantDirectory
{
    public async Task<Result<PlatformPage<PlatformTenantListItem>>> SearchAsync(
        PlatformTenantSearch search,
        CancellationToken ct)
    {
        var term = search.Search?.Trim();
        if (term is { Length: > PlatformTenantSearch.MaxSearchLength })
        {
            return Result<PlatformPage<PlatformTenantListItem>>.Failure(PlatformTenantErrors.InvalidSearch);
        }

        var page = Math.Max(1, search.Page);
        var pageSize = Math.Clamp(search.PageSize, 1, PlatformTenantSearch.MaxPageSize);

        var tenants = dbContext.Tenants.AsNoTracking();
        if (!string.IsNullOrEmpty(term))
        {
            tenants = Guid.TryParse(term, out var tenantId)
                ? tenants.Where(tenant => tenant.Id == tenantId)
                : tenants.Where(tenant => tenant.Name.Contains(term));
        }

        if (search.Status is TenantStatus status)
        {
            tenants = tenants.Where(tenant => tenant.Status == status);
        }

        var totalItems = await tenants.CountAsync(ct);
        var ordered = (search.Sort, search.Descending) switch
        {
            (PlatformTenantSort.Name, false) => tenants.OrderBy(tenant => tenant.Name),
            (PlatformTenantSort.Name, true) => tenants.OrderByDescending(tenant => tenant.Name),
            (PlatformTenantSort.Status, false) => tenants.OrderBy(tenant => tenant.Status),
            (PlatformTenantSort.Status, true) => tenants.OrderByDescending(tenant => tenant.Status),
            (_, false) => tenants.OrderBy(tenant => tenant.CreatedAt),
            _ => tenants.OrderByDescending(tenant => tenant.CreatedAt)
        };

        // Platform read across tenants: memberships are tenant-owned, so the filter is lifted here only.
        var memberships = dbContext.TenantMemberships.IgnoreQueryFilters();
        var items = await ordered
            .ThenBy(tenant => tenant.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(tenant => new PlatformTenantListItem(
                tenant.Id,
                tenant.Name,
                tenant.Status,
                tenant.CreatedAt,
                memberships.Count(membership => membership.TenantId == tenant.Id && membership.IsActive),
                memberships
                    .Where(membership => membership.TenantId == tenant.Id &&
                                         membership.IsActive &&
                                         membership.Role == TenantRole.Owner)
                    .OrderBy(membership => membership.CreatedAt)
                    .Join(dbContext.Users, membership => membership.UserId, user => user.Id, (_, user) => user.Email)
                    .FirstOrDefault()))
            .ToListAsync(ct);

        // SA-01: contact details are masked in lists; the tenant detail shows them in full.
        items = items
            .Select(item => item with { MaskedOwnerEmail = ContactMasking.MaskEmail(item.MaskedOwnerEmail) })
            .ToList();
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling(totalItems / (double)pageSize);
        return Result<PlatformPage<PlatformTenantListItem>>.Success(
            new PlatformPage<PlatformTenantListItem>(items, page, pageSize, totalItems, totalPages));
    }

    public async Task<Result<PlatformTenantDetail>> GetAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await dbContext.Tenants.AsNoTracking().SingleOrDefaultAsync(item => item.Id == tenantId, ct);
        return tenant is null
            ? Result<PlatformTenantDetail>.Failure(PlatformTenantErrors.TenantNotFound)
            : Result<PlatformTenantDetail>.Success(await ToDetailAsync(tenant, ct));
    }

    public Task<Result<PlatformTenantDetail>> SuspendAsync(PlatformTenantStatusChange change, CancellationToken ct) =>
        ChangeStatusAsync(change, suspend: true, ct);

    public Task<Result<PlatformTenantDetail>> ReactivateAsync(PlatformTenantStatusChange change, CancellationToken ct) =>
        ChangeStatusAsync(change, suspend: false, ct);

    private async Task<Result<PlatformTenantDetail>> ChangeStatusAsync(
        PlatformTenantStatusChange change,
        bool suspend,
        CancellationToken ct)
    {
        var action = suspend ? PlatformAuditActions.TenantSuspended : PlatformAuditActions.TenantReactivated;
        var failure = Validate(change);
        if (failure is not null)
        {
            await AuditAsync(action, change.TenantId, "failure", failure.Code, ct);
            return Result<PlatformTenantDetail>.Failure(failure);
        }

        // Writes go through a context bound to the target tenant: its refresh tokens are tenant-owned,
        // and the request itself has no tenant (and must not get one). One SaveChanges keeps the status
        // and the revocations atomic.
        await using var tenantContext = new IdentityDbContext(dbContextOptions, new FixedTenant(change.TenantId));
        var tenant = await tenantContext.Tenants.SingleOrDefaultAsync(item => item.Id == change.TenantId, ct);
        if (tenant is null)
        {
            await AuditAsync(action, change.TenantId, "failure", PlatformTenantErrors.TenantNotFound.Code, ct);
            return Result<PlatformTenantDetail>.Failure(PlatformTenantErrors.TenantNotFound);
        }

        var now = timeProvider.GetUtcNow();
        var changed = suspend
            ? tenant.Suspend(change.Reason!, change.OperatorUserId, now)
            : tenant.Reactivate(change.Reason!, change.OperatorUserId, now);
        if (!changed)
        {
            var error = suspend ? PlatformTenantErrors.AlreadySuspended : PlatformTenantErrors.AlreadyActive;
            await AuditAsync(action, change.TenantId, "failure", error.Code, ct);
            return Result<PlatformTenantDetail>.Failure(error);
        }

        var revoked = 0;
        if (suspend)
        {
            var activeTokens = await tenantContext.RefreshTokens
                .Where(token => token.TenantId == change.TenantId && token.RevokedAt == null && token.ExpiresAt > now)
                .ToListAsync(ct);
            foreach (var token in activeTokens)
            {
                token.Revoke(now);
            }

            revoked = activeTokens.Count;
        }

        await tenantContext.SaveChangesAsync(ct);
        await statusCache.InvalidateAsync(change.TenantId, ct);
        await AuditAsync(
            action,
            change.TenantId,
            "success",
            change.Reason!.Trim(),
            ct,
            suspend ? $"suspended; revokedRefreshTokens={revoked}" : "active");

        return Result<PlatformTenantDetail>.Success(await ToDetailAsync(tenant, ct));
    }

    private static Error? Validate(PlatformTenantStatusChange change)
    {
        if (change.OperatorUserId == Guid.Empty)
        {
            return PlatformTenantErrors.OperatorRequired;
        }

        if (change.TenantId == Guid.Empty)
        {
            return PlatformTenantErrors.TenantNotFound;
        }

        return Tenant.NormalizeStatusReason(change.Reason) is null ? PlatformTenantErrors.ReasonRequired : null;
    }

    private async Task<PlatformTenantDetail> ToDetailAsync(Tenant tenant, CancellationToken ct)
    {
        var memberships = dbContext.TenantMemberships.IgnoreQueryFilters().AsNoTracking()
            .Where(membership => membership.TenantId == tenant.Id);
        var counts = await memberships
            .GroupBy(membership => membership.IsActive)
            .Select(group => new { IsActive = group.Key, Count = group.Count() })
            .ToListAsync(ct);
        var owners = await memberships
            .Where(membership => membership.IsActive && membership.Role == TenantRole.Owner)
            .OrderBy(membership => membership.CreatedAt)
            .Join(
                dbContext.Users,
                membership => membership.UserId,
                user => user.Id,
                (_, user) => new PlatformTenantOwner(user.Id, user.DisplayName, user.Email ?? string.Empty))
            .ToListAsync(ct);

        PlatformTenantSubscription? subscription = null;
        if (subscriptions is not null &&
            await subscriptions.GetAsync(tenant.Id, ct) is { } summary)
        {
            subscription = new PlatformTenantSubscription(
                summary.PlanCode,
                summary.PlanName,
                summary.Status,
                summary.CurrentPeriodEndUtc);
        }

        return new PlatformTenantDetail(
            tenant.Id,
            tenant.Name,
            tenant.Status,
            tenant.CreatedAt,
            tenant.StatusChangedAt,
            tenant.StatusReason,
            owners,
            counts.Where(item => item.IsActive).Sum(item => item.Count),
            counts.Where(item => !item.IsActive).Sum(item => item.Count),
            subscriptions is not null,
            subscription);
    }

    private Task AuditAsync(
        string action,
        Guid tenantId,
        string outcome,
        string reason,
        CancellationToken ct,
        string? status = null)
    {
        // Allowlisted keys only (LoggingAuditLogger): the reason is the operator's text on success
        // and the error code on failure; never emails or other personal data.
        var metadata = new Dictionary<string, string>
        {
            ["outcome"] = outcome,
            ["reason"] = reason,
            ["source"] = "platform-admin"
        };
        if (status is not null)
        {
            metadata["status"] = status;
        }

        return auditLogger.LogAsync(new AuditEntry(action, "Tenant", tenantId.ToString(), metadata), ct);
    }

    private sealed class FixedTenant(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId { get; } = tenantId;
    }
}
