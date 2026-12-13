# ADR-056 — Límites comerciales cuantitativos por tenant (ZH-PLATFORM-F4-A)

**Fecha:** 2026-12-12
**Estado:** Aceptado (reglas aprobadas por el propietario en la orden ZH-PLATFORM-F4-A y decisión sobre el
First Run, opción 2, 2026-12-12). Implementación sin commit; pendiente de auditoría y CI.
**Relacionados:** [ADR-055](ADR-055-commercial-entitlements-local-enforcement.md) (F3, se conserva íntegro),
[contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md) (F0-D06),
[D08 y D12](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md).

## Contexto

F0-D06 asignó al ERP contar la utilización real de empresas, usuarios, sucursales y bodegas y aplicar en
backend los límites que Platform calcula por tenant, de forma segura ante concurrencia y sin perder datos
ante una reducción (D12). F3 dejó una única proyección comercial local por tenant; F4 debía resolver qué
cuenta, el control concurrente y el tratamiento de los cambios de límites.

## Decisión

1. **Única fuente de derechos:** los cuatro límites se añaden a la proyección F3
   (`tenant_entitlement_projections.max_*` y su historial), con su validación, hashes, versionado,
   idempotencia, historial y caché. Cada límite es un entero ≥ 0 o `"unlimited"` explícito; los cuatro son
   obligatorios al publicar: omitido o `null` → `missing_limit:{recurso}`; otro valor → `invalid_limit`.
   Una omisión nunca equivale a ilimitado. Un cambio solo de límites es un cambio efectivo.
2. **Qué cuenta** (consumo real, ámbito tenant):
   - empresas administrativamente activas (`is_active`); la suspensión operativa no libera cupo;
   - identidades distintas con al menos una membresía activa en una empresa del tenant, sin las globales
     (rol global activo) ni las técnicas (actor de un cliente de integración); compartida entre empresas,
     cuenta una vez;
   - sucursales activas y bodegas activas del tenant (todas sus empresas).
   Los recursos iniciales obligatorios (empresa, sucursal y bodega principales, administrador) consumen cupo.
3. **Servicio único** `ICommercialLimitGuard` (Application) con persistencia y bloqueo en Infrastructure
   (`ICommercialUsageStore`). Solo crear o reactivar exige disponibilidad; editar sin incrementar, no.
   Sin derechos que admitan incrementos (proyección ausente, `restricted`, `suspended` o vencida tras la
   contingencia) → `COMMERCIAL_LIMIT_UNAVAILABLE` (403); sin cupo → `COMMERCIAL_LIMIT_EXCEEDED` (409).
4. **Concurrencia:** el bloqueo es el mismo `pg_advisory_xact_lock` por tenant de
   `AcquireDefaultProvisioningLockAsync` (reentrante en la transacción). Lo toman la publicación de la
   proyección (antes del `FOR UPDATE` de su fila: orden advisory → fila), el aprovisionamiento y cada
   incremento. Proyección y consumo se leen de PostgreSQL bajo el bloqueo, dentro de la transacción que
   confirma la escritura; nunca del snapshot cacheado. El control exige transacción activa.
5. **Reducción (D12):** una versión nueva con algún límite inferior al consumo real se rechaza (422
   `limit_below_usage:{recurso}`) sin aplicar nada; Platform regulariza antes. Nunca se desactivan ni
   eliminan recursos por un cambio comercial.
6. **Puntos de cumplimiento:** `CompanyProvisioningService` (empresa administrada y automática, membresía
   del creador, administrador inicial), `OrganizationBootstrapStep` (sucursal y bodega principales solo al
   crearlas), `UpdateCompanyForAdminCoreHandler` (reactivación), `UpsertCompanyUserMembershipHandler` (alta y
   reactivación, también desde `CreateSystemUserHandler`), sucursales (crear activa, reactivar al editar,
   habilitar) y bodegas (crear, habilitar). Un rechazo revierte la transacción completa.
7. **Contrato:** `GET /api/integration/v1/tenants/{tenantId}/usage` con el scope específico
   `integration.usage.read` y el ámbito de F2: por recurso, consumo real, límite efectivo y disponibilidad;
   solo agregados.
8. **Standalone y exentos:** sin control, sin bloqueo y sin transacción adicional (comportamiento previo).
9. **First Run en ManagedSaaS (opción 2 del propietario):** sin bypass ni exención implícita. Su tenant nuevo
   no tiene proyección ni puede figurar antes como exento: la empresa automática se rechaza
   (`COMMERCIAL_LIMIT_UNAVAILABLE`) y la instalación se revierte completa (token vigente). Procedimiento
   soportado: First Run en Standalone, configurar ese tenant como protegido y exento (F3) y pasar a
   ManagedSaaS. La marca ManagedSaaS no vuelve automáticamente a Standalone (ADR-055 §1).

## Consecuencias

- La auto-sanación del login (empresa automática) también queda sujeta: un tenant ManagedSaaS sin empresa
  activa y sin cupo o sin derechos no la recrea (rechazo controlado).
- Las respuestas de los endpoints que incrementan consumo pueden incluir los dos códigos comerciales nuevos.
- F4-B (aprovisionamiento automatizado, invitaciones) se decide en [ADR-057](ADR-057-automated-tenant-provisioning.md); F5
  (planes, facturación) sigue sin autorizar.

## Referencias

- [Seguridad § Límites comerciales](../architecture/security.md#límites-comerciales-por-tenant-zh-platform-f4-a)
- [Contratos § Consumo comercial](../architecture/contracts.md#consumo-comercial--apiintegrationv1tenantstenantidusage-zh-platform-f4-a)
- [Despliegue § Instalación inicial y paso a ManagedSaaS](../deployment/README.md#instalación-inicial-y-paso-a-managedsaas-zh-platform-f4-a)
