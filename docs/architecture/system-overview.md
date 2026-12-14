# Arquitectura

Mapa descriptivo del producto: monolito modular con Clean Architecture y CQRS (MediatR).
Autoridad estructural: [architecture.md](architecture.md); este mapa no crea normativa paralela.

ERP FIRST: ERP ZH V1 independiente en Standalone, con integración opcional con Platform.
Estado oficial y fases F0–F6: [STATUS](../../STATUS.md). Alcance congelado: [ERP_CORE_FREEZE](../../ERP_CORE_FREEZE.md).
Capacidades: [FEATURES](../../FEATURES.md). Fuentes especializadas: [persistencia](../database/database.md),
[desarrollo](../development/development.md), [seguridad](../security/security.md) e [índice canónico](README.md).

## Capas

[Arquitectura estructural](architecture.md#ámbito-real-del-monorepo) y [capas backend](backend.md#capas-dependencias-solo-hacia-abajo).

## Jerarquía multiempresa

Tenant agrupa empresas; Company opera el ERP. Branch identifica la sucursal conforme al contrato [Branch Ownership](architecture.md#branch-ownership-rule-obligatoria). Terminología vigente: Tenant / TenantId / tenant_id; [naming](naming.md).

## Capas IAM vs ERP runtime

IAM gestiona identidad y acceso; ERP ejecuta los procesos operativos. Contratos: [security.md](../security/security.md).

### Ownership matrix

Propiedad de datos: [Canonical Model Map](architecture.md#canonical-model-map) y [Branch Ownership](architecture.md#branch-ownership-rule-obligatoria).

## Scopes

Declaración de scope: [Canonical Model Map](architecture.md#canonical-model-map). Aislamiento: [security.md](../security/security.md).

### Tenant (`tenant_id`)

Contexto de tenant: [security.md](../security/security.md).

### ERP operativo (`company_id`)

Contexto de empresa: [security.md](../security/security.md). PostgreSQL RLS no implementado: [DATABASE](../database/database.md#rls).

### IAM

Identidad y permisos: [security.md](../security/security.md).

## Multiempresa — aislamiento

Fuente normativa de aislamiento tenant/company/branch: [security.md](../security/security.md). Persistencia: [DATABASE](../database/database.md).

### Cambio de contexto

Sesión y contexto operativo: [security.md](../security/security.md).

### Background jobs

Contexto y ejecución: [Backend — Background Processing](backend.md#background-processing) y [seguridad](../security/security.md).

## Bounded contexts

Catálogo de módulos y capacidades: [FEATURES](../../FEATURES.md), con enlaces a las SSOT. Frontera ERP FIRST: [arquitectura](architecture.md#frontera-erp--platform-bloqueante--ver-adr-erp-002). Integración vigente: [security.md](../security/security.md); estado oficial: [STATUS](../../STATUS.md).

## Pipeline MediatR

CQRS y pipeline: [backend.md](backend.md#cqrs-y-validación-application). Registro y orden ejecutable de behaviors: [DependencyInjection.cs](../../backend/src/ERP.Application/DependencyInjection.cs).

## Servicios core

Contratos backend y de contexto: [backend.md](backend.md) y [security.md](../security/security.md).

## CQRS

Commands, queries y validación: [backend.md](backend.md#cqrs-y-validación-application). Registro ejecutable: [DependencyInjection.cs](../../backend/src/ERP.Application/DependencyInjection.cs).

## API (rutas reales)

Inventario completo: OpenAPI de la API mediante Swagger en `/swagger` ([stack oficial](../development/development.md#stack-oficial)), derivado de los [controllers](../../backend/src/ERP.API/Controllers/). Versionado y excepciones: [arquitectura](architecture.md#api-versionada-apiv1). Integración: [security.md](../security/security.md).

## Frontend

Arquitectura, shell y navegación: [frontend.md](../frontend/frontend.md). Capacidades: [FEATURES](../../FEATURES.md).

### App Launcher

Contrato de navegación y App Launcher:
[Frontend — Menú principal (ZHAppLauncher)](../frontend/frontend.md#menú-principal-zhapplauncher).

---

## Caching

Registro: [DependencyInjection.cs](../../backend/src/ERP.Application/DependencyInjection.cs). Configuración de cache: [DEVELOPMENT](../development/development.md#stack-oficial).
