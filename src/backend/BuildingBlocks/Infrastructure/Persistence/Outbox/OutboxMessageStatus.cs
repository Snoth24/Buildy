namespace Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;

public enum OutboxMessageStatus
{
    Pending,
    Processing,
    Processed,
    DeadLetter
}
