using Microsoft.AspNetCore.Authorization;

namespace Buildy.BuildingBlocks.Infrastructure.Security;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
