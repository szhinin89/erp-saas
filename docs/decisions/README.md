# Decisiones arquitectónicas vigentes

Cada ADR conserva una decisión y su justificación; el comportamiento se define en su SSOT.
Gates/cierres: [STATUS](../../STATUS.md). Futuro: [ROADMAP](../ROADMAP.md).

## Arquitectura base y gobernanza

| ADR | Responsabilidad |
|---|---|
| [ADR-001](ADR-001-modular-monolith.md) | ADR-001: Modular monolith |
| [ADR-002](ADR-002-no-erp-shared.md) | ADR-002: No ERP.Shared |
| [ADR-004](ADR-004-clean-architecture-enforcement.md) | ADR-004: Clean Architecture enforcement |
| [ADR-006](ADR-006-multi-agent-governance.md) | ADR-006: Multi-agent governance (Cursor + Claude) |
| [ADR-009](ADR-009-ai-layer-separation.md) | ADR-009: AI Layer Separation |
| [ADR-012](ADR-012-ai-read-model-strategy.md) | ADR-012: AI Read Model Strategy |
| [ADR-013](ADR-013-cqrs-mediatr.md) | ADR-013: CQRS con MediatR y FluentValidation |
| [ADR-027](ADR-027-error-handling-architecture.md) | ADR-027 — Arquitectura unificada de errores |
| [ADR-046](ADR-046-historical-handler-size-debt.md) | ADR-046 — Excepción temporal para deuda histórica de tamaño de handlers C-03 |

## Seguridad, identidad y aislamiento

| ADR | Responsabilidad |
|---|---|
| [ADR-005](ADR-005-multi-tenant-query-filters.md) | ADR-005: Multi-tenant query filters |
| [ADR-014](ADR-014-refresh-token-rotation.md) | ADR-014: Refresh token rotation enterprise |
| [ADR-048](ADR-048-company-suspension-automatic-processes.md) | ADR-048 — Empresa suspendida o deshabilitada: procesos automáticos y sesiones |

## Persistencia, eventos e infraestructura

| ADR | Responsabilidad |
|---|---|
| [ADR-007](ADR-007-domain-events-foundation.md) | ADR-007: Domain Events Foundation |
| [ADR-008](ADR-008-outbox-pattern-foundation.md) | ADR-008: Outbox Pattern Foundation |
| [ADR-010](ADR-010-event-versioning.md) | ADR-010: Event Versioning Strategy |
| [ADR-011](ADR-011-outbox-retention-strategy.md) | ADR-011: Outbox Retention Strategy |
| [ADR-015](ADR-015-postgresql-strategy.md) | ADR-015: PostgreSQL como única base relacional |
| [ADR-019](ADR-019-document-sequence-infrastructure.md) | ADR-019: Infraestructura centralizada de secuencias documentales |
| [ADR-020](ADR-020-entity-tracking-infrastructure.md) | ADR-020: Infraestructura de seguimiento de entidades (EF Core Change Tracking) |
| [ADR-022](ADR-022-audit-infrastructure-entity-vs-process.md) | ADR-022: Infraestructura de Auditoría por Dominio — Entity Audit (FROZEN) + Process Audit (futuro) |
| [ADR-039](ADR-039-communications-architecture.md) | ADR-039 — Communications como capacidad transversal |
| [ADR-043](ADR-043-background-processing-ssot.md) | ADR-043 — Orquestación recurrente única |

## Frontend y experiencia de usuario

| ADR | Responsabilidad |
|---|---|
| [ADR-003](ADR-003-pages-wrapper-only.md) | ADR-003: Pages wrapper only (frontend) |
| [ADR-016](ADR-016-frontend-modularization.md) | ADR-016: Frontend modular por dominio |
| [ADR-018](ADR-018-message-infrastructure.md) | ADR-018: Infraestructura centralizada de mensajes visuales |
| [ADR-047](ADR-047-historical-tsx-size-debt.md) | ADR-047 — Excepción temporal para deuda histórica de tamaño TSX (PR-7) |
| [ADR-051](ADR-051-spa-v1.1-architecture.md) | ADR-051 — SPA V1.1: ACCEPTED / APROBADO; Spa planificado, no implementado, sin fases autorizadas |

