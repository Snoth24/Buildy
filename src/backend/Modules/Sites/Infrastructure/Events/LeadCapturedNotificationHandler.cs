using System.Text.Json;
using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Application.Notifications;
using Buildy.Modules.Sites.Application.Events;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Buildy.Modules.Sites.Infrastructure.Events;

/// <summary>
/// Sends the "new lead" notification from the outbox (Tarea 16B). The lead and the outbox message
/// are saved in the same transaction, so a notification failure never loses the lead: the outbox
/// retries with backoff. Delivery is at least once, so the effect is made idempotent here:
/// <list type="number">
/// <item>A receipt row keyed by the event id is inserted inside a transaction before sending.
/// A concurrent delivery of the same event waits on that key and then finds it taken.</item>
/// <item>The transaction commits only after the sender succeeds; if sending fails it rolls back
/// and the next retry sends again.</item>
/// <item>A redelivery after a successful send (e.g. the processor could not mark the message as
/// processed) finds the receipt and does nothing.</item>
/// </list>
/// The same key also goes to <see cref="INotificationSender"/> as its idempotency key.
/// </summary>
public sealed class LeadCapturedNotificationHandler(
    SitesDbContext dbContext,
    INotificationSender notificationSender,
    TimeProvider timeProvider,
    ILogger<LeadCapturedNotificationHandler> logger)
    : IIntegrationEventHandler<LeadCapturedNotificationRequested>
{
    public const string NotificationType = "lead.captured";

    private static readonly string[] ContactFields = ["name", "email", "phone", "message"];
    private const int MaxFieldLength = 500;

    public async Task Handle(LeadCapturedNotificationRequested integrationEvent, CancellationToken cancellationToken)
    {
        var key = IdempotencyKey(integrationEvent.EventId);
        if (await AlreadySentAsync(key, cancellationToken))
        {
            logger.LogInformation("Lead notification {IdempotencyKey} was already sent; skipping redelivery.", key);
            return;
        }

        // The processor runs without a tenant: read across tenants, but pinned to the event's tenant.
        var lead = await dbContext.Leads
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(l => l.Id == integrationEvent.LeadId && l.TenantId == integrationEvent.TenantId)
            .Select(l => new { l.DataJson, l.CreatedAtUtc })
            .FirstOrDefaultAsync(cancellationToken);
        if (lead is null)
        {
            logger.LogWarning("Lead {LeadId} no longer exists; its notification is skipped.", integrationEvent.LeadId);
            return;
        }

        var websiteName = await dbContext.Websites
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(w => w.Id == integrationEvent.WebsiteId && w.TenantId == integrationEvent.TenantId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken);

        var message = new NotificationMessage(
            NotificationType,
            BuildData(integrationEvent, websiteName, lead.DataJson, lead.CreatedAtUtc),
            key);

        var relational = dbContext.Database.IsRelational();
        await using var transaction = relational && dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var receipt = LeadNotificationReceipt.Create(key, integrationEvent.LeadId, integrationEvent.TenantId, timeProvider.GetUtcNow());
        dbContext.LeadNotifications.Add(receipt);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(receipt).State = EntityState.Detached;
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            if (await AlreadySentAsync(key, cancellationToken))
            {
                logger.LogInformation("Lead notification {IdempotencyKey} was sent by a concurrent delivery.", key);
                return;
            }

            throw;
        }

        try
        {
            await notificationSender.SendAsync(message, cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch
        {
            // Release the claim so the outbox retry can send it.
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                dbContext.Entry(receipt).State = EntityState.Detached;
            }
            else
            {
                dbContext.LeadNotifications.Remove(receipt);
                await dbContext.SaveChangesAsync(CancellationToken.None);
            }

            throw;
        }

        dbContext.Entry(receipt).State = EntityState.Detached;
    }

    public static string IdempotencyKey(Guid eventId) => $"lead-captured:{eventId:N}";

    private Task<bool> AlreadySentAsync(string key, CancellationToken ct) =>
        dbContext.LeadNotifications.AsNoTracking().AnyAsync(r => r.IdempotencyKey == key, ct);

    private static Dictionary<string, string> BuildData(
        LeadCapturedNotificationRequested integrationEvent,
        string? websiteName,
        string dataJson,
        DateTimeOffset createdAt)
    {
        var data = new Dictionary<string, string>
        {
            ["leadId"] = integrationEvent.LeadId.ToString(),
            ["tenantId"] = integrationEvent.TenantId.ToString(),
            ["websiteId"] = integrationEvent.WebsiteId.ToString(),
            ["websiteName"] = websiteName ?? string.Empty,
            ["source"] = integrationEvent.Source,
            ["capturedAtUtc"] = createdAt.ToString("O")
        };

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in ContactFields)
                {
                    if (document.RootElement.TryGetProperty(field, out var value) &&
                        value.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(value.GetString()))
                    {
                        var text = value.GetString()!.Trim();
                        data[field] = text.Length > MaxFieldLength ? text[..MaxFieldLength] : text;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Malformed lead data must not block the notification: send the ids only.
        }

        return data;
    }
}
