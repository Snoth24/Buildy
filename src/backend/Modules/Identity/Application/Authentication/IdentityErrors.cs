using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Identity.Application.Authentication;

public static class IdentityErrors
{
    public static readonly Error EmailAlreadyRegistered =
        new("identity.email_conflict", "An account with this email already exists.");

    public static readonly Error InvalidCredentials =
        new("identity.invalid_credentials", "The email or password is incorrect.");

    public static readonly Error TenantRequired =
        new("identity.tenant_required", "Select a tenant to continue.");

    public static readonly Error InvalidRefreshToken =
        new("identity.invalid_refresh_token", "The refresh token is invalid or expired.");

    public static readonly Error InvalidResetToken =
        new("identity.invalid_reset_token", "The password reset request is invalid or expired.");

    public static readonly Error EmailDeliveryUnavailable =
        new("identity.email_delivery_unavailable", "Password recovery email could not be delivered.");

    public static readonly Error UserNotFound =
        new("identity.user_not_found", "The requested user was not found in this tenant.");

    public static readonly Error RoleChangeForbidden =
        new("identity.role_change_forbidden", "You are not allowed to assign this role.");

    public static readonly Error LastOwner =
        new("identity.last_owner", "A tenant must have at least one active owner.");

    public static readonly Error InvalidProfile =
        new("identity.invalid_profile", "The profile details are invalid.");

    public static readonly Error InvalidRole =
        new("identity.invalid_role", "The requested tenant role is invalid.");

    public static readonly Error TenantSuspended =
        new("identity.tenant_suspended", "This account is suspended. Contact support.");
}