## Fiscal, SRI, contabilidad y precisión

| ADR | Responsabilidad |
|---|---|
| [ADR-023](ADR-023-electronic-documents-v1-closure.md) | ADR-023: ElectronicDocuments v1.0 — Cierre de Módulo (FROZEN core, mantenimiento) |
| [ADR-024](ADR-024-electronic-document-diagnostic-infrastructure.md) | ADR-024: Infraestructura de Diagnóstico SRI reutilizable (extensión controlada de ADR-023) |
| [ADR-025](ADR-025-ride-design-freeze.md) | ADR-025: RIDE — decisión de presentación fiscal |
| [ADR-026](ADR-026-accounting-core.md) | ADR-026 — Accounting Core Architecture |
| [ADR-031](ADR-031-credit-note-v1-activation.md) | ADR-031: Activación de Nota de Crédito V1.1.0 (extensión controlada de ADR-023) |
| [ADR-032](ADR-032-tax-line-ssot-ice-irbpnr.md) | ADR-032: ICE e IRBPNR como impuestos de línea — SSOT en `*DetailTax` (decisión arquitectónica) |
| [ADR-034](ADR-034-temporal-contract-single-source.md) | ADR-034 — Contrato temporal único: fecha de negocio vs. instante UTC |
| [ADR-036](ADR-036-retention-electronic-document-cancellation.md) | ADR-036 — Ciclo fiscal y anulación de retenciones |
| [ADR-037](ADR-037-sri-global-catalog-governance.md) | ADR-037 — Gobernanza de catálogos globales SRI |
| [ADR-038](ADR-038-sri-electronic-compliance-architecture.md) | ADR-038 — Arquitectura de cumplimiento electrónico SRI |
| [ADR-042](ADR-042-sri-seed-boolean-flags-persistence.md) | ADR-042 — Flags booleanos de catálogos SRI: el seed persiste el valor declarado |
| [ADR-045](ADR-045-accounting-operational-continuity.md) | ADR-045 — Consolidación de la arquitectura de Accounting |
| [ADR-053](ADR-053-sales-fiscal-calculation-engine.md) | ADR-053 — Cálculo fiscal de documentos de venta (criterio Eh, motor único `SriTaxCalculator`): ACCEPTED — CIERRE TÉCNICO CONDICIONADO (2026-12-07; arquitectura aprobada el 2026-11-29); etapas 1–9 aprobadas técnicamente y publicadas (`f18069277`, `892da328d`); confirmación tributaria de D3 y supuestos de ADR-054 §3 obligatorios antes de producción, estado en [STATUS](../../STATUS.md) |
| [ADR-054](ADR-054-purchase-non-recoverable-taxes-inventory-cost.md) | ADR-054 — Impuestos no recuperables de compra (ICE/IRBPNR) en el costo inventariable y base imponible fiscal del IVA: ACCEPTED / APROBADO (2026-12-06); implementado; estado de publicación, aceptación y CI en [STATUS](../../STATUS.md) |

## Operación empresarial y módulos funcionales

