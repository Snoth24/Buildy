using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence;

public sealed class SqlServerDbConnectionFactory(string connectionString) : IDbConnectionFactory
{
    public DbConnection CreateConnection() => new SqlConnection(connectionString);
}
