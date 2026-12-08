using System.Diagnostics;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Observability;
using Microsoft.Extensions.Logging;

namespace Buildy.BuildingBlocks.Infrastructure.Audit;

public sealed class LoggingAuditLogger(
    ILogger<LoggingAuditLogger> logger,
    ITenantContext tenantContext) : IAuditLogger
{
    private static readonly HashSet<string> SafeMetadataKeys = new(StringComparer.Ordinal)
    {
        "field",
        "newPlan",
        "outcome",
        "pageCount",
        "previousPlan",
        "reason",
        "sectionCount",
        "source",
        "status"
    };

    public Task LogAsync(AuditEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ct.ThrowIfCancellationRequested();

        using var activity = BuildyActivitySource.Instance.StartActivity("audit.log");
        var tenantId = tenantContext.IsResolved ? tenantContext.TenantId : (Guid?)null;
        activity?.SetTag("audit.action", entry.Action);
        activity?.SetTag("audit.resource.type", entry.ResourceType);
        if (tenantId is not null)
        {
            activity?.SetTag("tenant.id", tenantId.Value);
        }

        logger.LogInformation(
            "Audit action {AuditAction} for {ResourceType} resource {ResourceId} in tenant {TenantId}; metadata {AuditMetadata}",
            entry.Action,
            entry.ResourceType,
            entry.ResourceId,
            tenantId,
            FormatSafeMetadata(entry.Metadata));

        return Task.CompletedTask;
    }

    private static string FormatSafeMetadata(IReadOnlyDictionary<string, string>? metadata) =>
        metadata is null
            ? string.Empty
            : string.Join(
                ", ",
                metadata
                    .Where(item => SafeMetadataKeys.Contains(item.Key))
                    .OrderBy(item => item.Key, StringComparer.Ordinal)
                    .Select(item => $"{item.Key}={Sanitize(item.Value)}"));

    private static string Sanitize(string value) =>
        new(value.Where(character => !char.IsControl(character)).Take(128).ToArray());
}
