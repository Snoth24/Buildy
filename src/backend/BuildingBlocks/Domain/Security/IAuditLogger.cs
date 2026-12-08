namespace Buildy.BuildingBlocks.Domain.Security;

public interface IAuditLogger
{
    Task LogAsync(AuditEntry entry, CancellationToken ct);
}
