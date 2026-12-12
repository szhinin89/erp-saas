# ADR-ERP-001 — ERP Core Independence

**Status:** Accepted  
**Date:** 2026-06-06  
**Author:** Sebastian Zhinin  
**Context:** FASE 5 — ERP Core Purification

---

## Contexto

El sistema ERP comenzó con conceptos de SaaS mezclados en el núcleo: `CommercialPlan`, `SubscriberSubscription`, `PlatformFeature`, `SaasBilling`, `PlatformOperator`, `BillingAdmin`. Esta mezcla impedía usar el ERP en modo on-premise, white-label o single-tenant sin arrastrar una plataforma comercial completa.

---

## Decisión

**El ERP es el producto. La plataforma SaaS será un bounded context separado e independiente.**

### Reglas permanentes

| Regla | Descripción |
|-------|-------------|
| **ERP nunca conoce Platform** | `ERP.*` no puede importar nada de `ZH.Platform.*` |
| **Platform puede conocer ERP** | `ZH.Platform → ERP` es la única dirección permitida |
| **Tenant ≠ Suscripción** | `Tenant` es una unidad organizacional del ERP, no un contrato comercial |
| **Sin límites en ERP** | El ERP funciona sin restricciones; los límites son responsabilidad de Platform |

### Qué se eliminó en FASE 5

- `SaasBilling` de `Permissions.cs`
- `IsPlatformAdmin` de `ISessionContext` e `IOperationalContext`
- `IsPlatformOnlyFeature` de `AppFeature` (entidad + DB column `is_platform_only_feature`)
- `PlatformFeatureId` de `UiNavItem` (entidad + DB column)
- `PlatformAuthorizationRoles` (roles `PlatformOperator`, `BillingAdmin`, `Support`, `Auditor`)
- Métodos stub de plataforma de `IAccessRepository` (`GetPlatformOperatorByEmailAsync`, etc.)
- Constantes `TypePlatform` / `TypePlatformOperator` de `RefreshToken`
- Constantes `KindPlatform` / `KindPlatformOperator` de `PasswordResetToken`
- `RefreshUserType.Platform` / `IsPlatformRefreshUserType()`
- Nombre de servicio `ERP.SaaS` → `ERP`
- Rate limiter `per-subscriber` → `per-tenant`

### Punto de extensión para capacidades futuras

```csharp
// ERP.Application.Common
public interface ITenantCapabilities
{
    bool CanCreateUser(Guid tenantId);
    bool CanCreateCompany(Guid tenantId);
    bool CanUseFeature(Guid tenantId, string featureCode);
}

// Implementación ERP pure (sin restricciones)
public sealed class UnlimitedTenantCapabilities : ITenantCapabilities
{
    public bool CanCreateUser(Guid tenantId) => true;
    public bool CanCreateCompany(Guid tenantId) => true;
    public bool CanUseFeature(Guid tenantId, string featureCode) => true;
}
```

`ZH.Platform` puede registrar su propia implementación de `ITenantCapabilities` vía override de DI para imponer límites de plan sin modificar el dominio ERP.

---

## Arquitectura objetivo

```
ERP (este repositorio)
├── ERP.Domain          ← sin conceptos SaaS
├── ERP.Application     ← ITenantCapabilities (extensión)
├── ERP.Infrastructure
├── ERP.API
└── ERP.Web

FUTURO (repositorio separado)
ZH.Platform
├── Platform.Domain
├── Platform.Application
├── Platform.Infrastructure
├── Platform.API
└── Platform.AdminPortal
```

---

## Consecuencias

### Positivas
- ERP puede ejecutarse **on-premise**, **Docker**, **cloud privado** o **single-tenant** sin depender de infraestructura SaaS.
- El dominio principal puede crecer (Inventario, Ventas, Compras, Contabilidad, RRHH, CRM) sin reintroducir lógica comercial.
- White Label: un operador puede reselling ERP con su propia capa Platform sin alterar el ERP.
- El esquema de BD es operativo puro: sin `subscriptions`, `billing_cycles`, `tenant_quotas`.

