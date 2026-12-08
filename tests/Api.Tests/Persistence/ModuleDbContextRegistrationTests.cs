using Buildy.Modules.Billing.Infrastructure;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Identity.Infrastructure;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.Modules.Sites.Infrastructure;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.Persistence;

/// <summary>
/// With several module contexts registered, the non-generic DbContextOptions service resolves to
/// the last context registered. A context that takes untyped options then receives another
/// module's options and fails at construction, which stopped the API at startup.
/// </summary>
public sealed class ModuleDbContextRegistrationTests
{
    [Theory]
    [InlineData(typeof(IdentityDbContext))]
    [InlineData(typeof(BillingDbContext))]
    [InlineData(typeof(SitesDbContext))]
    public void Each_module_context_resolves_with_its_own_options_when_all_modules_are_registered(Type contextType)
    {
        using var provider = BuildApiModules().BuildServiceProvider();
        using var scope = provider.CreateScope();

        var context = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);

        Assert.IsType(contextType, context);
        Assert.NotEmpty(context.Model.GetEntityTypes());
    }

    private static ServiceCollection BuildApiModules()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Never opened: building a context does not connect.
                ["ConnectionStrings:buildydb"] = "Server=localhost;Database=Buildy_Registration_Test;Integrated Security=true;TrustServerCertificate=true",
                ["ConnectionStrings:blobs"] = "UseDevelopmentStorage=true"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);

        // Same order as Program.cs.
        services.AddIdentityInfrastructure(configuration);
        services.AddBillingInfrastructure(configuration);
        services.AddSitesInfrastructure(configuration);
        return services;
    }
}
