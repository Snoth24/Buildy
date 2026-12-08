namespace Buildy.BuildingBlocks.Application.Notifications;

public sealed record NotificationMessage(
    string Type,
    IReadOnlyDictionary<string, string> Data,
    string IdempotencyKey);
