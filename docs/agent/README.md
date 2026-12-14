# Planificación y agentes — índice especializado

Índice descriptivo de los siete documentos existentes. Distingue actuaciones, referencias
de aceptación, planificación y auditorías; no autoriza implementaciones ni reactiva planes
cerrados. Contratos vigentes: [índice canónico](../architecture/README.md).
Estado de entrega, aceptaciones y cierres: [STATUS](../../STATUS.md).

## Actuaciones y autorización

| Documento | Responsabilidad |
|---|---|
| [WORK_QUEUE](./WORK_QUEUE.md) | Fuente de actuaciones abiertas y de las autorizadas expresamente dentro de su alcance; la mera inclusión no autoriza trabajo |

Se aplica el [flujo por fase](../architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase).
Las autorizaciones concluidas no se reutilizan para nuevas intervenciones.

## Anticipos y Empleados: referencias de aceptación

Las rutas con nombre de plan se conservan por trazabilidad; estos documentos no son planes
ejecutables ni instrucciones para reabrir los módulos cerrados.

| Documento | Responsabilidad |
|---|---|
| [Anticipos de clientes](./CUSTOMER-ADVANCES-V1-IMPLEMENTATION-PLAN-01.md) | Referencias de aceptación y decisiones; comportamiento en la [SSOT de Anticipos](../architecture/customer-advances.md) |
| [Empleados V1](./EMPLOYEES-V1-IMPLEMENTATION-PLAN-01.md) | Evidencias y referencias de aceptación; comportamiento en la [SSOT de Empleados](../architecture/employees.md) |

## Pedidos de Venta: planificación y fases futuras

| Documento | Responsabilidad |
|---|---|
| [Pedidos de Venta V1](./PEDIDOS-VENTA-V1-IMPLEMENTATION-PLAN-01.md) | Alcance aprobado, referencias de aceptación y planificación; distingue F1 y F1-B de las fases futuras F2–F8, no implementadas ni autorizadas. Comportamiento actual en la [SSOT de Pedidos](../architecture/sales-orders.md) |

## UIUX: estándares propuestos, arquitectura y auditoría

Estos documentos conservan propuestas, decisiones y evidencia de su alcance. No constituyen
normativa paralela: el contrato vigente se consulta en [Frontend](../architecture/frontend.md)
y en el [Design System](../design-system/DS_RULES.md).

| Documento | Responsabilidad |
|---|---|
| [UIUX-GLOBAL-STANDARD-01](./UIUX-GLOBAL-STANDARD-01.md) | Auditoría y propuesta de estándares; conserva evidencia del estado examinado y referencias a decisiones posteriores |
| [UIUX-GLOBAL-ARCHITECTURE-02](./UIUX-GLOBAL-ARCHITECTURE-02.md) | Planificación de aplicación global del Design System y decisiones por bloque; no autoriza ejecutar los bloques pendientes |
| [UIUX-GLOBAL-ACTIONS-AUDIT-01](./UIUX-GLOBAL-ACTIONS-AUDIT-01.md) | Auditoría de acciones de fila y seguimiento documentado; no es instrucción de implementación |
