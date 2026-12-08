using Buildy.BuildingBlocks.Infrastructure;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Application.Payments;
using Buildy.Modules.Billing.Infrastructure.Payments;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Buildy.Modules.Billing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("buildydb");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddBuildyPersistence(connectionString);
        services.AddDbContext<BillingDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                sql => sql
                    .MigrationsAssembly(typeof(BillingDbContext).Assembly.FullName)
                    .MigrationsHistoryTable("__EFMigrationsHistory", "billing")));

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IPaymentProvider, ManualPaymentProvider>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IPlanLimitService, PlanLimitService>();

        // Platform administration (SA-06): explicit target tenant, authorized by the API.
        services.AddScoped<IBillingTenantDbContextFactory, BillingTenantDbContextFactory>();
        services.AddScoped<IBillingAdminService, BillingAdminService>();
        // Plan of any tenant for the platform tenant directory (Agent B, SA-03).
        services.AddScoped<ITenantSubscriptionSummaryReader, BillingTenantSubscriptionSummaryReader>();
        // Platform usage dashboard (SA-07).
        services.AddScoped<IPlatformUsageService, PlatformUsageService>();

        return services;
    }
}