### Restricciones
- Toda monetización, gestión de planes y límites de tenants **vive fuera del ERP**.
- Cambios en `Tenant` que agreguen campos SaaS (`PlanCode`, `TrialEndsAt`, etc.) requieren **Architecture Review** y son bloqueantes en PR.

---

## Invariantes que no deben romperse

1. `Tenant` solo tiene: `Id`, `Name`, `Slug`, `IsActive`, `PreferredLanguage`.
2. `IExternalEntitlementService` es el único punto de entrada para restricciones de capacidad (ZH-PLATFORM-F3; la referencia histórica `ITenantCapabilities` nunca existió en el código).
3. Ningún namespace `ERP.*` puede importar `ZH.Platform.*` o equivalentes.
4. `IAccessRepository` no tiene métodos `Platform*` ni `PlatformOperator*`.
5. Los únicos tipos de token válidos son `Identity` y `Legacy` (backward compat).

---

## Addendum — Conciliación F0 con ZH Platform V1 (2026-12-11)

Concilia este ADR con las decisiones D01–D20, F0-D01–F0-D09 y el principio **ERP FIRST**,
aprobados por el propietario: [registro D01–D20](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md)
y [contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md). Las secciones
anteriores se conservan como decisión a su fecha; donde difieren, prevalece este addendum. No autoriza
implementación.

**Se ratifican:** el ERP es el producto; `ERP.*` nunca referencia Platform; `Tenant` ≠ suscripción;
invariantes 1, 3, 4 y 5; el ERP no modela ni calcula planes, precios, complementos, suscripciones ni
renovaciones (D15, F0-D02).

| Regla anterior | Precisión aprobada | Fuente |
|---|---|---|
| «Sin límites en ERP»; «límites de tenants viven fuera del ERP» | Platform determina capacidades y límites comerciales. En la modalidad SaaS administrada, el ERP conserva la proyección técnica local publicada por Platform, cuenta la utilización real y aplica el control en backend. En la modalidad independiente no hay restricciones ni dependencia de Platform. | D05, D08, D15, F0-D01, F0-D02, F0-D05, F0-D06 |
| `ZH.Platform` registra su implementación de `ITenantCapabilities` por override de DI | Incompatible con aplicaciones y procesos independientes sin referencias cruzadas: Platform no registra código en el ERP. La proyección llega por `/api/integration/v{n}/*` y el ERP la aplica localmente, sin consultas ERP → Platform. | D01, F0-D01, F0-D02 |

La proyección técnica local es la extensión formalizada que exige el contrato F0 (§5.1): no constituye
entidad comercial de Platform. Su formato, almacenamiento y esquema requieren autorización de F3; los
cambios en `Tenant` siguen sujetos a Architecture Review.

**Hecho verificado en `820285c79`:** `ITenantCapabilities` y `UnlimitedTenantCapabilities` no existen en
`backend/src`; las referencias de este ADR apuntan a archivos inexistentes. El puerto existente es
`IExternalEntitlementService` (`NoOpExternalEntitlementService`, permisivo), cuya documentación prevé una
consulta externa sin almacenamiento local, incompatible con F0-D02 si se implementara literalmente.

**Resuelto por F3 (2026-12-12, [ADR-055](ADR-055-commercial-entitlements-local-enforcement.md)):** el mecanismo
canónico único es `IExternalEntitlementService`, con contrato nuevo (snapshot de derechos efectivos): en
Standalone no restringe nada (`StandaloneEntitlementService`, sustituye al adaptador permisivo); en
ManagedSaaS lee la proyección técnica local publicada por Platform (`LocalProjectionEntitlementService`), sin
consultas ERP → Platform. No hay un segundo sistema paralelo.

---

## Referencias

- [FASE 4 — SubscriberId→TenantId consolidation](../../STATUS.md)
- [IExternalEntitlementService](../../backend/src/ERP.Application/Modules/Integration/IExternalEntitlementService.cs) (sustituye a las referencias históricas `ITenantCapabilities`/`UnlimitedTenantCapabilities`, inexistentes)
- [Tenant entity](../../backend/src/ERP.Domain/Modules/Tenants/Entities/Tenant.cs)