| ADR | Responsabilidad |
|---|---|
| [ADR-017](ADR-017-business-partner-scope.md) | ADR-017: BusinessPartner como entidad subscriber-scoped |
| [ADR-021](ADR-021-pricing-engine-ssot.md) | ADR-021: Motor de Pricing v2 — Item.BaseSalePrice como SSOT + reglas de ajuste |
| [ADR-028](ADR-028-purchase-reception-to-purchase-flow-freeze.md) | ADR-028 — Separación XML, recepción y compra |
| [ADR-033](ADR-033-payment-term-ssot-and-document-schedules.md) | ADR-033: PaymentTerm como SSOT operativo + defaults por empresa/rol + cronograma final por documento |
| [ADR-035](ADR-035-supplier-payment-unapplied-advance.md) | ADR-035 — Remanente no aplicado de SupplierPayment como anticipo (SupplierCredit) |
| [ADR-040](ADR-040-item-company-scope-inventory-nature.md) | ADR-040 — Item por empresa y naturaleza operativa |
| [ADR-041](ADR-041-negative-sale-inventory-cost-obligations.md) | ADR-041 — Costo desconocido, provisional y obligaciones de venta |
| [ADR-044](ADR-044-purchase-cancellation-and-global-sri-policy.md) | ADR-044 — Anulación de compra y política fiscal global |
| [ADR-049](ADR-049-sales-order-v1-architecture.md) | ADR-049 — Orden de Pedido de Venta V1 (Gestión de Ventas): diseño aprobado; versión actual (F1 + F1-B) CLOSED con CI #1257 y #1259 SUCCESS, SSOT [sales-orders.md](../architecture/sales-orders.md); F2–F8 en la siguiente versión (ver [STATUS](../../STATUS.md)) |
| [ADR-050](ADR-050-employees-v1-architecture.md) | ADR-050 — Empleados V1 (módulo técnico independiente): arquitectura aprobada; implementada (Empleados V1 CLOSED, ver [STATUS](../../STATUS.md)) |
| [ADR-052](ADR-052-customer-advances-v1-architecture.md) | ADR-052 — Anticipos de Clientes V1: ACCEPTED / APROBADO (2026-11-26); implementado y CLOSED (CA-F1–CA-F6, 2026-11-27); comportamiento en [Anticipos](../architecture/customer-advances.md), estado en [STATUS](../../STATUS.md) |

## Independencia ERP e integración Platform

| ADR | Responsabilidad |
|---|---|
| [ADR-ERP-001](ADR-ERP-001-core-independence.md) | ADR-ERP-001 — ERP Core Independence; addendum F0 (2026-12-11) |
| [ADR-ERP-002](ADR-ERP-002-platform-separation.md) | ADR-ERP-002 — Platform Separation (frontera de integración); addendum F0 (2026-12-11) |
| [ADR-055](ADR-055-commercial-entitlements-local-enforcement.md) | ADR-055 — Cumplimiento comercial local de derechos publicados por ZH Platform (ZH-PLATFORM-F3, decisiones A–E): ACEPTADO (2026-12-12); publicado en `main` (`b80963745`, `37aabf580`, `6d097f57b`), CI #1311 SUCCESS; estado en [STATUS](../../STATUS.md) |
| [ADR-056](ADR-056-commercial-quantitative-limits.md) | ADR-056 — Límites comerciales cuantitativos por tenant (ZH-PLATFORM-F4-A): ACEPTADO (2026-12-12); implementado; estado de publicación, aceptación y CI en [STATUS](../../STATUS.md) |
| [ADR-057](ADR-057-automated-tenant-provisioning.md) | ADR-057 — Aprovisionamiento automatizado de clientes ManagedSaaS (ZH-PLATFORM-F4-B): ACEPTADO (2026-12-12); implementado; estado de publicación, aceptación y CI en [STATUS](../../STATUS.md) |
| [ADR-058](ADR-058-financial-integration-security-boundary.md) | ADR-058 — Frontera de seguridad financiera de la integración (ZH-PLATFORM-F5-A), identidad operativa de servicio (F5-B1), facturación integrada (F5-B2) y cobros integrados (F5-C): ACEPTADO (2026-12-13); implementado y versionado en `18383da5e`; verificaciones, auditoría y CI pendientes; F5 no completada y F6 pendiente, estado en [STATUS](../../STATUS.md) |

ZH Platform V1: decisiones aprobadas por el propietario; estado de implementación y autorizaciones por alcance en [STATUS](../../STATUS.md) —
[D01–D20](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md) y
[F0-D01–F0-D09 + ERP FIRST](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md).

