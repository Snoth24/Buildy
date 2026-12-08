using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Buildy.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("BUILDY_SQL_CONNECTION_STRING")
            ?? "Server=localhost;Database=Buildy_Development;Integrated Security=true;TrustServerCertificate=true;Encrypt=false";
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "identity"))
            .Options;

        return new IdentityDbContext(options, DesignTimeCurrentTenant.Instance);
    }

    private sealed class DesignTimeCurrentTenant : ICurrentTenant
    {
        public static DesignTimeCurrentTenant Instance { get; } = new();

        public Guid? TenantId => null;
    }
}
