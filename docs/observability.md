# Security and observability

## HTTP security

The API enables HSTS outside Development and adds `X-Content-Type-Options`,
`X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, and a restrictive
Content Security Policy to responses. Authentication endpoints use the
per-IP rate limits documented in [the authentication flow](api/auth-flow.md).

## Health endpoints

- `GET /health` is the readiness check and includes SQL Server connectivity.
- `GET /alive` is the liveness check and includes only the in-process `self`
  check.

Both endpoints return health status without exposing dependency details.

## Telemetry and safe logging

Aspire ServiceDefaults configures OpenTelemetry traces, metrics, and logs.
Azure Monitor export is enabled when `APPLICATIONINSIGHTS_CONNECTION_STRING`
is configured; OTLP export is enabled when `OTEL_EXPORTER_OTLP_ENDPOINT` is
configured. Supply these values through the deployment secret/configuration
store rather than committing them to application settings.

HTTP logging records only the request method and path, response status code,
and duration. It does not record request/response bodies, headers, or query
strings. Audit logs include the tenant, action, resource type and ID, and only
allowlisted metadata keys. Keep passwords, tokens, email addresses, and user
content out of audit metadata.
