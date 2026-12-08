using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.Audit;

public sealed class PlatformAuditQueryService(
    IdentityDbContext dbContext,
    ICurrentUser currentUser) : IPlatformAuditQueryService
{
    public async Task<PlatformAuditPage> GetPageAsync(
        PlatformAuditCategory? category,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (category is not null && !Enum.IsDefined(category.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        if (!CanReadCategory(category))
        {
            throw new UnauthorizedAccessException("The current platform role cannot read this audit category.");
        }

        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page));
        }

        if (pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize));
        }

        var offset = (long)(page - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(page));
        }

        var records = dbContext.PlatformAuditLogs
            .AsNoTracking();
        if (category is not null)
        {
            records = records.Where(auditLog => auditLog.Category == category.Value);
        }

        var totalCount = await records.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await records
            .OrderByDescending(auditLog => auditLog.OccurredAtUtc)
            .ThenByDescending(auditLog => auditLog.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(auditLog => new PlatformAuditRecord(
                auditLog.Id,
                auditLog.ActorUserId,
                auditLog.Permission,
                auditLog.Action,
                auditLog.ResourceType,
                auditLog.ResourceId,
                auditLog.TargetTenantId,
                auditLog.TargetUserId,
                auditLog.Category,
                auditLog.Outcome,
                auditLog.Reason,
                auditLog.OccurredAtUtc,
                auditLog.CorrelationId))
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PlatformAuditPage(items, page, pageSize, totalCount);
    }

    private bool CanReadCategory(PlatformAuditCategory? category) =>
        category switch
        {
            null => currentUser.HasPermission(PlatformPermissions.AuditRead),
            PlatformAuditCategory.Support =>
                currentUser.HasPermission(PlatformPermissions.AuditRead) ||
                currentUser.HasPermission(PlatformPermissions.AuditReadSupport),
            PlatformAuditCategory.Billing =>
                currentUser.HasPermission(PlatformPermissions.AuditRead) ||
                currentUser.HasPermission(PlatformPermissions.AuditReadBilling),
            PlatformAuditCategory.PlatformAccess =>
                currentUser.HasPermission(PlatformPermissions.AuditRead),
            _ => false
        };
}
