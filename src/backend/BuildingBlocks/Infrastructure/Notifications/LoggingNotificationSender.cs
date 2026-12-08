using Buildy.BuildingBlocks.Application.Notifications;
using Microsoft.Extensions.Logging;

namespace Buildy.BuildingBlocks.Infrastructure.Notifications;

public sealed class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(NotificationMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ct.ThrowIfCancellationRequested();

        logger.LogInformation(
            "Notification {NotificationType} with idempotency key {IdempotencyKey} was sent by the log provider.",
            message.Type,
            message.IdempotencyKey);
        return Task.CompletedTask;
    }
}
