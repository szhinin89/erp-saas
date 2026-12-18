# docs/architecture — Fuente canónica de reglas de implementación

**Índice canónico** de arquitectura, contratos técnicos y referencias a las SSOT funcionales implementadas, bajo las reglas globales de `CLAUDE.md`.

La [jerarquía oficial](../../CLAUDE.md#jerarquía-documental) y las reglas globales son comunes a Codex, Claude y Cursor. `AGENTS.md` y los adaptadores de capa remiten a esas reglas y a este índice; no definen otra normativa.

Visión objetivo descriptiva y no normativa: [target-architecture.md](target-architecture.md).

Mapa descriptivo del producto (no normativo): [`system-overview.md`](system-overview.md). ADRs (decisiones arquitectónicas vigentes y su justificación, no otra especificación funcional): [`../decisions/`](../decisions/README.md).

---

## Índice canónico

Los contratos técnicos se organizan por dominio: [Frontend](../frontend/README.md),
[Seguridad](../security/README.md), [Persistencia](../database/README.md) e
[Integraciones](../integration/README.md); la arquitectura general permanece en `docs/architecture/`.
Las dieciséis SSOT funcionales
se encuentran en [docs/functional/](../functional/README.md), con la misma autoridad normativa
bajo la jerarquía global y la misma cobertura del guardrail documental.

### Gobernanza y arquitectura

| Documento | Contenido |
|-----------|-----------|
| [enforcement.md](./enforcement.md) | Anti-drift, validación 4 capas, docs sync, CI, guardrails automatizados, **jerarquía y precedencia**, **compatibilidad multi-agente** |
| [architecture.md](./architecture.md) | Monorepo, capas, Branch Ownership Rule, frontera ERP↔Platform, **Canonical Model Map** (scopes GLOBAL/COMPANY, B-08–B-11), mapa de lectura técnica por capa, patrón Accounting |
| [pr-rules-catalog.md](./pr-rules-catalog.md) | Catálogo normativo B-xx / F-xx (bloqueante PR) |
| [stack.md](./stack.md) | Herramientas permitidas (detalle en `docs/development/development.md`) |
| [`docs/decisions/`](../decisions/README.md) | ADRs — rationale arquitectónico (no duplicar reglas de enforcement aquí) |

### Contratos técnicos transversales

| Documento | Contenido |
|-----------|-----------|
| [backend.md](./backend.md) | .NET, CQRS, API envelope, multi-tenant backend, AI/Analytics prohibiciones, tarifas SRI |
| [label-engine.md](label-engine.md) | ZH Label Engine: L1–L3-A técnicamente CLOSED; diseñador y preview L3-B, proveedor comercial L3-C.1 y API operativa L3-C.2-A locales |
| [contracts.md](../integration/contracts.md) | Fuente de contratos API: registro parcial por dominio; operaciones ejecutables definidas por controllers, contratos Application y OpenAPI efectivos |
| [data-standards.md](./data-standards.md) | Precisión numérica y contrato temporal único |
| [naming.md](./naming.md) | Convenciones de nombres (BD, código, i18n, CSS) |
| [error-handling.md](../integration/error-handling.md) | Contrato único de errores Backend↔Frontend, categorías, mapeo HTTP, reglas E-B/E-F (ADR-027) |

### Especificaciones funcionales por módulo

Índice especializado: [SSOT funcionales](../functional/README.md).

| Documento | Contenido |
|-----------|-----------|
| [accounting.md](../functional/accounting.md) | Core, uso por Company, obligaciones durables, continuidad, reproceso manual, reversos, períodos, reportes y matriz de atomicidad |
| [items.md](../functional/items.md) | SSOT funcional de Ítems: alcance Company, naturaleza, unicidad, configuración, variantes y empaques |
| [inventory.md](../functional/inventory.md) | SSOT funcional de Inventario: bodegas, Kardex, valoración, disponibilidad, ajustes, transferencias y saldo inicial |
| [purchases.md](../functional/purchases.md) | SSOT funcional de Compras: recepción, conciliación de ítems, compra, anulación, devolución, NC y saldo a favor |
| [expenses.md](../functional/expenses.md) | SSOT funcional de Gastos: catálogo de tres niveles, borrador, confirmación, anulación, permisos y formulario |
| [sales.md](../functional/sales.md) | SSOT de Ventas: POS, facturas, precios, descuentos, emisión, anulación, devoluciones y reembolsos |
| [cash-banks.md](../functional/cash-banks.md) | SSOT de Caja y bancos: configuración, turnos, movimientos, motivos, disponibilidad, depósitos, solicitudes y catálogos bancarios |
| [payables.md](../functional/payables.md) | SSOT de Cuentas por pagar: obligaciones, saldo, pagos, anticipos, aplicaciones, reembolsos y reversas |
| [receivables.md](../functional/receivables.md) | SSOT funcional de Cuentas por Cobrar: origen, cuotas, estado, cobro, reversa, devolución/anulación y contabilización |
| [customer-advances.md](../functional/customer-advances.md) | SSOT de Anticipos de clientes: registro, consultas, operaciones, pantallas, permisos, Caja, idempotencia y límites implementados |
| [employees.md](../functional/employees.md) | SSOT funcional de Empleados: ficha y catálogos, ciclo laboral, sucursales, usuarios, navegación e interfaz y contrato `IEmployeeDirectory` |
| [sales-orders.md](../functional/sales-orders.md) | SSOT de Órdenes de Pedido de venta: borrador, estados, cálculo referencial, existencia informativa, facturación completa, protección, liberación y trazabilidad |
| [business-partners.md](../functional/business-partners.md) | SSOT de Clientes y proveedores: identidad, unicidad, identificación tributaria, roles, activación, ubicaciones, contactos y configuración por empresa |
| [company-configuration.md](../functional/company-configuration.md) | SSOT de Configuración empresarial: identidad, perfil, identidad visual, sucursales, establecimientos, puntos de emisión y configuración organizacional |
| [initial-load.md](../functional/initial-load.md) | SSOT de Carga inicial: importaciones, lotes, validación, confirmación, cancelación, saldos iniciales, fecha de apertura y cierre |
| [retentions.md](../functional/retentions.md) | SSOT de Retenciones: elegibilidad, emisión con el origen, estados, configuración del proveedor, registro electrónico, anulación y verificación SRI |
| [company-readiness.md](./company-readiness.md) | Preparación operativa de empresa: matriz dato → propietario → validador → capacidades, estados y contrato del diagnóstico |

### Seguridad, eventos e infraestructura

| Documento | Contenido |
|-----------|-----------|
| [security.md](../security/security.md) | Auth, JWT, tokens, aislamiento tenant, **SaaS — IDs sensibles fuera de la URL** |
| [first-run.md](./first-run.md) | Instalación inicial: token de un solo uso, propietario exclusivo, alta inicial, `/setup`, launcher y reset local |
| [events.md](../integration/events.md) | Domain Events, Outbox, naming, handlers, idempotencia, **versionado**, **retención** |
| [Catálogo vigente de eventos](../integration/event-catalog/core-events.md) | Inventario descriptivo de definiciones en código; sin autoridad normativa ni acreditación de emisión, Outbox o consumidores |
| [Catálogo histórico de eventos](../archive/event-catalog/core-events-historical.md) | Registro histórico y propuestas; no normativo ni ejecutable |
| [frozen-infrastructure.md](./frozen-infrastructure.md) | Restricciones de infraestructura CLOSED/FROZEN |
| [audit-infrastructure.md](../security/audit-infrastructure.md) | **FROZEN** — Entity Audit (contratos, dispatcher, extensión) + diseño de Process Audit futuro |
| [ai-foundation.md](./ai-foundation.md) | Arquitectura IA futura (separación de capas) + **Analytics/read models** |

### Estándares de interfaz

| Documento | Contenido |
|-----------|-----------|
| [frontend.md](../frontend/frontend.md) | Fuente canónica de arquitectura y contratos frontend: shell, layout, plantillas, responsive, componentes, CSS y navegación |
| [rules.md](../design-system/rules.md) | Fuente especializada de tipografía, apariencia base, consistencia visual y procedimientos de auditoría |
| [form-validation.md](../frontend/form-validation.md) | Contrato de validación de formularios |
| [visual-messages.md](../frontend/visual-messages.md) | **FROZEN** — API `message.*`, store encapsulado (ADR-018) |
| [modal-standard.md](../frontend/modal-standard.md) | **FROZEN** — Componente oficial `ZHModal` |

---

### Fuentes especializadas y adaptadores

Índices especializados descriptivos, sin normativa independiente:
[Contabilidad](../accounting/README.md) (contratos vigentes, decisiones, evidencia y adaptador) y
[SRI](../sri/README.md) (arquitectura implementada, cumplimiento, evidencia y auditoría fechada).

[Integración ERP–Platform](../platform/README.md): índice especializado de decisiones
aprobadas, contratos implementados, fuentes de estado y documentación histórica; sin normativa independiente.

Fuentes especializadas: [persistencia](../database/database.md) (EF, baseline única, raw SQL y bootstrap),
[desarrollo](../development/README.md) (operación y versiones oficiales del stack),
[pruebas](../testing/README.md) (guías backend y checklist frontend) y
[entrada backend](../../backend/README.md) (acceso breve a procedimientos y reglas backend).

Documentación histórica especializada, sin autoridad normativa ni autorización de ejecución:
[índice de MasterData](../archive/masterdata/README.md).

### Decisiones, evidencias, planificación e históricos

| Índice | Responsabilidad |
|---|---|
| [Decisiones](../decisions/README.md) | ADR agrupados por responsabilidad |
| [Especificaciones y diseños](../specifications/README.md) | Diseños con consumidores y planificación SPA; estados y restricciones en sus fuentes, sin autorización de implementación |
| [Evidencias](../evidence/README.md) | Navegación descriptiva de evidencias; resultados y aceptaciones conservan su alcance y se consultan en sus fuentes y STATUS |
| [Planificación y agentes](../agent/README.md) | Actuaciones expresamente autorizadas, referencias de aceptación, planes y auditorías; el índice no autoriza trabajo |
| [Históricos](../archive/README.md) | Familias y documentos históricos, no normativos ni ejecutables |

## Adaptadores (no duplicar reglas aquí)

| Agente / entrada | Archivo |
|------------------|---------|
| Codex | [AGENTS.md](../../AGENTS.md) → [CLAUDE.md](../../CLAUDE.md) |
| Claude Code (global) | [`/CLAUDE.md`](../../CLAUDE.md) |
| Claude Code (backend) | [`/backend/CLAUDE.md`](../../backend/CLAUDE.md) |
| Claude Code (frontend) | [`/frontend/CLAUDE.md`](../../frontend/CLAUDE.md) |
| Cursor (transversal) | `.cursor/rules/erp-unified-rules.mdc` |
| Cursor (mapa) | `.cursor/rules/rules-consolidated-map.mdc` |
| Índice humano | [`CONTEXT.md`](../../CONTEXT.md) |

---

## Política anti-drift

Política completa: [SSOT por módulo](enforcement.md#ssot-por-módulo). Reglas globales y responsabilidades: [CLAUDE.md](../../CLAUDE.md#jerarquía-documental).

Al cambiar una regla: editar el archivo canónico correspondiente → actualizar adaptadores si cambia la ruta o el índice → no copiar el cuerpo completo a `CLAUDE.md`, `backend/CLAUDE.md`, `frontend/CLAUDE.md` ni a `.mdc`.

Adaptadores de consulta frontend (sin normativa independiente): [baseline](../frontend/architecture-baseline.md), [layout](../frontend/layout-conventions.md) y [Design System](../frontend/design-system-rules.md).

Entrada general por responsabilidad: [docs/README.md](../README.md).
