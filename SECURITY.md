# Política de Seguridad

## Versiones Soportadas

Actualmente en fase **pre-1.0 (v0.x)**. No hay versiones LTS oficiales.

| Versión | Estado | Soporte Seguridad |
|---------|--------|-------------------|
| `dev` (main branch) | Activo | Best-effort; parches en siguiente release |
| Tags `v0.x.y` | Históricos | Sin backports garantizados |

> **Antes de v1.0.0**: La API y superficie de ataque pueden cambiar sin aviso. Fija versión exacta en dependencias.

---

## Reportar una Vulnerabilidad

**NO abras un issue público** para vulnerabilidades de seguridad.

### Contacto

📧 **security@itlab.pe**

Incluye en tu reporte:

1. **Descripción** clara de la vulnerabilidad
2. **Pasos para reproducir** (PoC si es posible)
3. **Impacto potencial** (confidencialidad, integridad, disponibilidad)
4. **Versión/commit** afectado
5. **Tu información de contacto** para seguimiento

### Tiempos de Respuesta (Objetivo)

| Severidad | Respuesta Inicial | Fix Target |
|-----------|-------------------|------------|
| Crítica (RCE, auth bypass, data leak) | ≤ 24h | ≤ 72h |
| Alta (SQLi, XSS stored, privilege escalation) | ≤ 48h | ≤ 7 días |
| Media (XSS reflected, info disclosure) | ≤ 5 días | ≤ 30 días |
| Baja (rate limiting, headers) | ≤ 10 días | Próximo release |

---

## Proceso de Divulgación Coordinada

1. **Recibimos** tu reporte → confirmación en 24h laborables
2. **Validamos** y reproducimos → asignamos severidad (CVSS 4.0)
3. **Desarrollamos fix** en rama privada `security/fix-<id>`
4. **Coordinamos** divulgación contigo (mínimo 7 días antes de publicación)
5. **Publicamos**:
   - Security Advisory en GitHub/Azure DevOps
   - Tag de release con fix (`vX.Y.Z+1`)
   - Entrada en `CHANGELOG.md` tipo `Security`
   - Crédito (si lo deseas) en advisory

---

## Superficie de Ataque Actual (Fase 1)

| Componente | Riesgo | Mitigaciones |
|------------|--------|--------------|
| **Auth (Identity)** | Account takeover, token theft | ASP.NET Core Identity + JWT short-lived (15m), refresh token rotation, MFA opcional, rate limit login |
| **Multi-tenancy** | Data leakage cross-tenant | Row-level security (RLS) en SQL, `TenantId` obligatorio en todas las queries, middleware de resolución |
| **API pública** | Injection, mass assignment | Minimal APIs + validation (FluentValidation), DTOs estrictos, `[BindNever]` / `ignore` en EF |
| **File upload (Sites)** | RCE via upload, path traversal | Validación MIME + extension, almacenamiento en Blob (no FS), sanitización nombre, scan antivirus (futuro) |
| **Laby AI (prompts)** | Prompt injection, data exfiltration | System prompts hardened, user input delimitado, output parsing estricto, logging auditoría |
| **Billing (webhooks)** | Replay, tampering | Verificación firma HMAC (Stripe/MercadoPago), idempotency keys, outbox pattern |
| **Secrets** | Leak en repo/CI | Azure Key Vault (prod), `dotnet user-secrets` (dev), GitHub Secrets (CI), `.gitignore` estricto |
| **Dependencies** | Supply chain | Dependabot (weekly), `dotnet list package --vulnerable` + `npm audit` en CI, SBOM (CycloneDX) |

---

## Hardening Checklist (Pre-Production)

- [ ] **TLS 1.2+** everywhere (Front Door → App Service → SQL)
- [ ] **HSTS**, **CSP**, **X-Frame-Options**, **Referrer-Policy** headers
- [ ] **CORS** restrictivo (solo dominios permitidos)
- [ ] **Rate limiting** global + por endpoint (IP + user)
- [ ] **WAF** (Azure Front Door WAF managed rules + custom)
- [ ] **SQL**: Always Encrypted para PII, TDE, backups cifrados
- [ ] **Key Vault**: HSM-backed, rotation automática (90 días), purge protection
- [ ] **Logging**: Sin PII/tokens en logs; correlation IDs obligatorios
- [ ] **Auditoría**: Eventos críticos inmutables (Append-only table / Event Store)
- [ ] **Pen test**: Anual + post-major-release

---

## Hallazgos Conocidos (Won't Fix / Accepted Risk)

| ID | Componente | Descripción | Justificación | Mitigación Parcial |
|----|------------|-------------|---------------|-------------------|
| SEC-001 | Local dev | HTTP localhost (no TLS) | Complejidad cert dev | Solo loopback; no expuesto |
| SEC-002 | AI prompts | Posible prompt injection v0 | Modelo no expone datos sensibles | Delimitadores + output validation |

---

## Recursos

- [OWASP Top 10 2021](https://owasp.org/Top10/)
- [OWASP ASVS 4.0](https://owasp.org/www-project-application-security-verification-standard/)
- [.NET Security Best Practices](https://learn.microsoft.com/en-us/dotnet/standard/security/)
- [Angular Security Guide](https://angular.io/guide/security)
- [Azure Security Benchmark](https://learn.microsoft.com/en-us/security/benchmark/azure/)

---

## Contacto de Emergencia

Para incidentes activos en producción: **+51 9XX XXX XXX** (on-call rotativo, ver `#buildy-oncall` interno).

---

*Última actualización: 2026-12-06*