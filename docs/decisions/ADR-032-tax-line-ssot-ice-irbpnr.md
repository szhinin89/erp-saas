# ADR-032 — ICE e IRBPNR como impuestos de línea

Estado: Accepted. Decisión vigente; no es una propuesta de otro motor tributario.

## Decisión y justificación

Representar impuestos de línea en DetailTax, con categoría, procedencia y snapshot
fiscal, evita dos cálculos y dos fuentes de importes por documento. Los consumidores
fiscales/contables usan el dato del documento; GLOBAL es dueño del catálogo oficial.
La configuración del ítem y la política de aplicación por empresa tienen responsabilidades
distintas y no habilitan porcentajes oficiales hardcodeados ni catálogos paralelos.

## Responsabilidad y límites

No reabre Pricing, ItemTypeDefinition, XML/firma/SOAP ni valoración de Inventario.
El costo inventariable no sustituye la base fiscal. La representación GLOBAL de ICE
mixto no acredita cálculo operativo: conservar el límite vigente de Compras.

## Configuración desde Productos (2026-12-03)

`ItemSpecialTaxConfiguration` es la única fuente de la configuración de ICE e IRBPNR del ítem: la escriben el
formulario de Ítems, el editor rápido y el alta desde Compras (validada contra el catálogo SRI oficial y su cálculo
operativo) y la leen Compras, Ventas, el buscador y la cotización. Una fila por impuesto: cambiar la tarifa la
reconfigura y quitar el impuesto la desactiva. La venta la aplica solo si la empresa es responsable
(`CompanySpecialTaxResponsibility`), que se administra desde Datos de la empresa → Fiscal/Tributario con
permiso de actualización de la empresa y auditoría en `ConfigurationChangeLog`; ninguna empresa es responsable por
defecto. `ItemTaxConfig` es solo IVA: la columna `excise_tax_code` se eliminó de la baseline. Detalle y evidencia en
[ADR-053 §18](ADR-053-sales-fiscal-calculation-engine.md#18-etapa-7-productos-pricing-buscador-y-frontend-2026-12-01).

## SSOT y dependencias

[Configuración tributaria](../architecture/frozen-infrastructure.md),
[GLOBAL](../architecture/architecture.md#global-immutable-schema-global),
[Compras](../architecture/purchases.md), [Accounting](../architecture/accounting.md).
Estado y gates: [STATUS](../../STATUS.md).
