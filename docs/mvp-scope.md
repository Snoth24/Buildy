# Buildy Sites: alcance del MVP

## Objetivo

Entregar la primera versión funcional de Buildy Sites: un SaaS multi-tenant para que un emprendedor pueda registrarse, elegir un plan y una plantilla, personalizar un sitio básico y publicarlo en menos de cinco minutos. El producto inicial es un constructor de sitios, con una arquitectura que permita evolucionar hacia Buildy Commerce, CRM, Business OS y ERP sin reescribir los límites de dominio.

La plataforma se construye sobre .NET 10, ASP.NET Core, Angular y .NET Aspire. SQL Server es la base de datos principal; EF Core se utiliza para comandos y transacciones, Dapper para consultas y HybridCache con Redis como caché distribuida.

## Flujo de activación

1. El usuario completa el registro y se crea o selecciona su tenant.
2. Selecciona un plan disponible y una plantilla profesional.
3. Personaliza el contenido esencial: textos, secciones, imágenes, llamada a la acción y datos de contacto.
4. Previsualiza el sitio y lo publica en un subdominio gratuito de Buildy.
5. El sitio publicado queda accesible mediante su URL pública y el usuario puede volver a editarlo.

La medición principal es el tiempo desde el evento de auditoría `user.registered` hasta el primer `site.published` del mismo tenant. El objetivo individual es un tiempo transcurrido de hasta 300 segundos. Los eventos deben registrarse en UTC y después de confirmar la operación correspondiente.

### Consulta de medición

La siguiente consulta SQL Server ilustra la medición por tenant. Asume una tabla de auditoría con las columnas `TenantId`, `EventName` y `OccurredAtUtc`; el nombre físico y el mapeo deberán alinearse con el modelo `AuditLog` cuando se implemente persistencia.

```sql
WITH Registrations AS
(
    SELECT
        TenantId,
        MIN(OccurredAtUtc) AS RegisteredAtUtc
    FROM dbo.AuditEvents
    WHERE EventName = 'user.registered'
      AND TenantId IS NOT NULL
    GROUP BY TenantId
),
FirstPublications AS
(
    SELECT
        e.TenantId,
        MIN(e.OccurredAtUtc) AS PublishedAtUtc
    FROM dbo.AuditEvents AS e
    INNER JOIN Registrations AS r
        ON r.TenantId = e.TenantId
    WHERE e.EventName = 'site.published'
      AND e.OccurredAtUtc >= r.RegisteredAtUtc
    GROUP BY e.TenantId
)
SELECT
    r.TenantId,
    r.RegisteredAtUtc,
    p.PublishedAtUtc,
    duration.ElapsedMilliseconds,
    CAST(duration.ElapsedMilliseconds / 1000.0 AS decimal(19, 3)) AS ElapsedSeconds,
    CAST(duration.ElapsedMilliseconds / 60000.0 AS decimal(19, 3)) AS ElapsedMinutes,
    CASE
        WHEN duration.ElapsedMilliseconds <= 300000 THEN CAST(1 AS bit)
        ELSE CAST(0 AS bit)
    END AS MeetsFiveMinuteGoal
FROM Registrations AS r
INNER JOIN FirstPublications AS p
    ON p.TenantId = r.TenantId
CROSS APPLY (VALUES (DATEDIFF_BIG(MILLISECOND, r.RegisteredAtUtc, p.PublishedAtUtc)))
    AS duration(ElapsedMilliseconds)
ORDER BY r.RegisteredAtUtc;
```

La consulta toma el primer registro y la primera publicación válida de cada tenant. Los tenants sin publicación no aparecen en este resultado; deben contarse aparte como registros incompletos para no sesgar la métrica. No se deben comparar eventos de tenants distintos.

### Protocolo de prueba de usuario

1. Usar una cuenta y un tenant nuevos, sin eventos anteriores de registro o publicación.
2. Completar el flujo de activación de principio a fin. No hace falta un cronómetro manual: la fuente oficial son las marcas UTC de auditoría.
3. Confirmar que `user.registered` y `site.published` se guardaron con el mismo `TenantId`, y que la publicación ocurrió después del registro.
4. Consultar el resultado para ese tenant. La prueba cumple el objetivo cuando `ElapsedSeconds` es menor o igual a 300; si no existe `site.published`, registrar la prueba como incompleta, no como éxito.

## Incluido en la Fase 1

- **Identity y tenants:** registro, inicio de sesión, recuperación de acceso, perfil, pertenencia a tenant y roles Owner, Admin, Editor y Viewer.
- **Billing:** planes Free, Pro y Business, suscripciones, estado y límites aplicados en el backend. Se permite una implementación manual inicial del pago detrás de `IPaymentProvider`; no se integran todavía todos los proveedores externos.
- **Sites:** administración de varios sitios por tenant, catálogo inicial de plantillas, páginas y secciones editables, borradores, vista previa y publicación.
- **Experiencia de construcción:** portal Angular, selección guiada de plantilla y edición visual básica, priorizando el flujo de publicación en menos de cinco minutos.
- **Captación:** formularios, creación de leads asociados al tenant y al sitio, y enlace de WhatsApp configurable.
- **Contenido:** administración segura de archivos multimedia, SEO básico y Laby AI como servicio base que propone estructura y contenido para revisión del usuario.
- **Operación:** aislamiento multi-tenant, auditoría de acciones importantes, health checks, OpenTelemetry y métricas iniciales de usuarios, sitios publicados y uso de IA.
- **Infraestructura:** ejecución local con Aspire y preparación del despliegue Azure según la decisión de IaC registrada en el ADR correspondiente.

La publicación en subdominio gratuito es el primer camino crítico. La conexión de dominios propios, verificación DNS y HTTPS forman parte de la Fase 1, pero se priorizan después de validar la publicación en subdominio.

## Fuera del alcance funcional inicial

- Funcionalidad activa de Commerce, CRM, Automation o ERP. Estos dominios permanecen como esqueletos para fases futuras.
- Analytics como módulo de negocio activo; las métricas iniciales se cubren mediante observabilidad.
- Integraciones de pago con Yape, Niubiz, Culqi o Mercado Pago hasta que se priorice y acuerde un proveedor.
- Microservicios, RabbitMQ o Azure Service Bus antes de que exista una necesidad operativa que los justifique.
- Un asistente empresarial general o capacidades de IA que publiquen cambios sin aprobación explícita del usuario.
- Stored procedures como mecanismo de acceso principal; se incorporan solo si una consulta medida lo justifica.

## Criterios de aceptación del MVP

1. Un usuario nuevo puede registrarse y queda asociado a un tenant.
2. El usuario puede elegir un plan y una plantilla, crear un sitio y editar su contenido esencial.
3. Puede previsualizar y publicar el sitio en un subdominio gratuito.
4. El tiempo entre `user.registered` y el primer `site.published` del mismo tenant se puede consultar y comparar con el objetivo de 300 segundos.
5. Las operaciones de sitios, leads y archivos respetan el tenant y los permisos del usuario.
6. El sitio publicado incluye metadatos SEO esenciales, contacto/WhatsApp y un formulario que registra un lead.
7. Las propuestas generadas por Laby AI requieren revisión y confirmación del usuario.
8. El build y las pruebas automatizadas de los flujos críticos pasan en CI.
