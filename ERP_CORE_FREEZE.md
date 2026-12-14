# ERP CORE FREEZE — Acta de congelamiento arquitectónico

> **Estado: ERP CORE FROZEN — GOVERNANCE LOCK ACTIVE**
> Este documento certifica el cierre arquitectónico del ERP Core como producto independiente. Es vinculante para agentes IA, desarrolladores y revisores de PR — referenciado desde [CLAUDE.md](CLAUDE.md) (Nivel 1).

---

## Fecha del freeze

**2026-06-08** — commit base `da76ff9e` (rama `feat/platform-kernel-refactor`), validado en FASE 9 (ERP Core Freeze) y FASE 10 (Freeze Enforcement).

---

## Evidencia al momento del freeze (2026-06-08)

Los recuentos, carpetas y módulos de esta acta describen esa fecha, no el inventario
actual ni una nueva ejecución. Estado actual: [STATUS](STATUS.md); capacidades:
[FEATURES](FEATURES.md); reglas vigentes: [Arquitectura](docs/architecture/architecture.md).

- **Clean Architecture intacta**: dependencias unidireccionales `API → Application/Infrastructure → Domain`. `ERP.Domain` sin `ProjectReference` externas. `ERP.Application` sin dependencia de `ERP.Infrastructure`. `ERP.Infrastructure` sin lógica de negocio. `ERP.API` solo expone HTTP/DTOs.
- **CQRS (MediatR)** vigente: pipeline `ValidationBehavior → CompanyScopeBehavior → CachingBehavior`; comandos/queries en `Modules/{Module}/UseCases/`.
- **Multi-tenant operativo**: `Tenant`/`tenant_id`, `ICurrentTenant`/`CurrentTenantService`, query filters fail-closed (`EnterpriseQueryFilterConfigurator` sobre `ITenantScopedEntity`/`ICompanyOperationalEntity`), `TenantIsolationInvariantTests` en verde.
- **Build**: 0 errores / 0 warnings. **Tests**: 111/111 (Domain 54, Application 14, Infrastructure 4, API 11, Architecture 28).
- **Cero referencias activas** a `Billing`, `Subscription`, `Marketplace`, `PlatformOperator`, `CommercialPlan`, `Entitlements`, `SaaS Panel` — verificado por búsqueda exhaustiva en código fuente (cero clases, servicios, repositorios o rutas).

---

## Alcance congelado vigente

ERP FIRST: ERP ZH V1 opera de forma independiente en modalidad Standalone. Su desarrollo funcional
está terminado y congelado; la preparación de producción permanece separada de la aceptación funcional.
Capacidades implementadas en [FEATURES](FEATURES.md); estado y aceptaciones en [STATUS](STATUS.md).
Los módulos comerciales de Platform no pertenecen al ERP Core.

## Frontera de integración

