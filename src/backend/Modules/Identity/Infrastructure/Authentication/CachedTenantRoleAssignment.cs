using Buildy.Modules.Identity.Domain.Tenants;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed record CachedTenantRoleAssignment(Guid TenantId, TenantRole Role);
