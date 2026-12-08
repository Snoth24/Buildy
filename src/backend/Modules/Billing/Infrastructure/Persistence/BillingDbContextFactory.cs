using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Buildy.Modules.Billing.Infrastructure.Persistence;

public sealed class BillingDbContextFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    public BillingDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("BUILDY_SQL_CONNECTION_STRING")
            ?? "Server=localhost;Database=Buildy_Development;Integrated Security=true;TrustServerCertificate=true;Encrypt=false";
        var options = new DbContextOptionsBuilder<BillingDbContext>()
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "billing"))
            .Options;

        return new BillingDbContext(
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
