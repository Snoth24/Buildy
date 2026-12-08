namespace Buildy.BuildingBlocks.Application.Notifications;

public interface INotificationSender
{
    Task SendAsync(NotificationMessage message, CancellationToken ct);
}
