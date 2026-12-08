# ADR-0001: Terraform como IaC principal

- **Estado:** Aceptado
- **Fecha:** 2026-12-05

## Contexto

Buildy Fase 1 debe desplegarse en Azure de forma reproducible. El repositorio ya contiene un esqueleto en `infra/terraform/`, mientras que mantener Terraform y Bicep como definiciones equivalentes duplicaría recursos y aumentaría el costo de operación.

## Decisión

Terraform será la fuente principal de infraestructura como código para la Fase 1. Los recursos y ambientes nuevos se añadirán al árbol existente `infra/terraform/`, siguiendo módulos reutilizables cuando haya más de un consumidor.

Bicep no se utilizará en paralelo para declarar los mismos recursos. Si una necesidad concreta justifica cambiar de herramienta o introducir Bicep para un caso delimitado, se registrará una nueva decisión antes de duplicar infraestructura.

## Consecuencias

- El equipo mantiene un único modelo declarativo para los ambientes de Buildy.
- Los cambios de infraestructura se revisan mediante `plan` antes de aplicarse.
- El estado de Terraform debe almacenarse de forma remota y segura antes de operar ambientes compartidos; no se deben guardar secretos ni estado sensible en el repositorio.
- Los pipelines de Azure DevOps ejecutarán validación y despliegue de Terraform.
