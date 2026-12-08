using System.Text.Json;
using Buildy.BuildingBlocks.Application.Events;
using Microsoft.EntityFrameworkCore;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;

public sealed class EfOutbox<TContext>(
    TContext dbContext,
    TimeProvider timeProvider) : IOutbox
    where TContext : ModuleDbContext
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync<TIntegrationEvent>(
        TIntegrationEvent message,
        CancellationToken ct)
        where TIntegrationEvent : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(message);
        ct.ThrowIfCancellationRequested();

        if (message.EventId == Guid.Empty)
        {
            throw new ArgumentException("Integration event IDs must be non-empty.", nameof(message));
        }

        var localMessageExists = dbContext.ChangeTracker
            .Entries<OutboxMessage>()
            .Any(entry => entry.Entity.Id == message.EventId);
        if (localMessageExists ||
            await dbContext.OutboxMessages.AnyAsync(entry => entry.Id == message.EventId, ct))
        {
            return;
        }

        var eventType = message.GetType();
        var typeName = eventType.FullName
            ?? throw new InvalidOperationException($"Integration event {eventType.Name} has no full name.");
        var payload = JsonSerializer.Serialize(message, eventType, SerializerOptions);

        dbContext.OutboxMessages.Add(
            OutboxMessage.Create(message.EventId, typeName, payload, timeProvider.GetUtcNow()));
    }
}
