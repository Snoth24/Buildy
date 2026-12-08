using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Application.Notifications;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.BuildingBlocks.Infrastructure.Persistence.Outbox;
using Buildy.Modules.Sites.Application.Events;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Events;
using Buildy.Modules.Sites.Infrastructure.Events;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 16B: LeadCaptured → outbox → INotificationSender. A failed notification never loses the
/// lead, and redeliveries never notify twice. Uses SQLite so transactions and ExecuteUpdate are real.
/// </summary>
public sealed class SitesLeadNotificationTests : IAsyncLifetime
{
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly MutableTenant _currentTenant = new();
    private readonly MutableClock _clock = new(new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeNotificationSender _sender = new();
    private SqliteConnection _connection = null!;
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentTenant>(_currentTenant);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<INotificationSender>(_sender);
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
        services.AddDbContext<SitesSqliteDbContext>(options => options.UseSqlite(_connection));
        services.AddScoped<SitesDbContext>(sp => sp.GetRequiredService<SitesSqliteDbContext>());
        services.AddScoped<IOutbox, EfOutbox<SitesDbContext>>();
        services.AddDomainEventHandler<LeadCapturedDomainEvent, LeadCapturedDomainEventHandler>();
        services.AddIntegrationEventHandler<LeadCapturedNotificationRequested, LeadCapturedNotificationHandler>();
        services.AddScoped<OutboxProcessor<SitesDbContext>>();
        _provider = services.BuildServiceProvider(validateScopes: true);

        await using var scope = _provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SitesDbContext>().Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Capturing_a_lead_stores_the_notification_in_the_outbox_in_the_same_save()
    {
        var leadId = await CaptureLeadAsync();

        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SitesDbContext>();
        Assert.True(await db.Leads.IgnoreQueryFilters().AnyAsync(l => l.Id == leadId));
        var message = Assert.Single(await db.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Equal(typeof(LeadCapturedNotificationRequested).FullName, message.EventType);
        Assert.Equal(OutboxMessageStatus.Pending, message.Status);
        Assert.Contains(leadId.ToString(), message.Payload);
        Assert.Empty(_sender.Sent); // nothing external happens inside the request
    }

    [Fact]
    public async Task A_failed_notification_keeps_the_lead_and_is_sent_once_on_retry()
    {
        var leadId = await CaptureLeadAsync();
        _sender.FailuresLeft = 1;

        Assert.Equal(1, await ProcessOutboxAsync());

        await using (var scope = _provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SitesDbContext>();
            var pending = await db.OutboxMessages.AsNoTracking().SingleAsync();
            Assert.Equal(OutboxMessageStatus.Pending, pending.Status);
            Assert.Equal(1, pending.AttemptCount);
            Assert.True(await db.Leads.IgnoreQueryFilters().AnyAsync(l => l.Id == leadId)); // lead not lost
            Assert.Empty(await db.LeadNotifications.ToListAsync()); // claim released
            _clock.Now = pending.NextAttemptAtUtc;
        }

        Assert.Equal(1, await ProcessOutboxAsync());

        var sent = Assert.Single(_sender.Sent);
        Assert.Equal(LeadCapturedNotificationHandler.NotificationType, sent.Type);
        Assert.StartsWith("lead-captured:", sent.IdempotencyKey);
        Assert.Equal(leadId.ToString(), sent.Data["leadId"]);
        Assert.Equal(_tenant.ToString(), sent.Data["tenantId"]);
        Assert.Equal("Veterinaria Patitas", sent.Data["websiteName"]);
        Assert.Equal("Ana", sent.Data["name"]);
        Assert.Equal("ana@example.com", sent.Data["email"]);
        Assert.False(sent.Data.ContainsKey("internalNote")); // only contact fields are forwarded
        Assert.Equal(2, _sender.Attempts);

        await using var verify = _provider.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<SitesDbContext>();
        Assert.Equal(OutboxMessageStatus.Processed, (await verifyDb.OutboxMessages.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(sent.IdempotencyKey, (await verifyDb.LeadNotifications.SingleAsync()).IdempotencyKey);
    }

    [Fact]
    public async Task A_redelivered_message_does_not_notify_twice()
    {
        await CaptureLeadAsync();
        Assert.Equal(1, await ProcessOutboxAsync());
        Assert.Single(_sender.Sent);

        // The send worked but the message went back to pending (e.g. the processor crashed before
        // marking it, or its lease expired): the outbox delivers it again.
        await using (var scope = _provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SitesDbContext>();
            await db.OutboxMessages.ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, _clock.Now));
        }

        Assert.Equal(1, await ProcessOutboxAsync());

        Assert.Single(_sender.Sent);
        Assert.Equal(1, _sender.Attempts);
        await using var verify = _provider.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<SitesDbContext>();
        Assert.Equal(OutboxMessageStatus.Processed, (await verifyDb.OutboxMessages.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Repeated_failures_end_in_dead_letter_without_losing_the_lead()
    {
        var leadId = await CaptureLeadAsync();
        _sender.FailuresLeft = int.MaxValue;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(1, await ProcessOutboxAsync());
            await using var scope = _provider.CreateAsyncScope();
            var message = await scope.ServiceProvider.GetRequiredService<SitesDbContext>().OutboxMessages.AsNoTracking().SingleAsync();
            _clock.Now = message.NextAttemptAtUtc;
        }

        await using var verify = _provider.CreateAsyncScope();
        var db = verify.ServiceProvider.GetRequiredService<SitesDbContext>();
        Assert.Equal(OutboxMessageStatus.DeadLetter, (await db.OutboxMessages.AsNoTracking().SingleAsync()).Status);
        Assert.True(await db.Leads.IgnoreQueryFilters().AnyAsync(l => l.Id == leadId));
        Assert.Empty(_sender.Sent);
        Assert.Empty(await db.LeadNotifications.ToListAsync());
    }

    // ---- helpers ------------------------------------------------------------------------

    /// <summary>A public form submission: request with the site's tenant resolved.</summary>
    private async Task<Guid> CaptureLeadAsync()
    {
        _currentTenant.TenantId = _tenant;
        try
        {
            await using var scope = _provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SitesDbContext>();
            var website = Website.Create(_tenant, "Veterinaria Patitas", $"patitas-{Guid.NewGuid():N}"[..20]).Value!;
            website.ClearDomainEvents(); // only the lead event matters here
            db.Websites.Add(website);
            var lead = Lead.Capture(
                _tenant,
                website.Id,
                LeadSource.Form,
                """{"name":"Ana","email":"ana@example.com","message":"Quiero una cita","internalNote":"x"}""");
            db.Leads.Add(lead);
            await db.SaveChangesAsync();
            return lead.Id;
        }
        finally
        {
            _currentTenant.TenantId = null;
        }
    }

    /// <summary>The background processor: its own scope and no tenant.</summary>
    private async Task<int> ProcessOutboxAsync()
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxProcessor<SitesDbContext>>()
            .ProcessBatchAsync(CancellationToken.None);
    }

    private sealed class MutableTenant : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeNotificationSender : INotificationSender
    {
        public int FailuresLeft { get; set; }
        public int Attempts { get; private set; }
        public List<NotificationMessage> Sent { get; } = [];

        public Task SendAsync(NotificationMessage message, CancellationToken ct)
        {
            Attempts++;
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new HttpRequestException("Notification provider unavailable.");
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}

/// <summary>SitesDbContext on SQLite: DateTimeOffset stored as UTC ticks so it can be compared and ordered.</summary>
public sealed class SitesSqliteDbContext(
    DbContextOptions<SitesSqliteDbContext> options,
    ICurrentTenant currentTenant,
    IDomainEventDispatcher domainEventDispatcher) : SitesDbContext(options, currentTenant, domainEventDispatcher)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var converter = new ValueConverter<DateTimeOffset, long>(
            value => value.UtcDateTime.Ticks,
            ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
        var nullableConverter = new ValueConverter<DateTimeOffset?, long?>(
            value => value.HasValue ? value.Value.UtcDateTime.Ticks : null,
            ticks => ticks.HasValue ? new DateTimeOffset(ticks.Value, TimeSpan.Zero) : null);

        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            if (property.ClrType == typeof(DateTimeOffset))
            {
                property.SetValueConverter(converter);
            }
            else if (property.ClrType == typeof(DateTimeOffset?))
            {
                property.SetValueConverter(nullableConverter);
            }
        }
    }
}
