using System.Diagnostics;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.Audit;

public sealed class PlatformAuditLogger(
    IdentityDbContext dbContext,
    ICurrentUser currentUser,
    IPlatformAccessRegistry accessRegistry,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : IPlatformAuditLogger
{
    public async Task LogAsync(PlatformAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateEvent(auditEvent);

        var httpContext = httpContextAccessor.HttpContext;
        var principal = httpContext?.User;
        var sessionId = principal?.FindFirst("jti")?.Value;
        var actorUserId = currentUser.UserId;
        var currentRoles = accessRegistry.GetRolesForUser(actorUserId);
        var tokenRoles = principal?.FindAll(PlatformClaimTypes.Role)
            .Select(claim => claim.Value)
            .ToArray() ?? [];
        if (principal?.FindFirst(PlatformClaimTypes.Session)?.Value != "true" ||
            actorUserId == Guid.Empty ||
            string.IsNullOrWhiteSpace(sessionId) ||
            accessRegistry.IsSessionRevoked(sessionId) ||
            !tokenRoles.Any(tokenRole =>
                PlatformRoles.IsKnown(tokenRole) &&
                currentRoles.Contains(tokenRole, StringComparer.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException("A valid platform session is required to write platform audit records.");
        }

        if (auditEvent.Outcome == PlatformAuditOutcome.Succeeded &&
            !currentUser.HasPermission(auditEvent.Permission))
        {
            throw new UnauthorizedAccessException("A successful platform audit event requires the actor's permission.");
        }

        var record = new PlatformAuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            Permission = auditEvent.Permission,
            Action = auditEvent.Action,
            ResourceType = auditEvent.ResourceType,
            ResourceId = auditEvent.ResourceId,
            TargetTenantId = auditEvent.TargetTenantId,
            TargetUserId = auditEvent.TargetUserId,
            Category = auditEvent.Category,
            Outcome = auditEvent.Outcome,
            Reason = auditEvent.Reason,
            OccurredAtUtc = timeProvider.GetUtcNow(),
            CorrelationId = Activity.Current?.TraceId.ToString()
                ?? httpContext!.TraceIdentifier
        };

        dbContext.PlatformAuditLogs.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ValidateEvent(PlatformAuditEvent auditEvent)
    {
        if (!PlatformPermissions.All.Contains(auditEvent.Permission, StringComparer.Ordinal) ||
            !PlatformAuditCategoryPermissionMap.Allows(auditEvent.Category, auditEvent.Permission))
        {
            throw new ArgumentException("The permission is not valid for the platform audit category.", nameof(auditEvent));
        }

        ValidateRequired(auditEvent.Action, 100, nameof(auditEvent.Action));
        ValidateRequired(auditEvent.ResourceType, 100, nameof(auditEvent.ResourceType));
        ValidateOptional(auditEvent.Reason, 500, nameof(auditEvent.Reason));

        if (PlatformAuditActions.RequiresReason(auditEvent.Action) &&
            string.IsNullOrWhiteSpace(auditEvent.Reason))
        {
            throw new ArgumentException("This administrative action requires an audit reason.", nameof(auditEvent));
        }

        if (!Enum.IsDefined(auditEvent.Outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(auditEvent), "The audit outcome is invalid.");
        }
    }

    private static void ValidateRequired(string value, int maximumLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > maximumLength ||
            value.Any(char.IsControl))
        {
            throw new ArgumentException("Audit values must be non-empty, bounded, and contain no control characters.", parameterName);
        }
    }

    private static void ValidateOptional(string? value, int maximumLength, string parameterName)
    {
        if (value is not null &&
            (value.Length > maximumLength || value.Any(char.IsControl)))
        {
            throw new ArgumentException("Audit values must be bounded and contain no control characters.", parameterName);
        }
    }
}