## Diseños con consumidores

Los siguientes conservan decisiones referenciadas y no sustituyen las SSOT:

- [DOCUMENT-SEQUENCES-DESIGN-02.md](DOCUMENT-SEQUENCES-DESIGN-02.md).
- [RETENTIONS-MODULE-DESIGN-01.md](RETENTIONS-MODULE-DESIGN-01.md).
- [EXPENSE-SUPPLIER-SUBCATEGORIES-DESIGN-01.md](EXPENSE-SUPPLIER-SUBCATEGORIES-DESIGN-01.md) (decisiones aplicables; comportamiento implementado en [Gastos](../architecture/expenses.md)).
- [PEDIDOS-VENTA-V1-FUNCTIONAL-SPEC-01.md](PEDIDOS-VENTA-V1-FUNCTIONAL-SPEC-01.md) (diseño funcional de ADR-049, implementado solo en F1 y F1-B; no es SSOT: ver [sales-orders.md](../architecture/sales-orders.md)).
- [EMPLOYEES-V1-CONTRACT-SPEC-01.md](EMPLOYEES-V1-CONTRACT-SPEC-01.md) (especificación contractual de ADR-050, implementada; no es SSOT: ver [employees.md](../architecture/employees.md)).
- [RETENTIONS-SRI-AUTHORIZATION-WIRING-DESIGN-04B.md](RETENTIONS-SRI-AUTHORIZATION-WIRING-DESIGN-04B.md).
- [CUSTOMER-ADVANCES-V1-DESIGN-01.md](CUSTOMER-ADVANCES-V1-DESIGN-01.md) (diseño de ADR-052, con decisiones funcionales aprobadas; capacidad CLOSED; no es SSOT: [Anticipos](../architecture/customer-advances.md); [referencias de aceptación](../agent/CUSTOMER-ADVANCES-V1-IMPLEMENTATION-PLAN-01.md)).

## SPA V1.1 — Módulo de Gestión de Spa y Tratamientos Estéticos: planificado, no implementado

**Consolidación de planificación existente; no SSOT implementada. Ninguna fase de Spa está autorizada** (Empleados V1, su dependencia, está implementado y CLOSED, sin integración con Spa). El contrato concentra el comportamiento; el ADR explica arquitectura y el plan ordena dependencias. SPA-DEC-115/116 recuperadas y APROBADAS históricamente; O-23 CERRADA en inclusión funcional general. Detalles técnicos/legales y fichas O-24/V-01 siguen pendientes, sin autorización de implementar.

| Documento | Responsabilidad | Estado |
|---|---|---|
| [Contrato funcional](SPA-V1.1-CONTRACT-SPEC-01.md) | Planificación histórica, reglas, pantallas, datos, integraciones, estados y aceptación | Alcance funcional APROBADO; consolidación sin aprobación técnica integral ni autorización de implementación |
| Arquitectura de referencia y condiciones | ADR-051, indexado en Frontend y experiencia de usuario | ACCEPTED / APROBADO (2026-11-19); no implementada |
| [Plan de implementación](SPA-V1.1-IMPLEMENTATION-PLAN-01.md) | Fases, dependencias, pruebas y cierre | Documentado; ninguna fase autorizada |
| [Registro de decisiones](SPA-V1.1-APPROVED-DECISIONS-01.md) | SPA-DEC-115/116 históricas recuperadas, O-25/O-15 literales, Empleados aplicable y DIR-SSOT-01 | Evidencia de alcance limitado; no aprobación global |

Los seis antecedentes previos (RECOVERY-01, OPERATIONS-SPEC-DRAFT-01, CARE-PRIVACY-SPEC-DRAFT-01, SECURITY-COMPLIANCE-DRAFT-01, matriz de consolidación y normalización) se retiraron tras consolidar su contenido en estos cuatro documentos; sus versiones previas están en el historial Git.
