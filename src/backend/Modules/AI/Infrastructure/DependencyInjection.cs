using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.AI.Application.Contracts;
using Buildy.Modules.AI.Application.Services;
using Buildy.Modules.AI.Infrastructure.Providers;
using Buildy.Modules.AI.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Buildy.Modules.AI.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAiInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var provider = configuration["Ai:Provider"]?.Trim();
        if (string.IsNullOrEmpty(provider))
        {
            provider = "fake";
        }

        services.TryAddKeyedScoped<IAiProvider, DeterministicFakeAiProvider>("fake");
        if (!services.Any(descriptor =>
                descriptor.ServiceType == typeof(IAiProvider) &&
                string.Equals(descriptor.ServiceKey?.ToString(), provider, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"The configured AI provider '{provider}' is not registered. Register an IAiProvider with AddAiProvider<TProvider>.");
        }

        services.AddScoped<IAiProvider>(serviceProvider =>
            serviceProvider.GetRequiredKeyedService<IAiProvider>(provider));
        services.TryAddScoped<IAiSiteDraftGenerator, AiSiteDraftGenerator>();
        services.TryAddScoped<IAiSiteDraftService, AiSiteDraftService>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }

    public static IServiceCollection AddAiProvider<TProvider>(
        this IServiceCollection services,
        string providerName)
        where TProvider : class, IAiProvider
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        services.AddKeyedScoped<IAiProvider, TProvider>(providerName.Trim());
        return services;
    }
}
