# Caja y bancos — SSOT funcional

## Propósito y alcance

Fuente funcional única de configuración de cajas, turnos, movimientos y motivos, disponibilidad,
depósitos bancarios, solicitudes de efectivo, instituciones y cuentas bancarias de empresa. Aplica la
[jerarquía global](../../CLAUDE.md#jerarquía-documental) y la [política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).
Ventas y reembolsos comerciales: [sales.md](./sales.md); pagos y saldo a favor de proveedor:
[payables.md](./payables.md); cobros: [receivables.md](./receivables.md); anticipos de cliente:
[customer-advances.md](./customer-advances.md).

La autoridad contable y su matriz de atomicidad permanecen en
[Accounting](./accounting.md#25-caja-contable-accounting-12c). Precisión y tiempo:
[data-standards.md](../architecture/data-standards.md); seguridad transversal:
[security.md](../security/security.md); requisitos fiscales del punto: [SRI](../sri/README.md).

## Modelo de dominio y configuración

| Entidad | Responsabilidad y alcance |
|---|---|
| `CashRegister` | Recurso de empresa/sucursal: código, nombre, punto de emisión, bodega y cliente por defecto, cuenta contable, estado activo y notas. |
| `CashSession` | Turno de un usuario sobre una caja; conserva snapshots de caja/punto, apertura, movimientos, arqueo, cierre y diferencia. Estados `Open` y `Closed`. |
| `CashMovement` | Movimiento con tipo, monto, descripción, actor y referencia de origen; los manuales conservan motivo y nombre snapshot. |
| `CashMovementReason` | Catálogo dinámico Tenant + Company para `ManualIncome`, `ManualExpense` o `Withdrawal`; código único por empresa. |
| `CashFundingRequest` | Solicitud para que otro cajero ejecute un pago; snapshot V1 del pago y su huella, sesión destino, solicitante, resolución y pago resultante. |
| `Bank` | Catálogo de instituciones por tenant, con país; no contiene cuenta contable. |
| `CompanyBankAccount` | Cuenta bancaria real de empresa, asociada a banco, tipo, número, nombre visible y cuenta contable. |

Crear caja exige sucursal existente/activa, punto de emisión de esa sucursal, código único en ella,
bodega opcional de la misma sucursal, cliente por defecto existente y cuenta contable activa e imputable.
Tenant/empresa provienen del contexto autenticado. Código y sucursal son inmutables. Con historial
operativo no puede cambiarse el punto: se desactiva la caja y se crea otra. No se elimina físicamente;
deshabilitar se rechaza mientras haya turno abierto. El listado operativo es de la sucursal activa;
el administrativo `all` abarca las sucursales de la empresa.

## Apertura, consulta y cierre

Abrir recibe caja, monto no negativo y notas; empresa, sucursal y punto se resuelven en servidor.
Exige caja activa de la sucursal y punto configurado, existente y habilitado para vender por su estrategia.
`opening-readiness` es preventivo y de solo lectura: abrir vuelve a comprobar los requisitos antes de
crear el turno. Una colisión concurrente de apertura se traduce a 409, sin un segundo turno.

El permiso permite la acción, pero solo `CashSession.UserId` controla la sesión; no existe bypass
por rol ni por `caja.manage` para operar o cerrar una sesión ajena. Consultas de sesiones, movimientos
y resumen respetan el contexto operativo; `my` devuelve la sesión abierta del usuario o `null`.
El resumen de cobros por medio es informativo, independiente del efectivo físico esperado.

Cerrar exige turno abierto, su operador y sucursal activa. El arqueo incluye al menos una denominación,
valor positivo, etiqueta y cantidad entera no negativa; solo se persisten conteos de cantidad positiva.
`CurrentBalance = OpeningAmount + TotalIncome − TotalExpense`; ingresos/egresos excluyen Opening,
porque ya está en la apertura. Al cierre, contado = suma de denominación × cantidad, esperado =
CurrentBalance y diferencia = contado − esperado. `cash.allow_close_with_difference`,
`max_allowed_difference` (límite cuando es positivo) y `require_reason_for_difference` pueden impedir
el cierre o exigir notas. No se persiste un cierre rechazado.

El arqueo se presenta en un modal sobre el detalle de la sesión, con sucursal, caja, esperado,
contado, diferencia, denominaciones agrupadas en billetes y monedas y notas de cierre. Cancelar
solo cierra el modal; un rechazo de validación o del servidor conserva los datos ingresados.
Se mantiene la confirmación explícita y se bloquean envíos duplicados durante la confirmación y la solicitud.

En una transacción se bloquea sesión → solicitudes pendientes por Id, se cancelan con «Caja cerrada»
y se cierra el turno. Solicitudes terminales no cambian. El mismo orden serializa cierre y resolución
de solicitudes. No se reabre un turno cerrado para compensar operaciones de otros módulos.

### Turnos de caja: uno por empresa y sin sobregiro

- Los turnos son independientes por TenantId + CompanyId: un usuario tiene como máximo un turno abierto en cada empresa (puede tener uno en la empresa A y otro en la B) y cada caja registradora, como máximo uno. Lo valida `OpenCashSessionHandler` con el alcance de la empresa activa y lo garantizan los índices únicos parciales `ux_cash_sessions_open_per_company_user` (tenant, empresa, usuario) y `ux_cash_sessions_open_per_register`.
- Sin sobregiro: una salida de efectivo que elige el cajero (egreso manual, retiro, depósito bancario y pago a proveedor en efectivo) no puede superar el efectivo esperado del turno (`CashSession.CurrentBalance`, el mismo valor del arqueo). Se valida con la sesión bloqueada, sin override, y se rechaza con «La caja dispone de $X y se intenta registrar…». Los reembolsos que registra el sistema (saldo a favor y el `SaleRefund` de devoluciones de venta históricas; la devolución vigente no mueve caja) no pasan por esta regla.

## Movimientos, motivos y depósitos

El comando manual acepta exclusivamente `ManualIncome`, `ManualExpense` y `Withdrawal`, monto positivo,
descripción y motivo activo de la empresa que corresponda al tipo. Opening, SaleIncome, SaleRefund y
SupplierPayment provienen de sus documentos reales; no pueden simularse por el endpoint manual.
`cash.allow_manual_in_out_movements` gobierna la disponibilidad de esta operación en servidor.
Nombre y orden de los motivos son editables; código y tipo permanecen. Activar/desactivar conserva
el registro; asignar cuenta contable exige cuenta de empresa activa e imputable, conforme a Accounting.

El depósito bancario es `BankDeposit`, salida de efectivo del turno controlado por el usuario hacia
una cuenta bancaria activa de la empresa. Exige monto positivo, descripción y `ClientRequestId`,
con referencia/papeleta opcional. No es un egreso manual con motivo genérico. Su obligación y
efecto contable se definen en [Accounting](./accounting.md#25-caja-contable-accounting-12c).

Movimientos manuales y depósitos son atómicos bajo sesión `FOR UPDATE`, con rollback ante rechazo.
Repetir la misma intención devuelve el movimiento original (201); reutilizar su clave con otros datos
responde 409. El índice único protege también la carrera concurrente. Convención técnica:
[Backend](../architecture/backend.md#idempotencia-de-comandos-financieros-creadores-de-dinero-zh-financial-command-idempotency-01).
Las líneas de efectivo de un pago se acumulan por caja antes de comprobar la disponibilidad.

## Solicitudes de efectivo

Crear solicita efectivo de una sesión abierta operada por **otro** usuario de la misma sucursal.
La intención admite exactamente una línea de caja y se guarda como snapshot versionado del pago.
Reutiliza la validación completa de pago, incluido disponible, pero **no reserva** efectivo, no paga,
no afecta cuotas ni crea movimientos. `ClientRequestId` + huella hacen idempotente la creación;
misma clave con datos distintos responde 409.

| Transición desde `Pending` | Autoridad y resultado |
|---|---|
| `Fulfilled` | Cajero que controla la sesión abierta, en la sucursal activa: revalida versión/huella y todo el pago; registra pago, movimiento de caja y eventual anticipo, y enlaza el resultado en una transacción. Reintentar una ya atendida devuelve la misma sin pagar otra vez. |
| `Rejected` | Cajero que controla la sesión, con motivo; sin efecto financiero. |
| `Cancelled` | Solo solicitante, con motivo; o cierre del turno con motivo de sistema. Sin efecto financiero. |

Se toma sesión `FOR UPDATE` → solicitud `FOR UPDATE`. Un fallo al entregar revierte todo y mantiene
`Pending`; rechazadas/canceladas no se atienden. Solicitante es originador del pago y cajero su ejecutor;
las reglas de [CxP](./payables.md) se aplican también aquí. El detalle ofrece acciones disponibles;
lo consulta el solicitante o quien tiene `caja.funding-requests.view`; sin acceso responde 404.

## Bancos y cuentas bancarias

El catálogo de bancos permite alta, consulta, edición de nombre/nombre corto y habilitación/deshabilitación.
Código normalizado (mayúsculas y sin espacios) único por tenant y país; país por defecto `EC`.
Código y país no cambian. Longitudes máximas: código 30, nombre 150, nombre corto 50; país de dos letras.
Se conserva la baja lógica. El listado admite activos y búsqueda por código/nombres.

Una cuenta bancaria nace activa. Exige banco existente/activo y cuenta contable de la empresa activa
e imputable; banco + tipo + número no pueden repetirse dentro de la empresa. Editar solo cambia nombre
visible y cuenta contable; banco, tipo y número son inmutables. Se habilita/deshabilita sin borrarla.
El catálogo y el CRUD de cuentas no mueven dinero, no abren caja y no implementan conciliación ni
un libro de movimientos bancarios. Los documentos financieros referencian estos destinos reales.

## Permisos y referencias API

Contratos, payloads y OpenAPI efectivos son autoridad API ([registro](../integration/contracts.md)).

| Controlador / API base | Permisos y operaciones |
|---|---|
| [CashRegisterController](../../backend/src/ERP.API/Controllers/CashRegisterController.cs), `/api/v1/cash-registers` | `caja.view`: lecturas; `caja.open`: readiness; `caja.manage`: crear, editar, habilitar/deshabilitar. |
| [CashSessionController](../../backend/src/ERP.API/Controllers/CashSessionController.cs), `/api/v1/cash-sessions` | `caja.view`: consultas y resumen; `caja.open`: abrir; `caja.close`: cerrar; `caja.record`: movimiento manual y depósito. |
| [CashMovementReasonsController](../../backend/src/ERP.API/Controllers/CashMovementReasonsController.cs), `/api/v1/cash-movement-reasons` | `caja.view`: listar; `caja.manage`: crear, editar, toggle y cuenta. |
| [CashFundingRequestsController](../../backend/src/ERP.API/Controllers/CashFundingRequestsController.cs), `/api/v1/cash-funding-requests` | `supplier-payments.create`: crear, propias y cancelar; `caja.funding-requests.view`: listado; `caja.funding-requests.fulfill`: entregar/rechazar. Detalle con regla OR descrita arriba. |
| [BanksController](../../backend/src/ERP.API/Controllers/BanksController.cs), `/api/v1/settings/catalogs/banks` | `settings.catalogs.banks.view/create/update/manage`, según acción. List devuelve arreglo directo sin envelope; las demás operaciones conservan el contrato del controller. |
| [CompanyBankAccountController](../../backend/src/ERP.API/Controllers/CompanyBankAccountController.cs), `/api/v1/treasury/bank-accounts` | `treasury.banks.accounts.view/create/update/manage`, según acción. |

## Implementación responsable, evidencias y límites

La operación reside en [casos de uso de Caja](../../backend/src/ERP.Application/Modules/Caja/UseCases),
[solicitudes](../../backend/src/ERP.Application/Modules/Caja/FundingRequests/CashFundingRequestUseCases.cs)
y [cuentas bancarias](../../backend/src/ERP.Application/Modules/Finance/UseCases/CompanyBankAccountUseCases.cs).
`CashSessionAvailability` y `CashSessionOwnership` centralizan disponibilidad y control del operador.
Los repositorios e índices de persistencia garantizan los límites de concurrencia descritos; los eventos
financieros conservan la continuidad de [Accounting](./accounting.md), sin posting duplicado desde Caja.

Evidencia: [Caja y Ventas](../evidence/r3-cash-sales-e2e-01/README.md) y cobertura existente
[CashAccounting12CTests](../../backend/src/ERP.API.Tests/Integration/CashAccounting12CTests.cs),
[CashRegisterDefaultsEndToEndTests](../../backend/src/ERP.API.Tests/Integration/CashRegisterDefaultsEndToEndTests.cs),
[FinancialCommandIdempotencyTests](../../backend/src/ERP.API.Tests/Integration/FinancialCommandIdempotencyTests.cs).
Son evidencias previas con su alcance, no ejecuciones de esta tarea documental.

Los cobros de CxC no generan hoy `CashMovement` ni enlazan turno ([CxC](./receivables.md#reversa-de-un-cobro));
no se infiere de su destino un movimiento operativo. El resumen comercial no reemplaza el arqueo.
Las solicitudes pendientes no garantizan que siga habiendo efectivo al entregarlas.
No se incorpora reapertura, conciliación bancaria ni override de sobregiro. Restricciones contables
de despliegue y estado de aceptación permanecen en [STATUS](../../STATUS.md).