La única frontera ERP ↔ Platform es `/api/integration/v1/*`, definida en
[Arquitectura](docs/architecture/architecture.md#reglas-de-arquitectura-que-no-se-rompen) y
[Contratos](docs/integration/contracts.md#integration-api--apiintegrationv1).
Clean Architecture, CQRS, aislamiento tenant/company, persistencia independiente y separación de
repositorios se mantienen conforme a [ADR-ERP-001](docs/decisions/ADR-ERP-001-core-independence.md)
y [ADR-ERP-002](docs/decisions/ADR-ERP-002-platform-separation.md).

## Reglas de evolución futura

Las ampliaciones requieren alcance y autorización propios; no reabren componentes CLOSED/FROZEN.
El modelo de proyección local y la independencia de Standalone están definidos en los addenda F0
de ADR-ERP-001/002 y las decisiones aprobadas F0; no existe `ITenantCapabilities` en el código.
Platform no registra código mediante DI dentro del ERP. Sus contratos no comparten DbContexts,
tablas, repositorios ni entidades de dominio.

## Cambios prohibidos (BLOQUEANTES)

- **ERP NEVER DEPENDS ON PLATFORM**: ningún proyecto `ERP.*` puede referenciar, importar o compilar contra código `Platform.*` / `ZH.Platform.*` (ni `ProjectReference`, ni `using`, ni DbContext, ni repositorios, ni entidades compartidas).
- **PLATFORM MAY CONSUME ERP APIs ONLY**: prohibido el acceso directo desde Platform a `ErpDbContext`, repositorios ERP, entidades de dominio ERP o query filters ERP. Toda integración pasa por `/api/integration/v1/*`.
- Reintroducir conceptos `Billing`, `Subscription`, `Marketplace`, `PlatformOperator`, `CommercialPlan`, `Entitlements` o `SaaS Panel` dentro de `ERP.*`.
- Compartir DbContexts, tablas o entidades de dominio entre ERP y Platform.
- Cambios en `Tenant` que agreguen campos comerciales (`PlanCode`, `TrialEndsAt`, etc.) sin Architecture Review — son bloqueantes en PR (ver [ADR-ERP-001](docs/decisions/ADR-ERP-001-core-independence.md)).

## Cambios permitidos

- Nuevos módulos ERP operativos `company_id`-scoped (ver "Reglas de evolución futura").
- Consumo de la frontera de integración y de la proyección técnica local según las decisiones F0 aprobadas, sin dependencia runtime de Platform en Standalone.
- Nuevas versiones/rutas de `/api/integration/v{n}/*`.
- Housekeeping documental (p. ej. reubicación de docs SaaS-futuras hacia `docs/future-platform/`).

---

## Referencia normativa vigente

La especificación de la frontera y sus restricciones se mantiene en
[Arquitectura](docs/architecture/architecture.md#reglas-de-arquitectura-que-no-se-rompen),
bajo la jerarquía de [CLAUDE.md](CLAUDE.md#jerarquía-documental).

---

## Certificado final

**"ERP CORE FROZEN — GOVERNANCE LOCK ACTIVE"**

No existen hallazgos críticos que impidan el freeze. El repositorio queda oficialmente cerrado para evolución independiente del ERP Core: cualquier futura plataforma SaaS deberá integrarse exclusivamente mediante `/api/integration/v1/*`.

## Addendum — API versionada y Platform.Contracts (2026-06-11)

Sin reabrir el freeze, se registran dos evoluciones consistentes con
ADR-ERP-002 y este acta:

- **API versionada**: las rutas de `ERP.API.Controllers` usan `api/v1/...`, con las
  excepciones `api/integration/v1/*` y `api/dev/*`.
  Detalle: [docs/architecture/architecture.md § API versionada](docs/architecture/architecture.md#api-versionada-apiv1).
- **`Platform.Contracts`** (`backend/src/Platform.Contracts/`): nuevo
  proyecto solo-contratos (interfaces, DTOs, marcador `IIntegrationEvent`,
  `IErpPublicApiClient`) para una futura Platform externa. Sin
  `ProjectReference` hacia/desde `ERP.*`, sin lógica de negocio — cumple
  "ERP NEVER DEPENDS ON PLATFORM" / "PLATFORM MAY CONSUME ERP APIs ONLY".
  Detalle: [backend/src/Platform.Contracts/README.md](backend/src/Platform.Contracts/README.md).

## Addendum — Formalización F0 ZH Platform (2026-12-11)

Sin reabrir el freeze, se registran las decisiones D01–D20, F0-D01–F0-D09 y **ERP FIRST**
aprobadas por el propietario
([registro](docs/platform/platform-v1-approved-decisions.md),
[contrato F0](docs/platform/erp-platform-integration-architecture-01.md)):

- Se mantienen las prohibiciones bloqueantes de esta acta y la exclusión de entidades
  comerciales (`Billing`, `Subscription`, `CommercialPlan`, `Entitlements`…) dentro de `ERP.*`.
- La proyección técnica local de autorizaciones publicada por Platform (D15, F0-D02) es una
  extensión formalizada, no una entidad comercial; requiere autorización de su fase (F3).
- La regla de evolución 2 y el cambio permitido «extensión de `ITenantCapabilities` por
  override de DI» quedan precisados en el
  [addendum de ADR-ERP-001](docs/decisions/ADR-ERP-001-core-independence.md#addendum--conciliación-f0-con-zh-platform-v1-2026-12-11):
  el tipo no existe en el código y Platform no registra código en el ERP.
- Esta acta no autoriza implícitamente modificaciones; cada fase F1–F6 requiere autorización expresa.

## Referencias

- [README.md](README.md) · [CLAUDE.md](CLAUDE.md) · [STATUS.md](STATUS.md) · [FEATURES.md](FEATURES.md) · [docs/architecture/system-overview.md](docs/architecture/system-overview.md)
- [ADR-ERP-001 — ERP Core Independence](docs/decisions/ADR-ERP-001-core-independence.md)
- [ADR-ERP-002 — Platform Separation](docs/decisions/ADR-ERP-002-platform-separation.md)
- [docs/architecture/architecture.md](docs/architecture/architecture.md)
