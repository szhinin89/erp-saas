# ADR-055 — Cumplimiento comercial local de derechos publicados por ZH Platform (ZH-PLATFORM-F3)

**Fecha:** 2026-12-12
**Estado:** Aceptado (decisiones A–E del propietario, 2026-12-12). Implementado y publicado en `main`
(`b80963745`, `37aabf580`, `6d097f57b`); cierre técnico con CI #1311 SUCCESS. Los límites cuantitativos
(F4-A) amplían esta misma proyección: [ADR-056](ADR-056-commercial-quantitative-limits.md).
**Relacionados:** [D01–D20](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md), [contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md) (F0-D01, D02, D04, D05), [ADR-ERP-001](ADR-ERP-001-core-independence.md), [ADR-ERP-002](ADR-ERP-002-platform-separation.md).

## Contexto

F1 publicó el catálogo funcional (capacidades, dependencias y resolución de operaciones) y F2 la
identidad técnica de integración. Faltaba aplicar, en la modalidad SaaS administrada, el techo comercial
que Platform calcula por tenant, sin dependencias ERP → Platform, sin modelos de planes en el ERP y sin
debilitar RBAC, aislamiento ni procesos fiscales y contables.

## Decisión

1. **Modalidad** `Erp:DeploymentMode` (`Standalone` por defecto, `ManagedSaaS`) con marca persistente de
   un solo sentido (`deployment_mode_state`): una base ManagedSaaS nunca vuelve a Standalone por
   configuración ausente o inválida; Standalone explícito sobre una base marcada impide arrancar. Solo la
   libera la operación fuera de línea `deployment-mode-release --confirm` (fila conservada, sin borrado).
2. **Proyección local** publicada por Platform (`PUT /api/integration/v1/tenants/{id}/entitlements`,
   scope `integration.entitlements.write`; consulta con `integration.entitlements.read`): versión
   monotónica, capacidades comerciales efectivas con sus dependencias obligatorias, estado
   (`active`/`restricted`/`suspended`), emisión y vencimiento UTC. Escritura atómica (fila bloqueada +
   guarda de versión), reintento idéntico idempotente sin ampliar vigencia, conflicto ante misma versión
   con otro contenido, rechazo de versiones antiguas, historial de cambios efectivos y acumulación de
   capacidades históricas. Integridad: la autenticidad la da el canal `IntegrationBearer`; el SHA-256
   canónico solo identifica el contenido (idempotencia y conciliación), nunca autentica.
3. **Puerto único** `IExternalEntitlementService` (sustituye la referencia histórica inexistente
   `ITenantCapabilities` y el adaptador permisivo): Standalone sin restricciones; ManagedSaaS lee la
   proyección local con caché versionada.
4. **Política canónica** derivada una vez del catálogo F1: acción acreditada → su capacidad; inferida →
   techo del permiso exclusivo; compartida → cualquiera de las capacidades compartidas declaradas;
   acciones sin `perm:` → `SessionHandlersCsv` o exención de sistema explícita; ambigua → todas sus
   candidatas (no queda ninguna: `journal-entries/by-source` se acreditó al diario por evidencia de caso
   de uso y DTO). Se aplica en el servidor (middleware antes de RBAC y del cuerpo) y en
   `RuntimePermissionAuthorizer` antes del bypass Admin.
5. **Decisión A — correcciones vinculadas:** devoluciones, notas de crédito, anulaciones y reversos sobre
   documentos existentes permitidos aunque la capacidad se haya retirado o el tenant esté restringido
   (`CorrectionHandlersCsv`), conservando RBAC y todas las validaciones del caso de uso (documento
   original, pertenencia, saldos y cantidades). Nunca una venta o compra nueva independiente.
6. **Decisión B — consulta histórica:** consultas y exportaciones de información existente
   (`HistoryHandlersCsv`, declaradas por acción, no por verbo HTTP) disponibles para capacidades retiradas
   y en restricción; las consultas que preparan operaciones nuevas (cálculos, búsquedas de ítems,
   precios) quedan fuera.
7. **Decisión C — suspensión:** bloquea operaciones nuevas y conserva inicio de sesión, consulta y
   exportación histórica, correcciones vinculadas, procesos iniciados (`ContinuityHandlersCsv`),
   seguridad y auditoría. Distinta del bloqueo de identidad, tenant o empresa por seguridad.
8. **Decisión D — tenants propios de ZH:** exención explícita `CommercialEntitlements:ExemptTenantIds`,
   validada como subconjunto de `Integration:ProtectedTenantIds`; no es automática ni concede acceso
   financiero, RBAC ni entre tenants.
9. **Decisión E — vigencia:** ordinaria 48 h (aceptada 1–72 h), publicación recomendada cada 6 h e
   inmediata ante cambios; contingencia técnica 72 h (0–168 h, `CommercialEntitlements:ContingencyHours`);
   tolerancia de reloj 5 min sobre la emisión. Vencida la contingencia: alcance de Restricted. La
   suspensión expresa nunca se suaviza. Proyección ausente: ningún derecho comercial. La gracia por impago
   es de Platform (publica `active`).
10. **RBAC:** asignaciones conservadas; nuevas concesiones fuera del techo rechazadas (`rejected`,
    `commercial_capability_unavailable`), revocar siempre permitido; recuperar la capacidad no concede
    permisos nuevos. El Admin del tenant queda bajo el techo.
11. **Caché:** una lectura de versión por petición (alcance `entitlements:{tenant}` del almacén SEC-06);
    invalidación en dos fases (Begin antes del commit, Complete después): si Complete falla, la marca
    persiste y los lectores usan PostgreSQL; si el almacén falla al leer, también. TTL de 60 s solo como
    cota adicional; la vigencia se evalúa con el reloj en cada lectura.

## Consecuencias

- Standalone conserva el comportamiento anterior (sin lecturas ni restricciones).
- Los procesos internos (worker, cadenas de casos de uso) no atraviesan la frontera HTTP y nunca se
  restringen comercialmente.
- F4-A (límites cuantitativos) decidido en [ADR-056](ADR-056-commercial-quantitative-limits.md); F4-B
  (aprovisionamiento) en [ADR-057](ADR-057-automated-tenant-provisioning.md); F5 (facturación y cobros) sigue sin autorizar.

## Referencias

- [Seguridad § Cumplimiento comercial](../architecture/security.md#cumplimiento-comercial-por-tenant-zh-platform-f3)
- [Contratos § Derechos comerciales](../architecture/contracts.md#derechos-comerciales--apiintegrationv1tenantstenantidentitlements-zh-platform-f3)
- [Arquitectura § Catálogo funcional](../architecture/architecture.md#catálogo-funcional-y-capacidades-zh-platform-f1)
