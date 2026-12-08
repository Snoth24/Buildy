using Buildy.BuildingBlocks.Application.Events;

namespace Buildy.Modules.Sites.Application.Events;

public sealed record LeadCapturedNotificationRequested(
    Guid EventId,
    Guid LeadId,
    Guid WebsiteId,
    Guid TenantId,
    string Source) : IIntegrationEvent;
