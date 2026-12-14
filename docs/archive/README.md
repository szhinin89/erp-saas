# docs/archive — Documentos históricos

Este directorio contiene documentos históricos, no normativos ni ejecutables. La
[jerarquía documental](../../CLAUDE.md#jerarquía-documental) rige su lectura; los contratos
vigentes se consultan en el [índice canónico](../architecture/README.md) y el estado en
[STATUS](../../STATUS.md).

Snapshots congelados, releases pasadas, auditorías ya ejecutadas y planes de ejecución completados. **No debe usarse para** implementar funcionalidades, tomar decisiones arquitectónicas, definir comportamiento, reglas de negocio, contratos, seguridad ni el modelo multiempresa. Solo tiene valor de registro/bitácora.

## Estructura

| Carpeta | Contenido |
|---|---|
| [`architecture/`](./architecture/) | Registros históricos de arquitectura |
| [`frontend/`](./frontend/) | Gobernanza y mantenibilidad históricas de frontend |
| [`audits/`](./audits/) | Auditorías puntuales de un módulo o del sistema, ya cerradas |
| [`plans/`](./plans/) | Planes de implementación por fases de una feature ya entregada |
| [`designs/`](./designs/) | Documentos de diseño de una feature específica, ya implementada |
| [`operations/`](./operations/) | Runbooks de procedimientos retirados (comandos de backfill eliminados) y el checklist del piloto Sumak al 2026-08-08 — retirados en ERP-CONFIG-CLEANUP (2026-10-17) |
| [`masterdata/`](./masterdata/README.md) | Planificación, evaluación frontend y auditoría históricas de la migración BusinessPartner; sin autoridad normativa |
| [`security/`](./security/multi-tenant-hardening.md) | Endurecimiento de seguridad histórico; sin autoridad normativa ni autorización de ejecución |
| [`event-catalog/`](./event-catalog/core-events-historical.md) | Catálogo original de eventos y propuestas; histórico, no normativo ni ejecutable |
| [`platform/`](./platform/README.md) | Cinco diseños históricos de Platform, superados por las decisiones aprobadas en diciembre de 2026; no normativos ni ejecutables |
| [`historical-decisions/`](./historical-decisions/) | Registros históricos de decisiones, aislamiento, identidad y flujos empresariales; no sustituyen ADR ni contratos vigentes |
| [`sri/`](./sri/) | Diseño histórico de catálogos SRI y corrección histórica de la tabla de sustento tributario; fuentes actuales en el [índice SRI](../sri/README.md) |

## Documentos históricos por familia

### Arquitectura y gobernanza frontend

- [RELEASE-ARCHITECTURE-v1.0.md](./architecture/release-architecture-v1.0.md): registro de la baseline arquitectónica.
- [RELEASE-FRONTEND-GOVERNANCE-v1.0.md](./frontend/release-frontend-governance-v1.0.md): registro de gobernanza frontend.
- [FRONTEND_MAINTAINABILITY.md](./frontend/frontend-maintainability.md): mantenibilidad y deuda histórica de tamaño de archivos.

### Modelo comercial y alcance SaaS

- [ADR-008-saas-commercial-model.md](./platform/ADR-008-saas-commercial-model.md): decisión histórica sustituida sobre planes y capacidades; no es el ADR-008 vigente del índice de decisiones.
- [SAAS-COMMERCIAL.md](./platform/saas-commercial.md): diseño histórico comercial de planes y facturación.
- [SUBSCRIBER-SCOPE-SEALED.md](./platform/subscriber-scope-sealed.md): registro histórico de alcance y congelamiento del modelo de suscriptor.

### BusinessPartner y retirada de elementos legacy

- [BUSINESSPARTNER-READINESS.md](./masterdata/business-partner-readiness.md): registro histórico de preparación de BusinessPartner.
- [BUSINESS_PARTNER_REWRITE_EXECUTION_PLAN.md](./masterdata/business-partner-rewrite-execution-plan.md): plan histórico de reescritura de BusinessPartner.
- [LEGACY-DROP-READINESS.md](./audits/legacy-drop-readiness.md): informe histórico de preparación para retirar tablas; no autoriza operaciones sobre datos.
- [AUDIT-LEGACY-SWEEP.md](./audits/audit-legacy-sweep.md): auditoría y barrido históricos de elementos legacy.

### Planes cerrados

- [ds-massive-cleanup-plan.md](plans/ds-massive-cleanup-plan.md): plan de limpieza del Design System con cierre fechado del 2026-08-17; decisiones futuras conservadas en su alcance original.
- [customer-advances-implementation-plan.md](plans/customer-advances-implementation-plan.md): plan y referencias de aceptación de Anticipos de clientes (CUSTOMER-ADVANCES-V1-IMPLEMENTATION-PLAN-01), capacidad CLOSED; comportamiento en la [SSOT](../functional/customer-advances.md).
- [employees-implementation-plan.md](plans/employees-implementation-plan.md): plan, evidencias y referencias de aceptación de Empleados V1 (EMPLOYEES-V1-IMPLEMENTATION-PLAN-01), CLOSED; comportamiento en la [SSOT](../functional/employees.md).
- [sales-orders-implementation-plan.md](plans/sales-orders-implementation-plan.md): plan y referencias de aceptación de Pedidos de venta (PEDIDOS-VENTA-V1-IMPLEMENTATION-PLAN-01); versión actual CLOSED y fases posteriores sin autorización, con alcance futuro en el [ROADMAP](../roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1); comportamiento en la [SSOT](../functional/sales-orders.md).

### Auditorías cerradas

- [uiux-row-actions-audit.md](audits/uiux-row-actions-audit.md): auditoría de acciones de fila en listados (UIUX-GLOBAL-ACTIONS-AUDIT-01) y su seguimiento.
- [frontend-ci-debt-baseline-2026-08-04.md](audits/frontend-ci-debt-baseline-2026-08-04.md): línea base de CI frontend y estabilización de Playwright (GLOBAL_DEBT_REMEDIATION_05).

## Contenido no reescrito

El contenido de estos documentos **no se actualiza retroactivamente** — son un registro de lo que era cierto en el momento en que se escribieron (auditoría, diseño o plan de una fase ya cerrada). Pueden contener referencias a rutas o nombres que cambiaron después (p. ej. `AI-RULES/`, `docs/adr/`, `docs/STATUS.md` previos a la reorganización SSOT de los bloques 16A-16C) — eso es esperado y no se considera un enlace roto a corregir, salvo que impida entender el documento.
