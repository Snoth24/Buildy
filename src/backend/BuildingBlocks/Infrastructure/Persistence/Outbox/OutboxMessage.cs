namespace Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;

public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public Guid Id { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public OutboxMessageStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }
    public Guid? LockToken { get; private set; }
    public DateTimeOffset? ProcessedAtUtc { get; private set; }
    public string? LastError { get; private set; }

    public static OutboxMessage Create(
        Guid id,
        string eventType,
        string payload,
        DateTimeOffset now) =>
        new()
        {
            Id = id,
            EventType = eventType,
            Payload = payload,
            Status = OutboxMessageStatus.Pending,
            CreatedAtUtc = now,
            NextAttemptAtUtc = now
        };
}
