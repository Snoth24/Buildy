using Buildy.BuildingBlocks.Domain.Security;

namespace Buildy.Modules.Identity.Infrastructure.Persistence;

internal sealed class PlatformAuditLog
{
    public Guid Id { get; set; }

    public Guid ActorUserId { get; set; }

    public string Permission { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string ResourceType { get; set; } = string.Empty;

    public Guid? ResourceId { get; set; }

    public Guid? TargetTenantId { get; set; }

    public Guid? TargetUserId { get; set; }

    public PlatformAuditCategory Category { get; set; }

    public PlatformAuditOutcome Outcome { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }

    public string CorrelationId { get; set; } = string.Empty;
}
