using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Buildy.Modules.Sites.Infrastructure.Persistence;

public sealed class SitesDbContextFactory : IDesignTimeDbContextFactory<SitesDbContext>
{
    public SitesDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("BUILDY_SQL_CONNECTION_STRING")
            ?? "Server=localhost;Database=Buildy_Development;Integrated Security=true;TrustServerCertificate=true;Encrypt=false";

        var options = new DbContextOptionsBuilder<SitesDbContext>()
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "sites"))
            .Options;

        return new SitesDbContext(
            options,
            DesignTimeCurrentTenant.Instance,
            EmptyDomainEventDispatcher.Instance);
    }

    private sealed class DesignTimeCurrentTenant : ICurrentTenant
    {
        public static DesignTimeCurrentTenant Instance { get; } = new();
        public Guid? TenantId => null;
    }
}
