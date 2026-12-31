# ADR-040 — Item por empresa y naturaleza operativa

Estado: Accepted. Decisión arquitectónica vigente; no es especificación funcional.

## Decisión

Item tiene ownership Tenant + Company, sin ownership Branch. La clasificación
ItemTypeDefinition y la naturaleza operativa Product/Service son conceptos distintos.
La participación en inventario no depende de un flag de control de disponibilidad.

Addendum 2026-12-31 (ITEM-CATALOG-COMPANY-SCOPE-01): los catálogos comerciales de Ítems —Brand,
ItemCategoryNode, ItemTypeDefinition, AttributeGroup y AttributeDefinition— tienen el mismo ownership
Tenant + Company, sin Branch. Sustituye su alcance anterior por tenant.

## Justificación

Separar catálogo compartido por sucursales de su empresa, clasificación administrable
y comportamiento operativo evita cruzar empresas o confundir desactivar controles con
suprimir movimientos. BusinessPartner conserva su decisión tenant-wide independiente.

Un catálogo por tenant permitía que una empresa modificara o desactivara la clasificación de los productos de
otra. Se reutiliza el aislamiento existente (filtro global por empresa y claves compuestas
`Id + TenantId + CompanyId`, como en Item) en lugar de un mecanismo propio: PostgreSQL rechaza cualquier
referencia cruzada aunque la aplicación falle. La alternativa de catálogo compartido con habilitación por empresa
se descarta por añadir una segunda regla de visibilidad.

## Responsabilidad y límites

El addendum cambia solo el alcance de ItemTypeDefinition, que sigue siendo clasificación sin comportamiento.
No reabre Pricing CLOSED; Digital no está implementado.
No prescribe migraciones sustituidas ni modifica datos existentes.

## SSOT y dependencias

Comportamiento: [items.md](../functional/items.md).
Integración contable: [Accounting](../functional/accounting.md).
Instalación vigente: [GLOBAL](../architecture/architecture.md#global-immutable-schema-global).
Gates/cierres: [STATUS](../../STATUS.md). PostgreSQL real es obligatorio para validar persistencia,
concurrencia y aislamiento; este ADR no acredita nuevas ejecuciones.
