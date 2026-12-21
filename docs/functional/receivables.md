# Cuentas por Cobrar (CxC) — SSOT funcional

Comportamiento implementado y comprobado de `SalesReceivable`, sus cuotas y los cobros de cliente.
Concurrencia e idempotencia transversales: [backend.md](../architecture/backend.md); anulación/devolución comercial:
[Ventas](./sales.md). La
contabilización, en [accounting.md](./accounting.md). Este documento enlaza esas reglas, no las
repite. Evidencia de cierre: [STATUS](../../STATUS.md) y
[matriz QA](../evidence/closeouts/receivables-collections-closeout.md).

## Origen

| Origen | Cuándo se crea | Cuotas |
|---|---|---|
| Factura de venta | Al autorizar una factura a crédito (condición con días de crédito o más de una cuota y método de pago `Crédito`) con saldo pendiente. El importe es la deuda comercial real: el saldo no cubierto por medios no-Crédito ni por anticipos del cliente aplicados al confirmar ([Ventas](./sales.md#aplicación-de-anticipos-del-cliente-al-confirmar)), nunca el total si hubo abono; una factura cubierta no genera CxC. | Copia del cronograma congelado de la factura; sin cronograma, se generan desde la condición de pago. |
| Saldo inicial (IL-5) | Carga inicial confirmada, sin factura. Detalle en [FEATURES](../../FEATURES.md). | Una cuota por el saldo. |

La CxC pertenece a la empresa (`company_id`) y al tenant del documento de origen.

## Saldo, cuotas y estado

- `BalanceDue` es el saldo vigente calculado en el dominio: `0m` si `Status == "cancelled"`;
  en otro caso, `OriginalAmount − PaidAmount`. La anulación conserva íntegros `OriginalAmount`
  y `PaidAmount` y elimina las cuotas; saldo cero en una anulada no significa «Pagada».
- Cada cuota guarda `Amount`, `PaidAmount` y `OutstandingAmount`, con estado `pending` /
  `partial` / `paid` según lo cobrado. La suma del saldo de las cuotas acompaña al saldo de la CxC.
- `SalesReceivable.Status` solo distingue el ciclo de vida (`pending` o `cancelled`); no pasa a
  `paid`. El listado excluye anuladas de «Pendientes»/«Pagadas» y filtra saldo > 0 / saldo ≤ 0, y
  «Anuladas» a `cancelled`.
- Estado visible (`statusLabel`), en este orden: `Anulada` (cancelada) → `Pagada` (saldo 0) →
  `Vencida` (la primera cuota no saldada venció según la fecha de la empresa) → `Parcial` (hay
  cobros) → `Pendiente`. «Vence» y los días de mora salen de esa primera cuota no saldada.

## Consulta de CxC

`GET /api/v1/sales-receivables` (permiso `sales.view` y sucursal activa) devuelve las CxC de la empresa activa dentro del
tenant, paginadas en el servidor (`pageNumber`, `pageSize`). Filtros opcionales y combinables: `status` (`pending`,
`paid`, `cancelled`) y `customerId`. Ambos se aplican antes de paginar, por lo que `total` cuenta solo lo filtrado.
Sin `customerId` se listan todos los clientes; un cliente sin CxC, o de otro tenant o empresa, devuelve una página
vacía. Evidencia: `ERP.API.Tests/Integration/ReceivableCustomerFilterApiTests`.

## Registrar un cobro

`POST /api/v1/finance/collections` (`RegisterCollectionCommand`, permiso `finance.create`). La UI
`/finance/receivables` (consulta con permiso `sales.view`) registra un cobro contra una CxC, con la
cuota opcional, forma de pago, cuenta bancaria o caja de destino y referencia.

1. `ClientRequestId` obligatorio:
   [idempotencia](../architecture/backend.md#idempotencia-de-comandos-financieros-creadores-de-dinero-zh-financial-command-idempotency-01)
   y [bloqueo del saldo](../architecture/backend.md#saldos-compartidos-lock-pesimista-antes-de-decidir-zh-collections-receivable-concurrency-01).
2. Cuenta bancaria y caja de destino son excluyentes; ambas son opcionales.
3. Antes de modificar nada, y con las CxC bloqueadas: cada CxC debe ser del cliente del cobro; la
   cuota indicada debe ser de esa CxC y el monto aplicado no puede exceder el saldo de la cuota.
   Cualquier línea inválida rechaza el cobro completo.
4. La CxC rechaza un cobro mayor a su saldo o sobre una CxC cancelada.
5. Reparto en cuotas: si hay cuota indicada, se aplica solo a ella; si no, por orden de cuota
   (FIFO de vencimiento).
6. Una CxC fuera de la empresa activa no se encuentra (404); nunca se cobra entre empresas.

## Reversa de un cobro

`POST /api/v1/finance/collections/{id}/reverse`, con `{ reason }` y permiso específico
`finance.collections.reverse`, delega en `ReverseCollectionCommand`. La UI de CxC ofrece
«Consultar / anular cobro» y permite seleccionar el cobro, confirmar su importe total e indicar
motivo obligatorio (hasta 500 caracteres). El permiso se asigna desde la pantalla de CxC del
catálogo del Kernel. La consulta `GET /api/v1/finance/collections/receivable/{id}` exige el mismo
permiso y devuelve únicamente cobros de la CxC dentro del tenant y empresa activos.

La anulación es exclusivamente una corrección documental de un registro erróneo, **no una
devolución de dinero**. Conserva el `Payment` original en `Reversed`, sus aplicaciones, motivo,
fecha UTC y actor (`UpdatedBy`, expuesto como `reversedByUserId`); mantiene `CollectionReversed`
en Entity Audit y la contabilización existente. Restaura la CxC: libera primero la cuota del
cobro y el resto desde la última cuota con cobrado, sin dejar cobrado negativo. Se anula el cobro
completo, incluidas sus aplicaciones a otras CxC. Después puede registrarse un cobro correcto
con una nueva intención (`ClientRequestId`).

Precondiciones, antes de mutar y dentro de la transacción existente:

- Lock del `Payment` y de las CxC; todas deben pertenecer a la empresa activa, estar sin anular y
  conservar cobrado suficiente para la suma de sus aplicaciones. Una operación posterior
  incompatible bloquea todo el reverso. La segunda anulación se rechaza sin otro efecto.
- Cualquier movimiento de caja referenciado al cobro bloquea, incluso si su turno está cerrado.
  La comprobación consulta los movimientos mediante sus sesiones, con TenantId + CompanyId.
- El registro vigente de CxC no crea `CashMovement`, no vincula `CashSession` ni crea un movimiento
  bancario operativo; sus destinos son datos del cobro y del posting contable. La anulación no
  modifica turnos, arqueos ni movimientos operativos, ni genera egresos o transferencias.
- Para históricos sin `ClientRequestId` y con destino de caja/banco se bloquea: no se puede
  demostrar la procedencia operativa. Sin destino y sin referencias operativas se permite la
  corrección documental. No se infiere un turno a partir de fechas ni se reabre uno cerrado.
- La reversión contable y su gate de período conservan el contrato de
  [Accounting §7](./accounting.md#7-reversos-fecha-efectiva-e-inmutabilidad); no se reimplementan.

Implementación con validación unitaria focal; prueba funcional integrada de UI/HTTP/PostgreSQL
pendiente por instrucción del propietario. Estado y gates: [STATUS](../../STATUS.md).

## Aplicación de anticipos de cliente

Un anticipo aplicado reduce la CxC sin `Payment` ni dinero nuevo, con `SalesReceivable.RegisterCollection`, y su reversa
la restaura con `ReverseCollection`. `PaidAmount` = cobros vigentes + aplicaciones vigentes, y cada reversa se limita a su
propio importe. Cobros y aplicaciones comparten las validaciones de cliente y cuota (`ReceivableApplicationPolicy`) y el
lock de la CxC. Solo Anticipos exige además que Σ cobrado de las cuotas = `PaidAmount`. Las aplicaciones no aparecen en la
consulta ni en la anulación de cobros. Contrato: [customer-advances.md](./customer-advances.md#4-aplicación-a-cuentas-por-cobrar).

## Devolución y anulación

La liquidación automática (crédito CxC hasta el saldo vigente y excedente como anticipo) se define en [Ventas](./sales.md#liquidación-automática-de-la-devolución).

- Devolución de venta autorizada con crédito a CxC (`SalesReceivable.ApplyReturnCredit`): reduce
  `OriginalAmount` (nunca lo cobrado) y el importe de las cuotas con saldo, sin recrearlas. El crédito
  (máximo 2 decimales, ≤ saldo) se reparte en proporción al saldo de cada cuota: cada una recibe su
  parte truncada al centavo y los centavos restantes van, de uno en uno, a las de mayor fracción
  descartada (empate: menor número de cuota). Cada cuota conserva identificador, número, vencimiento
  y cobrado; la que queda saldada se conserva como `paid`, aunque su importe llegue a cero. Antes de
  modificar nada se exige Σ importe de cuotas = `OriginalAmount`, Σ cobrado = `PaidAmount`,
  Σ saldo = `BalanceDue` y ninguna cuota negativa ni con importe inferior a su cobrado; si no
  cuadran, la autorización se rechaza (422) sin corregir datos. Una reversa posterior de cobros o de
  aplicaciones de anticipos devuelve el saldo a las mismas cuotas.
- Anular una factura cuya CxC tiene cobros o anticipos aplicados se rechaza. Caminos excluyentes y bloqueos:
  [sales.md](./sales.md#revertir-una-venta-un-solo-camino-por-factura-zh-sales-cancel-authorized-return-rule-01).

## Contabilidad

Venta (`Sales/InvoiceIssued`: Debe CxC clientes) y cobro (`Finance/CollectionApplied`: Debe caja o
banco elegido —sin destino, la cuenta Debe de la regla—, Haber CxC clientes) registran obligaciones
durables; ver
[accounting.md § 10](./accounting.md#10-integración-y-matriz-de-atomicidad) y
[§ 19](./accounting.md#19-integraciones-durables-accounting-continuity-04).

## Límites vigentes

- Los cobros se consultan desde la CxC; no existe un listado global independiente.
- Las devoluciones de dinero por cobros quedan fuera de esta corrección documental y pendientes
  de una decisión funcional separada. La [devolución de anticipos](customer-advances.md#6-devolución-de-dinero) devuelve
  solo saldo no aplicado y no modifica ninguna CxC.
- Una cuota cobrada antes de que la cuota acumulara lo cobrado conserva cobrado 0; no se reparan
  datos existentes.
