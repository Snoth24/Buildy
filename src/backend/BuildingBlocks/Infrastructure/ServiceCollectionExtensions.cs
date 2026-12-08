using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Application.Notifications;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Audit;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.BuildingBlocks.Infrastructure.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Notifications;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Buildy.BuildingBlocks.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBuildyCore(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<BuildyTenantContext>();
        services.TryAddScoped<ITenantContext>(
            provider => provider.GetRequiredService<BuildyTenantContext>());
        services.TryAddScoped<ITenantContextSetter>(
            provider => provider.GetRequiredService<BuildyTenantContext>());
        services.TryAddScoped<ICurrentTenant, HttpCurrentTenant>();
        services.TryAddScoped<ICurrentUser, HttpCurrentUser>();
        services.TryAddSingleton<IPlatformAccessRegistry, DenyAllPlatformAccessRegistry>();
        services.TryAddScoped<IAuditLogger, LoggingAuditLogger>();
        services.TryAddScoped<INotificationSender, LoggingNotificationSender>();
        services.TryAddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.TryAddScoped<IIntegrationEventDispatcher, IntegrationEventDispatcher>();
        services.AddAuthorization();
        services.TryAddEnumerable(
            ServiceDescriptor.Scoped<IAuthorizationHandler, PermissionAuthorizationHandler>());

        return services;
    }

    public static IServiceCollection AddBuildyPersistence(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddBuildyCore();
        services.TryAddSingleton<IDbConnectionFactory>(
            _ => new SqlServerDbConnectionFactory(connectionString));
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    public static IServiceCollection AddDomainEventHandler<TDomainEvent, THandler>(
        this IServiceCollection services)
        where TDomainEvent : class, Buildy.BuildingBlocks.SharedKernel.Domain.IDomainEvent
        where THandler : class, IDomainEventHandler<TDomainEvent>
    {
        services.AddScoped<IDomainEventHandler<TDomainEvent>, THandler>();
        services.TryAddEnumerable(
            ServiceDescriptor.Scoped<IDomainEventHandlerInvoker, DomainEventHandlerInvoker<TDomainEvent>>());
        return services;
    }

    public static IServiceCollection AddIntegrationEventHandler<TIntegrationEvent, THandler>(
        this IServiceCollection services)
        where TIntegrationEvent : class, IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TIntegrationEvent>
    {
        services.AddScoped<IIntegrationEventHandler<TIntegrationEvent>, THandler>();
        services.TryAddEnumerable(
            ServiceDescriptor.Scoped<IIntegrationEventHandlerInvoker, IntegrationEventHandlerInvoker<TIntegrationEvent>>());
        return services;
    }
}
