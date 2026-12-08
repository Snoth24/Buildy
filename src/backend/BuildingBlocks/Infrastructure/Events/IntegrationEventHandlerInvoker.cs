using System.Text.Json;
using Buildy.BuildingBlocks.Application.Events;

namespace Buildy.BuildingBlocks.Infrastructure.Events;

public sealed class IntegrationEventHandlerInvoker<TIntegrationEvent>(
    IEnumerable<IIntegrationEventHandler<TIntegrationEvent>> handlers) : IIntegrationEventHandlerInvoker
    where TIntegrationEvent : IIntegrationEvent
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public string EventType => typeof(TIntegrationEvent).FullName
        ?? throw new InvalidOperationException($"Integration event {typeof(TIntegrationEvent).Name} has no full name.");

    public async Task HandleAsync(string payload, CancellationToken cancellationToken)
    {
        var integrationEvent = JsonSerializer.Deserialize<TIntegrationEvent>(payload, SerializerOptions)
            ?? throw new InvalidOperationException($"The {EventType} outbox payload is invalid.");

        foreach (var handler in handlers)
        {
            await handler.Handle(integrationEvent, cancellationToken).ConfigureAwait(false);
        }
    }
}
