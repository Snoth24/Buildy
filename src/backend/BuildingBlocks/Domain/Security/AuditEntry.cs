namespace Buildy.BuildingBlocks.Domain.Security;

public sealed record AuditEntry(
    string Action,
    string ResourceType,
    string? ResourceId,
    IReadOnlyDictionary<string, string>? Metadata);
