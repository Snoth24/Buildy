using System.Data.Common;

namespace Buildy.BuildingBlocks.Infrastructure.Persistence;

public interface IDbConnectionFactory
{
    DbConnection CreateConnection();
}
