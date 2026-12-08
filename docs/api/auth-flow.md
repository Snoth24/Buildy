# Identity and authentication flow

The API uses ASP.NET Core Identity for account storage, password hashing,
lockout and one-time password-reset tokens. A registration creates a tenant,
the user account and an `Owner` membership in one SQL transaction. Signing in
selects the requested active tenant membership; if `tenantId` is omitted, the
oldest active membership is used.

## Endpoints

| Method and route | Access | Purpose |
| --- | --- | --- |
| `POST /api/auth/register` | Public, 3 requests/minute/IP | Create account and first tenant |
| `POST /api/auth/login` | Public, 5 requests/minute/IP | Issue access JWT and refresh cookie |
| `POST /api/auth/refresh` | Refresh cookie | Rotate refresh token and issue access JWT |
| `POST /api/auth/logout` | Refresh cookie | Revoke refresh token |
| `POST /api/auth/forgot-password` | Public, 2 requests/hour/IP | Send a reset link; always returns `202` |
| `POST /api/auth/reset-password` | Public | Redeem one-time password-reset token |
| `GET /api/users/me` | Access JWT | Read current profile and active tenant role |
| `PUT /api/users/me` | Access JWT | Update display name |
| `GET /api/users/{userId}` | `users.manage` | Read a member profile in the active tenant |
| `GET /api/users/roles` | `users.manage` | List supported tenant roles |
| `PUT /api/users/{userId}/role` | `users.manage` | Change a tenant membership role |

Authentication failures use generic responses. Password recovery does not
reveal whether an address has an account; delivery failures are logged without
recording the address or reset token. A refresh token is stored as a SHA-256
hash, rotated on use, and sent only in the `buildy.refresh` HttpOnly cookie.
Refresh tokens are bound to the ASP.NET Identity security stamp, so resetting a
password invalidates refresh tokens issued before the reset across all of the
user's tenant memberships.
The cookie is `Secure` outside Development, `SameSite=Strict`, and scoped to
`/api/auth`. The access JWT expires after 15 minutes by default.

The JWT carries `sub`, `tenant_id` and the role claim. `ITenantContext` reads
`tenant_id`, and permission policies derive from the tenant membership role
through `RolePermissionMap`. The current account can have memberships in
multiple tenants; a selected tenant is verified against the authenticated
account before a token is issued.

## Local configuration

Set a signing key using User Secrets; do not put it in `appsettings*.json`:

```powershell
$jwtKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Authentication:Jwt:SigningKey" $jwtKey --project src/backend/Api/Buildy.Api.csproj
```

Password recovery requires SMTP configuration and a frontend reset URL. Supply
these locally through User Secrets and use your mail provider's credentials:

```powershell
dotnet user-secrets set "Identity:Email:PasswordResetUrl" "https://localhost:4200/auth/reset-password" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:Host" "<smtp-host>" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:Port" "587" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:From" "<verified-sender>" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:Username" "<smtp-user>" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:Password" "<smtp-password>" --project src/backend/Api/Buildy.Api.csproj
dotnet user-secrets set "Identity:Email:Smtp:EnableSsl" "true" --project src/backend/Api/Buildy.Api.csproj
```

For deployment, set the same values through the secret store/environment
configuration. Use HTTPS for the reset URL and secure cookies in all deployed
environments.

HTTP security headers, health checks, and telemetry configuration are described
in [Security and observability](../observability.md).
