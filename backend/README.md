# Backend — ERP SaaS (.NET 10)

Monolito modular Clean Architecture.

## Layout

```
backend/src/
├── ERP.Domain/
├── ERP.Application/
├── ERP.Infrastructure/
├── ERP.API/
├── ERP.*.Tests/
└── ERP.slnx
```

## Comandos

Arranque, configuración por entorno, migraciones y comandos: [DEVELOPMENT](../docs/development/development.md).
Persistencia y baseline: [DATABASE](../docs/database/database.md). Aplicar las autorizaciones de esos procedimientos.

## A2: pendientes de costo de inventario

Contrato funcional de valoración, obligaciones de costo y reproceso:
[Inventario](../docs/functional/inventory.md#4-valoración-promedio-ponderado).
Justificación y límites: [ADR-041](../docs/decisions/ADR-041-negative-sale-inventory-cost-obligations.md).

## Reglas

[`docs/architecture/backend.md`](../docs/architecture/backend.md) · [`docs/architecture/system-overview.md`](../docs/architecture/system-overview.md)
