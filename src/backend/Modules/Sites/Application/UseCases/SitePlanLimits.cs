using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases;

/// <summary>
/// Plan quotas used by Sites (alcance §3.3, docs/coordination/requests-to-agent-b.md):
///  - PlanLimit.Websites is tenant-wide;
///  - PlanLimit.PagesPerWebsite is counted per website with the scoped API, scope = website id.
/// Checks happen before saving; usage is registered after the save succeeds and released when
/// websites are deleted.
///  - PlanLimit.ObjectsPerWebsite (canvas objects of every page of a website) is scoped by website id
///    too, but it is reserved before saving: Billing checks and increments the counter in one
///    serializable transaction, so concurrent saves cannot exceed it. A failed save releases it.
/// </summary>
internal static class SitePlanLimits
{
    public static string PagesScope(Guid websiteId) => websiteId.ToString();

    public static string ObjectsScope(Guid websiteId) => websiteId.ToString();

    /// <summary>
    /// Reserves <paramref name="added"/> canvas objects for the website. Returns the limit error when
    /// the plan does not allow them (including when a concurrent save took the last free slots).
    /// </summary>
    public static async Task<Error?> ReserveObjectsAsync(
        IPlanLimitService limits,
        Guid websiteId,
        int added,
        CancellationToken ct)
    {
        if (added <= 0)
        {
            return null;
        }

        // Friendly numbers for the message; the reservation below is the authoritative check.
        var check = await limits.CheckScopedAsync(PlanLimit.ObjectsPerWebsite, ObjectsScope(websiteId), added, ct);
        if (!check.Allowed)
        {
            return ObjectsLimitError(check, added);
        }

        try
        {
            await limits.RegisterScopedUsageAsync(PlanLimit.ObjectsPerWebsite, ObjectsScope(websiteId), added, ct);
            return null;
        }
        catch (InvalidOperationException)
        {
            // Billing raises PlanLimitExceededException (an InvalidOperationException) when the
            // serializable re-check fails: another save used the remaining quota meanwhile.
            var latest = await limits.CheckScopedAsync(PlanLimit.ObjectsPerWebsite, ObjectsScope(websiteId), added, ct);
            return ObjectsLimitError(latest, added);
        }
    }

    /// <summary>Frees canvas objects (deleted objects, a failed save or a deleted website).</summary>
    public static Task ReleaseObjectsAsync(IPlanLimitService limits, Guid websiteId, int removed, CancellationToken ct) =>
        removed > 0
            ? TryReleaseAsync(() =>
                limits.RegisterScopedUsageAsync(PlanLimit.ObjectsPerWebsite, ObjectsScope(websiteId), -removed, ct))
            : Task.CompletedTask;

    private static Error ObjectsLimitError(PlanCheckResult check, int added)
    {
        var plan = check.PlanName ?? "current";
        return SiteErrors.PlanLimitExceeded(
            $"The {plan} plan allows {check.Max} objects per website and this website has {check.Current}; " +
            $"adding {added} more would exceed the ObjectsPerWebsite limit. Delete objects or upgrade the plan.");
    }

    public static async Task<Error?> CheckNewWebsiteAsync(IPlanLimitService limits, CancellationToken ct)
    {
        var check = await limits.CheckAsync(PlanLimit.Websites, 1, ct);
        return check.Allowed
            ? null
            : SiteErrors.PlanLimitExceeded(check.Reason ?? "Website limit reached for the current plan.");
    }

    public static async Task<Error?> CheckPagesAsync(
        IPlanLimitService limits,
        Guid websiteId,
        int requested,
        CancellationToken ct)
    {
        if (requested <= 0)
        {
            return null;
        }

        var check = await limits.CheckScopedAsync(PlanLimit.PagesPerWebsite, PagesScope(websiteId), requested, ct);
        return check.Allowed
            ? null
            : SiteErrors.PlanLimitExceeded(check.Reason ?? "Pages per website limit reached for the current plan.");
    }

    public static async Task RegisterNewWebsiteAsync(
        IPlanLimitService limits,
        Guid websiteId,
        int pages,
        CancellationToken ct)
    {
        await limits.RegisterUsageAsync(PlanLimit.Websites, 1, ct);
        await RegisterPagesAsync(limits, websiteId, pages, ct);
    }

    public static Task RegisterPagesAsync(IPlanLimitService limits, Guid websiteId, int pages, CancellationToken ct) =>
        pages > 0
            ? limits.RegisterScopedUsageAsync(PlanLimit.PagesPerWebsite, PagesScope(websiteId), pages, ct)
            : Task.CompletedTask;

    /// <summary>
    /// Releases the usage of a deleted website. Counters that do not exist (e.g. data created
    /// before Billing tracked usage) are ignored: deleting must not fail because of them.
    /// </summary>
    public static async Task ReleaseWebsiteAsync(
        IPlanLimitService limits,
        Guid websiteId,
        int pages,
        int objects,
        CancellationToken ct)
    {
        await TryReleaseAsync(() => limits.RegisterUsageAsync(PlanLimit.Websites, -1, ct));
        if (pages > 0)
        {
            await TryReleaseAsync(() =>
                limits.RegisterScopedUsageAsync(PlanLimit.PagesPerWebsite, PagesScope(websiteId), -pages, ct));
        }

        await ReleaseObjectsAsync(limits, websiteId, objects, ct);
    }

    /// <summary>PlanLimit.CustomDomains is tenant-wide: one unit per connected domain.</summary>
    public static async Task<Error?> CheckCustomDomainAsync(IPlanLimitService limits, CancellationToken ct)
    {
        var check = await limits.CheckAsync(PlanLimit.CustomDomains, 1, ct);
        return check.Allowed
            ? null
            : SiteErrors.PlanLimitExceeded(check.Reason ?? "Your current plan does not include more custom domains.");
    }

    public static Task RegisterCustomDomainAsync(IPlanLimitService limits, CancellationToken ct) =>
        limits.RegisterUsageAsync(PlanLimit.CustomDomains, 1, ct);

    public static Task ReleaseCustomDomainAsync(IPlanLimitService limits, CancellationToken ct) =>
        TryReleaseAsync(() => limits.RegisterUsageAsync(PlanLimit.CustomDomains, -1, ct));

    private static async Task TryReleaseAsync(Func<Task> release)
    {
        try
        {
            await release();
        }
        catch (InvalidOperationException)
        {
            // Usage counter missing or already at zero: nothing to release.
        }
        catch (ArgumentOutOfRangeException)
        {
            // Counter cannot go below zero: nothing to release.
        }
    }
}
