using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Domain.Tenants;

namespace Buildy.Modules.Identity.Application.PlatformAdmin;

/// <summary>
/// Global tenant directory of the platform admin panel (SA-03). Every member reads or writes
/// across tenants, so callers must have checked the platform permission first: the endpoints do it
/// with the platform policies, never with a tenant role. Contract: docs/platform-admin/api-contracts.md.
/// </summary>
public interface IPlatformTenantDirectory
{
    Task<Result<PlatformPage<PlatformTenantListItem>>> SearchAsync(
        PlatformTenantSearch search,
        CancellationToken ct);

    Task<Result<PlatformTenantDetail>> GetAsync(Guid tenantId, CancellationToken ct);

    Task<Result<PlatformTenantDetail>> SuspendAsync(PlatformTenantStatusChange change, CancellationToken ct);

    Task<Result<PlatformTenantDetail>> ReactivateAsync(PlatformTenantStatusChange change, CancellationToken ct);
}

public enum PlatformTenantSort
{
    CreatedAt,
    Name,
    Status
}

/// <param name="Search">Part of the name, or the exact tenant id.</param>
/// <param name="Status">Only tenants in this status; null for all.</param>
public sealed record PlatformTenantSearch(
    string? Search,
    TenantStatus? Status,
    PlatformTenantSort Sort = PlatformTenantSort.CreatedAt,
    bool Descending = true,
    int Page = 1,
    int PageSize = PlatformTenantSearch.DefaultPageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxSearchLength = 200;
}

/// <param name="OperatorUserId">The platform operator (sub of the token), recorded on the tenant.</param>
public sealed record PlatformTenantStatusChange(Guid TenantId, string? Reason, Guid OperatorUserId);

public sealed record PlatformPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);

public sealed record PlatformTenantListItem(
    Guid Id,
    string Name,
    TenantStatus Status,
    DateTimeOffset CreatedAt,
    int ActiveMembers,
    string? MaskedOwnerEmail);

public sealed record PlatformTenantOwner(Guid UserId, string DisplayName, string Email);

/// <param name="Subscription">Null while Billing does not provide <c>ITenantSubscriptionSummaryReader</c>
/// or the tenant has no subscription; <paramref name="SubscriptionAvailable"/> tells the two apart.</param>
public sealed record PlatformTenantDetail(
    Guid Id,
    string Name,
    TenantStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StatusChangedAt,
    string? StatusReason,
    IReadOnlyList<PlatformTenantOwner> Owners,
    int ActiveMembers,
    int InactiveMembers,
    bool SubscriptionAvailable,
    PlatformTenantSubscription? Subscription);

public sealed record PlatformTenantSubscription(
    string PlanCode,
    string PlanName,
    string Status,
    DateTimeOffset? CurrentPeriodEndUtc);

public static class PlatformTenantErrors
{
    public static readonly Error TenantNotFound =
        new("platform.tenant_not_found", "The tenant was not found.");

    public static readonly Error InvalidSearch =
        new("platform.invalid_search", "The search is too long.");

    public static readonly Error ReasonRequired =
        new("platform.reason_required",
            $"A reason of {Tenant.MinStatusReasonLength} to {Tenant.MaxStatusReasonLength} characters is required.");

    public static readonly Error OperatorRequired =
        new("platform.operator_required", "The platform operator could not be identified.");

    public static readonly Error AlreadySuspended =
        new("platform.tenant_already_suspended", "The tenant is already suspended.");

    public static readonly Error AlreadyActive =
        new("platform.tenant_already_active", "The tenant is already active.");
}
