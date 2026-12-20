# SSOT funcionales por módulo

Índice de las dieciséis fuentes únicas de comportamiento funcional implementado y comprobado.
Cada SSOT conserva su autoridad normativa bajo la
[jerarquía global de CLAUDE.md](../../CLAUDE.md#jerarquía-documental).
La separación física no modifica contratos, decisiones aprobadas ni criterios de validación.

Arquitectura y contratos técnicos: [índice canónico](../architecture/README.md).
Política de unicidad y validación: [enforcement](../architecture/enforcement.md#ssot-por-módulo).

| Documento | Contenido |
|---|---|
| [accounting.md](./accounting.md) | Core, uso por Company, obligaciones durables, continuidad, reproceso manual, reversos, períodos, reportes y matriz de atomicidad |
| [items.md](./items.md) | SSOT funcional de Ítems: alcance Company, naturaleza, unicidad, configuración, variantes y empaques |
| [inventory.md](./inventory.md) | SSOT funcional de Inventario: bodegas, Kardex, valoración, disponibilidad, ajustes, transferencias y saldo inicial |
| [purchases.md](./purchases.md) | SSOT funcional de Compras: recepción, conciliación de ítems, compra, anulación, devolución, NC y saldo a favor |
| [expenses.md](./expenses.md) | SSOT funcional de Gastos: catálogo de tres niveles, borrador, confirmación, anulación, permisos y formulario |
| [sales.md](./sales.md) | SSOT de Ventas: POS, facturas, precios, descuentos, emisión, anulación, devoluciones y reembolsos |
| [cash-banks.md](./cash-banks.md) | SSOT de Caja y bancos: configuración, turnos, movimientos, motivos, disponibilidad, depósitos, solicitudes y catálogos bancarios |
| [payables.md](./payables.md) | SSOT de Cuentas por pagar: obligaciones, saldo, pagos, anticipos, aplicaciones, reembolsos y reversas |
| [receivables.md](./receivables.md) | SSOT funcional de Cuentas por Cobrar: origen, cuotas, estado, cobro, reversa, devolución/anulación y contabilización |
| [customer-advances.md](./customer-advances.md) | SSOT de Anticipos de clientes: registro, consultas, operaciones, pantallas, permisos, Caja, idempotencia y límites implementados |
| [employees.md](./employees.md) | SSOT funcional de Empleados: ficha y catálogos, ciclo laboral, sucursales, usuarios, navegación e interfaz y contrato `IEmployeeDirectory` |
| [sales-orders.md](./sales-orders.md) | SSOT de Órdenes de Pedido de venta: borrador, estados, cálculo referencial, existencia informativa, facturación completa, protección, liberación y trazabilidad |
| [business-partners.md](./business-partners.md) | SSOT de Clientes y proveedores: identidad, unicidad, identificación tributaria, roles, activación, ubicaciones, contactos y configuración por empresa |
| [company-configuration.md](./company-configuration.md) | SSOT de Configuración empresarial: identidad, perfil, identidad visual, sucursales, establecimientos, puntos de emisión y configuración organizacional |
| [initial-load.md](./initial-load.md) | SSOT de Carga inicial: importaciones, lotes, validación, confirmación, cancelación, saldos iniciales, fecha de apertura y cierre |
| [retentions.md](./retentions.md) | SSOT de Retenciones: elegibilidad, emisión con el origen, estados, configuración del proveedor, registro electrónico, anulación y verificación SRI |
