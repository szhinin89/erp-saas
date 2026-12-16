# Especificaciones y diseños

Índice descriptivo de especificaciones, diseños y planificación; cada fuente conserva su estado y alcance.
La reorganización no aprueba funcionalidades ni autoriza implementación.

Jerarquía: [CLAUDE.md](../../CLAUDE.md#jerarquía-documental).
Arquitectura: [índice canónico](../architecture/README.md).
Decisiones arquitectónicas: [ADRs](../decisions/README.md).

## Diseños con consumidores

Los siguientes conservan decisiones referenciadas y no sustituyen las SSOT:

- [document-sequences-design.md](document-sequences-design.md).
- [retentions-module-design.md](retentions-module-design.md).
- [expense-supplier-subcategories-design.md](expense-supplier-subcategories-design.md) (decisiones aplicables; comportamiento implementado en [Gastos](../functional/expenses.md)).
- [sales-orders-functional-spec.md](sales-orders-functional-spec.md) (diseño funcional de ADR-049, implementado solo en F1 y F1-B; no es SSOT: ver [sales-orders.md](../functional/sales-orders.md)).
- [employees-contract-spec.md](employees-contract-spec.md) (especificación contractual de ADR-050, implementada; no es SSOT: ver [employees.md](../functional/employees.md)).
- [retentions-sri-authorization-wiring-design.md](retentions-sri-authorization-wiring-design.md).
- [customer-advances-design.md](customer-advances-design.md) (diseño de ADR-052, con decisiones funcionales aprobadas; capacidad CLOSED; no es SSOT: [Anticipos](../functional/customer-advances.md); [referencias de aceptación](../archive/plans/customer-advances-implementation-plan.md)).

## SPA V1.1 — Módulo de Gestión de Spa y Tratamientos Estéticos: planificado, no implementado

**Consolidación de planificación existente; no SSOT implementada. Ninguna fase de Spa está autorizada** (Empleados V1, su dependencia, está implementado y CLOSED, sin integración con Spa). El contrato concentra el comportamiento; el ADR explica arquitectura y el plan ordena dependencias. SPA-DEC-115/116 recuperadas y APROBADAS históricamente; O-23 CERRADA en inclusión funcional general. Detalles técnicos/legales y fichas O-24/V-01 siguen pendientes, sin autorización de implementar.

| Documento | Responsabilidad | Estado |
|---|---|---|
| [Contrato funcional](spa-v1.1-contract-spec.md) | Planificación histórica, reglas, pantallas, datos, integraciones, estados y aceptación | Alcance funcional APROBADO; consolidación sin aprobación técnica integral ni autorización de implementación |
| Arquitectura de referencia y condiciones | [ADR-051](../decisions/ADR-051-spa-v1.1-architecture.md), indexado en Frontend y experiencia de usuario | ACCEPTED / APROBADO (2026-11-19); no implementada |
| [Plan de implementación](spa-v1.1-implementation-plan.md) | Fases, dependencias, pruebas y cierre | Documentado; ninguna fase autorizada |
| [Registro de decisiones](spa-v1.1-approved-decisions.md) | SPA-DEC-115/116 históricas recuperadas, O-25/O-15 literales, Empleados aplicable y DIR-SSOT-01 | Evidencia de alcance limitado; no aprobación global |

Los seis antecedentes previos (RECOVERY-01, OPERATIONS-SPEC-DRAFT-01, CARE-PRIVACY-SPEC-DRAFT-01, SECURITY-COMPLIANCE-DRAFT-01, matriz de consolidación y normalización) se retiraron tras consolidar su contenido en estos cuatro documentos; sus versiones previas están en el historial Git.


## ZH Label Engine

- [ZH Label Engine V1](label-engine-v1-design.md): arquitectura transversal, alcance V1 y ampliaciones FUTURE. No implementado. Sin autorizacion de implementacion.
