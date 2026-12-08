namespace Buildy.Modules.Sites.Infrastructure.Persistence;

/// <summary>
/// Proof that the "new lead" notification with this idempotency key was sent (Tarea 16B).
/// The outbox delivers at least once; this row makes the notification effect happen once.
/// Written by the background outbox processor, which has no tenant context, so it is not
/// tenant-owned: it is never exposed through the API.
/// </summary>
public sealed class LeadNotificationReceipt
{
    private LeadNotificationReceipt()
    {
    }

    public string IdempotencyKey { get; private set; } = string.Empty;
    public Guid LeadId { get; private set; }
    public Guid TenantId { get; private set; }
    public DateTimeOffset SentAtUtc { get; private set; }

    public static LeadNotificationReceipt Create(string idempotencyKey, Guid leadId, Guid tenantId, DateTimeOffset sentAt) =>
        new()
        {
            IdempotencyKey = idempotencyKey,
            LeadId = leadId,
            TenantId = tenantId,
            SentAtUtc = sentAt
        };
}
