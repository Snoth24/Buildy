using Buildy.BuildingBlocks.Application.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;

public sealed class OutboxProcessor<TContext>(
    TContext dbContext,
    IIntegrationEventDispatcher eventDispatcher,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor<TContext>> logger)
    where TContext : ModuleDbContext
{
    private const int BatchSize = 20;
    private const int MaximumAttempts = 5;
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(1);

    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        var handledCount = 0;
        while (handledCount < BatchSize)
        {
            var message = await TryClaimNextAsync(cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                break;
            }

            try
            {
                await eventDispatcher.DispatchAsync(
                        message.EventType,
                        message.Payload,
                        cancellationToken)
                    .ConfigureAwait(false);

                var processedAt = timeProvider.GetUtcNow();
                var updated = await dbContext.OutboxMessages
                    .Where(row => row.Id == message.Id &&
                                  row.Status == OutboxMessageStatus.Processing &&
                                  row.LockToken == message.LockToken)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(row => row.Status, OutboxMessageStatus.Processed)
                            .SetProperty(row => row.ProcessedAtUtc, (DateTimeOffset?)processedAt)
                            .SetProperty(row => row.LockedUntilUtc, (DateTimeOffset?)null)
                            .SetProperty(row => row.LockToken, (Guid?)null)
                            .SetProperty(row => row.LastError, (string?)null),
                        cancellationToken)
                    .ConfigureAwait(false);

                if (updated == 0)
                {
                    logger.LogWarning(
                        "Outbox message {OutboxMessageId} completed after its processing lease expired.",
                        message.Id);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                await RecordFailureAsync(message, exception, cancellationToken).ConfigureAwait(false);
            }

            handledCount++;
        }

        return handledCount;
    }

    private async Task<OutboxMessageClaim?> TryClaimNextAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var candidateId = await dbContext.OutboxMessages
            .Where(row =>
                (row.Status == OutboxMessageStatus.Pending && row.NextAttemptAtUtc <= now) ||
                (row.Status == OutboxMessageStatus.Processing && row.LockedUntilUtc <= now))
            .OrderBy(row => row.CreatedAtUtc)
            .Select(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (candidateId == Guid.Empty)
        {
            return null;
        }

        var lockToken = Guid.NewGuid();
        var claimedCount = await dbContext.OutboxMessages
            .Where(row =>
                row.Id == candidateId &&
                ((row.Status == OutboxMessageStatus.Pending && row.NextAttemptAtUtc <= now) ||
                 (row.Status == OutboxMessageStatus.Processing && row.LockedUntilUtc <= now)))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.Status, OutboxMessageStatus.Processing)
                    .SetProperty(row => row.LockToken, (Guid?)lockToken)
                    .SetProperty(row => row.LockedUntilUtc, (DateTimeOffset?)(now + LeaseDuration))
                    .SetProperty(row => row.AttemptCount, row => row.AttemptCount + 1),
                cancellationToken)
            .ConfigureAwait(false);

        if (claimedCount == 0)
        {
            return null;
        }

        return await dbContext.OutboxMessages
            .AsNoTracking()
            .Where(row => row.Id == candidateId && row.LockToken == lockToken)
            .Select(row => new OutboxMessageClaim(
                row.Id,
                row.EventType,
                row.Payload,
                row.AttemptCount,
                lockToken))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task RecordFailureAsync(
        OutboxMessageClaim message,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var deadLetter = message.AttemptCount >= MaximumAttempts;
        var nextAttemptAt = deadLetter ? now : now + GetRetryDelay(message.AttemptCount);
        var updated = await dbContext.OutboxMessages
            .Where(row => row.Id == message.Id &&
                          row.Status == OutboxMessageStatus.Processing &&
                          row.LockToken == message.LockToken)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        row => row.Status,
                        deadLetter ? OutboxMessageStatus.DeadLetter : OutboxMessageStatus.Pending)
                    .SetProperty(row => row.NextAttemptAtUtc, nextAttemptAt)
                    .SetProperty(row => row.LockedUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(row => row.LockToken, (Guid?)null)
                    .SetProperty(row => row.LastError, exception.GetType().Name),
                cancellationToken)
            .ConfigureAwait(false);

        if (updated == 0)
        {
            logger.LogWarning(
                "Outbox message {OutboxMessageId} failed after its processing lease expired.",
                message.Id);
            return;
        }

        logger.LogWarning(
            "Outbox message {OutboxMessageId} failed with {ErrorType} on attempt {AttemptCount}; dead letter: {DeadLetter}.",
            message.Id,
            exception.GetType().Name,
            message.AttemptCount,
            deadLetter);
    }

    private static TimeSpan GetRetryDelay(int attemptCount) =>
        TimeSpan.FromSeconds(Math.Min(5 * Math.Pow(2, attemptCount - 1), 900));

    private sealed record OutboxMessageClaim(
        Guid Id,
        string EventType,
        string Payload,
        int AttemptCount,
        Guid LockToken);
}
