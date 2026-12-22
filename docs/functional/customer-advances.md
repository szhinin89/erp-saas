# Anticipos de clientes — SSOT (Finance)

Fuente vigente del comportamiento **implementado y probado** de Anticipos de Clientes: registro y consultas (CA-F3),
aplicación a CxC con su reversa (CA-F4), aplicación directa a facturas de venta al confirmarlas y su reverso al anularlas
(§4.1, B04), devolución, reversa de devolución, reversa del ingreso y anulación
administrativa (CA-F5) y pantallas, navegación y permisos de perfiles (CA-F6), sobre el dominio de CA-F1 y la
contabilidad de CA-F2.

Decisiones: [ADR-052](../decisions/ADR-052-customer-advances-v1-architecture.md). Contrato contable:
[Accounting §28](accounting.md#28-anticipos-de-clientes-customer-advances-v1-ca-f2). Idempotencia y locks:
[Backend](../architecture/backend.md#idempotencia-de-comandos-financieros-creadores-de-dinero-zh-financial-command-idempotency-01).
Entrega: [STATUS](../../STATUS.md).

## 1. Modelo

`CustomerAdvance` (tenant + empresa) con un único libro `CustomerAdvanceMovement`. El anticipo nace `Confirmed`, sin
borrador, con disponible igual al original y exactamente un movimiento inicial, el de su origen (`origin`):

| Origen | Movimiento inicial | Datos | Evento |
|---|---|---|---|
| `Direct` (registro, §3) | `Received` | Medio de pago y exactamente una caja o cuenta bancaria | `CustomerAdvanceReceivedEvent`: contabiliza y, en efectivo, mueve caja |
| `SalesReturn` (§1.2) | `SalesReturnCredit` | Factura, devolución y número de nota de crédito si la devolución lo capturó; sin medio, caja ni banco | `CustomerAdvanceCreditedFromSalesReturnEvent`: solo Entity Audit |

El saldo financiero (`availableAmount`) es el disponible que mantiene ese libro: no existe otro. El **saldo utilizable**
(`usableAmount`) es la parte que hoy admite aplicación o devolución de dinero (§1.1). No se crea factura, venta, cuenta
por cobrar ni `Payment`. Consumen saldo la aplicación a CxC (§4), la aplicación directa a una factura (§4.1) y
la devolución de dinero (§6); sus reversos lo restituyen. El historial no se borra ni se reescribe a través del contexto; cada operación genera Entity
Audit (`customer_advance_audit`). Restricciones físicas: un CHECK exige los datos de cada origen, un índice único admite
un solo movimiento inicial por anticipo y los anticipos sin origen explícito son `Direct`. En el origen por devolución,
FK compuestas de alcance fijan la factura a la empresa y el tenant del anticipo
(`fk_customer_advances_sales_invoice_scope`) y la devolución a esa factura, ese cliente, esa empresa y ese tenant
(`fk_customer_advances_sales_return_scope`).

### 1.1 Saldo utilizable

Lo decide una única política de Application (`CustomerAdvanceUsabilityPolicy`), con el estado vigente del comprobante
electrónico (`IElectronicDocumentRepository`, lectura agrupada por origen `Sales` + devolución); el anticipo nunca copia
ni persiste un estado tributario.

| Anticipo | Saldo utilizable |
|---|---|
| `Cancelled` | 0 |
| `Direct` | Todo el saldo financiero |
| `SalesReturn` con la nota de crédito electrónica de la devolución `Authorized` (cualquiera sea la emisión de la factura) | Todo el saldo financiero |
| `SalesReturn` con el comprobante pendiente, rechazado, en anulación, anulado, inexistente o referencias incompletas | 0 |

El ERP no tiene un contrato que acredite la validez de una nota de crédito física: ese respaldo no habilita saldo y el
número de NC por sí solo no basta. El saldo bloqueado se conserva íntegro a favor del cliente. La aplicación (§4) y la
devolución de dinero (§6) lo exigen dentro de su transacción, con el anticipo bloqueado y después del replay; las
reversas restituyen saldo y no lo exigen. En el origen por devolución, el consumo toma antes de leer el estado el lock de
la fila de la devolución (`FOR UPDATE`, devolución `Authorized`), el mismo lock de origen que el guard de Ventas toma en
toda transición que puede sacar la nota de crédito de `Authorized` o descartarla (reclamo de envío o retransmisión,
cancelación del origen, anulación SRI): una transición en curso se espera y la confirmada antes se ve. Orden de locks:
anticipo → devolución de origen → CxC (aplicación) o destino y turno (devolución de dinero); esas transiciones no toman
anticipos ni CxC.

### 1.2 Origen por devolución de venta

Alta con `CustomerAdvance.CreateFromSalesReturn(factura, devolución, …)`: tenant, empresa, sucursal de origen, cliente,
factura y número de nota de crédito salen de ambos documentos, que deben corresponderse (misma empresa, la devolución
es de esa factura y del mismo cliente; si no, 422), y quedan inmutables. Sin endpoint público: la invoca únicamente la
autorización de la devolución, cuando su total supera el saldo pendiente vigente de la CxC de la factura (o no hay CxC),
por el excedente, en la misma transacción y después de capturar el número de nota de crédito
([Ventas](./sales.md#liquidación-automática-de-la-devolución)); no usa el registro de anticipos directos ni genera
`Received`. Identidad de la operación: `ClientRequestId` del movimiento inicial = Id de la devolución. El pasivo se
contabiliza en el hecho `Sales/SalesReturn` ([Accounting §28](accounting.md#28-anticipos-de-clientes-customer-advances-v1-ca-f2)).
Una devolución origina a lo sumo un anticipo en su tenant y empresa (índice único). Admite aplicación, devolución de dinero y sus reversas con las
mismas reglas que el origen directo; rechaza la reversa del ingreso y la anulación administrativa (422).

## 2. API

Base `api/v1/finance/customer-advances`, envelope `ApiResponse<T>`.

| Método y ruta | Permiso | Alcance de contexto |
|---|---|---|
| `POST /` → 201 | `finance.customer-advances.create` | Empresa y sucursal activa autorizada |
| `GET /?page&pageSize&customerId&status&branchId` | `finance.view` | Empresa; `pageSize` 1–100 (25 por defecto) |
| `GET /{id}` (con movimientos) | `finance.view` | Empresa |
| `GET /balance?customerId=` | `finance.view` | Empresa; Σ saldo financiero y Σ saldo utilizable de anticipos `Confirmed` |
| `POST /{id}/applications` → 200 | `finance.customer-advances.apply` | Empresa y sucursal activa autorizada |
| `POST /{id}/applications/{operationId}/reverse` → 200 | `finance.customer-advances.reverse` | Empresa y sucursal activa autorizada |
| `GET /by-receivable/{receivableId}` (sin paginación) | `finance.view` | Empresa; aplicaciones de la CxC, vigentes y revertidas |
| `POST /{id}/refunds` → 200 | `finance.customer-advances.refund` | Empresa y sucursal activa autorizada |
| `POST /{id}/refunds/{transactionId}/reverse` → 200 | `finance.customer-advances.refund` | Empresa y sucursal activa autorizada |
| `POST /{id}/reverse-income` → 200 | `finance.customer-advances.refund` | Empresa y sucursal activa autorizada |
| `POST /{id}/cancel` → 200 | `finance.customer-advances.reverse` | Empresa y sucursal activa autorizada |

El detalle incluye los movimientos y `refundTransactions` (devoluciones y sus reversas, con destino, caja y marca de
revertida); `{transactionId}` es el `id` de una devolución de esa lista. Listado, detalle y respuestas de los comandos
exponen `origin`, `availableAmount`, `usableAmount`, `salesInvoiceId`, `salesReturnId` y `creditNoteDocumentNumber`;
`paymentMethodId` es null en el origen por devolución. Cada movimiento expone `salesInvoiceId` (factura de la aplicación directa
y de su reverso; null en los demás tipos).

La sucursal identifica el origen y es un filtro opcional del listado: nunca limita el detalle ni el saldo.

**Permisos.** La pantalla y las consultas usan `finance.view`; `.create`, `.apply`, `.reverse` y `.refund` se asignan
desde la administración oficial de perfiles como acciones de «Anticipos de clientes» (grupo Clientes → Cuentas por
cobrar). Toda operación que mueve dinero real exige `.refund`. Ningún perfil existente los recibe automáticamente.

## 3. Registro

Entrada: `clientRequestId`, `customerId`, `amount`, `advanceDate`, `paymentMethodId`, `companyBankAccountId` **o**
`cashRegisterId`, `reference` (≤ 100), `reason` (≤ 500). Tenant, empresa, sucursal, moneda de la empresa y usuario salen
del contexto.

| Regla | Rechazo |
|---|---|
| Monto > 0 con la precisión monetaria fija; exactamente un destino | 422 |
| Fecha del anticipo no posterior al día de negocio de la empresa (evaluada después del replay) | 422 `VALIDATION_ERROR` |
| Socio de negocio del tenant (compartido por sus empresas), activo y con rol Cliente activo | 404 / 422 |
| Medio activo; efectivo físico → caja; transferencia (`DetailType = Transfer`) → cuenta bancaria; tarjeta, cheque, crédito y otros no se admiten | 404 / 422 |
| Referencia obligatoria si el medio la exige | 422 |
| Destino de la empresa y activo; su cuenta contable, de la empresa | 404 / 422 |
| Efectivo: turno abierto de esa caja y usuario titular; la caja puede ser de otra sucursal de la empresa | 422 |
| Empresa con modo contable decidido y fecha fuera de un período Closed/Locked | 422 |

En efectivo se registra en el turno un `ManualIncome` sin motivo con `ReferenceType = CustomerAdvance` (6) y
`ReferenceId` = movimiento `Received`, vinculado al anticipo; la transferencia no genera movimiento de caja. La referencia
visible en Caja se omite si no cabe (no se trunca).

Anticipo, movimiento, caja, auditoría, obligación contable y outbox se confirman en una transacción o no queda nada. El
asiento se intenta después del commit: una cuenta o regla inválida deja la obligación `Failed` reprocesable y el anticipo
vigente. El movimiento de caja nunca es fuente contable.

## 4. Aplicación a cuentas por cobrar

Entrada: `clientRequestId`, `effectiveDate` y `lines` (`receivableId`, `installmentId` opcional, `amount`), en el orden
que numera sus movimientos. No mueve dinero ni crea `Payment`, cobro o movimiento de caja: reduce cada CxC con
`SalesReceivable.RegisterCollection` ([CxC](receivables.md#aplicación-de-anticipos-de-cliente)).

| Regla (con anticipo y CxC bloqueados) | Rechazo |
|---|---|
| Anticipo y CxC en la empresa activa | 404 |
| Monto > 0 con la precisión monetaria fija; al menos una línea | 422 `VALIDATION_ERROR` |
| Anticipo vigente y Σ líneas ≤ disponible; saldo utilizable suficiente (§1.1) | 422 `DOMAIN_RULE_VIOLATION` |
| CxC del mismo cliente, no anulada; cuota de esa CxC con saldo suficiente | 422 |
| Varias líneas sobre una CxC o cuota: el acumulado no excede su saldo | 422 |
| Tras aplicar, Σ cobrado de las cuotas = `PaidAmount` (TA-06); una CxC sin cuotas o desalineada no admite anticipos | 422 |
| Empresa con modo contable decidido y fecha efectiva fuera de período Closed/Locked | 422 |
| Fecha efectiva no posterior al día de negocio de la empresa | 422 |
| Fecha efectiva no anterior a la fecha del anticipo ni al origen contable de cada CxC | 422 |
| Origen contable de cada CxC determinable | 422 |

**Cronología** ([ADR-052 §17](../decisions/ADR-052-customer-advances-v1-architecture.md#17-precisión-posterior-cronología-de-las-aplicaciones-aprobado-2026-11-27)):
el origen de una CxC de factura es `SalesInvoice.IssueDate`; el de una CxC de saldo inicial,
`Company.OpeningBalanceDate` (no la emisión del documento). Se evalúa después del replay, con los registros bloqueados.
Los cobros no tienen esta restricción.

Una línea inválida rechaza la operación completa. La CxC puede ser de otra sucursal de la empresa; cada movimiento guarda
la sucursal activa. Un movimiento, una auditoría y una obligación contable por línea, en una sola transacción.

### 4.1 Aplicación directa a una factura de venta

Ventas consume anticipos al **confirmar** una factura que los seleccionó
([Ventas](./sales.md#aplicación-de-anticipos-del-cliente-al-confirmar)); no hay endpoint propio en
Anticipos. Cada anticipo aplicado genera un movimiento `InvoiceApplication` con la factura destino
(`salesInvoiceId`), el importe, la sucursal, el usuario, el instante y como fecha efectiva la emisión de
la factura. Mismas reglas de disponibilidad, saldo utilizable (§1.1, con el lock de la devolución de
origen), precisión y cronología (no anterior a la fecha del anticipo ni posterior al día de negocio),
con el anticipo bloqueado dentro de la transacción de la confirmación; el anticipo y la factura son del
mismo tenant, empresa y cliente.

| Propiedad | Regla |
|---|---|
| Identidad | Una aplicación por factura y anticipo (índice único `uq_customer_advance_movements_invoice_application`); `ClientRequestId` = fila de la selección de la factura; varios anticipos por factura |
| Integridad referencial | FK compuesta `fk_customer_advance_movements_sales_invoice_scope` (factura del mismo tenant y empresa); un CHECK exige factura solo en la aplicación directa y su reverso |
| Sin CxC ni dinero | No crea ni reduce CxC (la CxC de la factura nace solo por la deuda comercial real), no crea `Payment` ni movimiento de caja o banco |
| Contabilidad | Sin obligación propia: el débito a `2.1.01.002` forma parte del hecho `Sales/InvoiceIssued` ([Accounting §28](accounting.md#28-anticipos-de-clientes-customer-advances-v1-ca-f2)) |
| Auditoría | `CustomerAdvanceAppliedToInvoiceEvent` → Entity Audit `AppliedToInvoice`, con la factura |

**Reverso.** Al anular la factura, cada aplicación se restituye con un movimiento
`ReversalOfInvoiceApplication` ligado a la original (`reversalOfMovementId`, una sola vez), por el mismo
importe, con motivo de la anulación, número de la factura como referencia y fecha efectiva el día de
negocio de la anulación. No exige saldo utilizable ni mueve dinero; su efecto contable es el reverso de
`Sales/InvoiceIssued` y se audita como `InvoiceApplicationReversed`. Las aplicaciones a CxC existentes
(§4) siguen operativas e independientes.

## 5. Reversa de una aplicación

Entrada: `clientRequestId`, `reason` (≤ 500) y `reference` (≤ 100), ambos obligatorios; `operationId` es el
identificador de la aplicación original (campo `operationId` de sus movimientos). Se revierte la operación completa: CxC,
cuotas e importes salen de los movimientos originales y la fecha efectiva es el día de negocio de la reversa. Un
movimiento compensatorio por línea restaura el anticipo y, con `SalesReceivable.ReverseCollection`, cada CxC. El asiento se
espeja por el reverso común (sin asiento, la obligación pendiente se cancela). No devuelve dinero.

Rechazo completo, sin efectos: operación inexistente (404); ya revertida; alguna CxC anulada, sin cobrado suficiente o con
cuotas que no cuadran (TA-06); período cerrado para la fecha de la reversa (422). Una devolución de venta posterior
conserva las cuotas y su cobrado ([CxC](./receivables.md#devolución-y-anulación)), por lo que la aplicación sigue
siendo reversible.

## 6. Devolución de dinero

Entrada: `clientRequestId`, `amount`, `effectiveDate`, `paymentMethodId`, `companyBankAccountId` **o**
`cashRegisterId`, `reference` (≤ 100) y `reason` (≤ 500), todos obligatorios. Devuelve hasta el saldo disponible y exige saldo utilizable (§1.1); lo
aplicado a CxC no se devuelve sin revertir antes la aplicación. Medio, destino y cuenta contable siguen las reglas del
registro (§3) y el destino puede ser distinto del ingreso. La fecha efectiva va de la fecha del anticipo al día de
negocio de la empresa y es la fecha contable.

En efectivo: turno abierto de esa caja, usuario titular y sin sobregiro; `ManualExpense` con
`ReferenceType = CustomerAdvance` y `ReferenceId` = transacción de devolución. La transferencia **solo se registra**: no
se ejecuta en el banco ni crea movimiento de caja. Se crean el movimiento `Refund`, su transacción, auditoría,
obligación `CustomerAdvanceRefunded` y outbox en una transacción.

## 7. Reversa de una devolución

Solo para una devolución que no llegó a ejecutarse y cuyo dinero sigue en la empresa. Entrada: `clientRequestId`,
`reason`, `reference` de la recuperación y `evidenceDate`, obligatorios. Importe, destino y medio salen de la
transacción original; la fecha contable es el día de negocio de la reversa (TA-07), nunca anterior a la devolución.
`evidenceDate` es trazabilidad, no fecha contable: entre la fecha de la devolución y el día de negocio (422). En efectivo: turno abierto de la caja original, titular, `ManualIncome` con la
misma referencia que el egreso. Genera `ReversalOfRefund`, la transacción compensatoria, restaura exactamente el
importe y espeja el asiento (sin asiento, cancela la obligación). Se rechaza si ya fue revertida o el anticipo está
cancelado. Una devolución entregada al cliente no se revierte: un reintegro es un nuevo anticipo. El sistema exige la
evidencia declarada; no puede comprobar que el dinero se haya recuperado.

## 8. Reversa del ingreso

Solo origen `Direct`, para un ingreso que realmente se deshizo. Entrada: `clientRequestId`, `reason`, `reference` y `evidenceDate`,
obligatorios; `evidenceDate` entre la fecha del ingreso y el día de negocio (422). Exige el anticipo vigente e íntegro (sin aplicaciones ni devoluciones vigentes); importe y destino salen
del ingreso. En efectivo: turno abierto de la caja original, titular, sin sobregiro y `ManualExpense` referido al
movimiento `Received`; en transferencia no hay movimiento de caja. Genera `IncomeReversed`, saldo cero, estado
`Cancelled`, y espeja el asiento (sin asiento, cancela la obligación).

## 9. Anulación administrativa

Solo origen `Direct`, para un registro cuyo dinero **nunca se recibió**. Entrada: `clientRequestId`, `reason`, `reference` de evidencia
y `moneyNotReceived = true`. Exige anticipo vigente, íntegro, **por transferencia** (uno en efectivo tiene movimiento
de caja y no es elegible) y sin asiento publicado: si lo hay, toda la operación se rechaza. Genera `SourceCancelled`,
saldo cero y estado `Cancelled`, y cancela la obligación `Pending`/`Failed`; sin asiento, caja ni banco.

**Destinos históricos.** Las reversas conservan el destino original, que la entrada no admite elegir, y no exigen que
siga activo; el espejo usa las cuentas del asiento original. En efectivo rigen turno abierto, titularidad y, en las
salidas, fondos.

**Período contable** (en §7 a §9): se exige período abierto para el espejo de un asiento publicado
([Accounting §7](accounting.md#7-reversos-fecha-efectiva-e-inmutabilidad)). Cancelar una obligación sin asiento —incluida
la anulación administrativa— no registra efecto contable y no la bloquea un período cerrado.

## 10. Idempotencia y concurrencia

Huella canónica V1 con el tipo de operación y solo los datos del usuario. Replay por tenant + empresa + clave, también
bajo el lock del anticipo y antes de reevaluar fechas, saldo o estado: misma huella → el mismo anticipo en su estado
vigente (201 en el registro, 200 en las demás); otra huella, operación o anticipo → 409; clave ya usada en otra empresa
del tenant → 409 sin datos de ella. Un rechazo no consume la clave. Barrera definitiva: índices únicos de la clave.
Entre operaciones que compiten por un anticipo gana la primera que lo bloquea y las demás se reevalúan. Orden de locks:
[backend.md](../architecture/backend.md#saldos-compartidos-lock-pesimista-antes-de-decidir-zh-collections-receivable-concurrency-01).

## 11. Pantallas

`/finance/customer-advances` (listado paginado y filtrado en el servidor por cliente, estado y sucursal autorizada;
registro) y `/finance/customer-advances/:id` (datos del ingreso, saldo del servidor, movimientos, devoluciones y las
acciones que permiten estado y permisos). En `/finance/receivables`, «Anticipos» (con `finance.view`) muestra el saldo
del cliente y las aplicaciones recibidas y permite aplicar; la reversa se hace en el detalle, sobre la operación
completa. Un cobro y una aplicación se muestran por separado. Toda operación se confirma antes de enviarse y reutiliza
su `clientRequestId` mientras los datos no cambien. El servidor decide saldos, cuotas, fechas y elegibilidad.

El listado presenta primero cliente (con origen, medio solo en el origen `Direct`, número de NC, referencia y acceso
al detalle), saldo disponible y estado, y después el saldo utilizable. El detalle destaca monto original, saldo
disponible (financiero), saldo utilizable y estado, ambos saldos tal como los entrega el servidor; un anticipo por
devolución con saldo no utilizable lo indica (NC pendiente). En el origen `Direct` muestra medio, destino y referencia;
en el origen `SalesReturn` no presenta medio ni destino, sino factura original, devolución y número de NC. El historial muestra el efecto de cada movimiento sobre el saldo del
anticipo (no sobre el dinero): suman `Received`, `SalesReturnCredit`, `ReversalOfApplication`, `ReversalOfInvoiceApplication` y `ReversalOfRefund`; restan los demás. Su columna «Documento» nombra la CxC, la factura de la
aplicación directa y de su reverso o la devolución de origen. No se calculan saldos históricos.

**Navegación documental.** Con `sales.view`, la factura (de origen, de la aplicación directa, de su reverso o de una
CxC) se nombra y enlaza a su detalle en Ventas solo si su consulta se resolvió; la devolución de origen se enlaza cuando
su factura se pudo consultar. Sin permiso o con la consulta denegada se indica «no disponible» y no hay enlace. Al
cambiar de anticipo no se conservan documentos del anterior. Aplicar y devolver toman como máximo el saldo utilizable: el selector de anticipos solo
ofrece los que tienen saldo utilizable, «Anticipos» en la CxC muestra el utilizable del cliente y el detalle solo
ofrece aplicar y devolver con saldo utilizable, y anular o revertir el ingreso solo en el origen `Direct`. La
confirmación incluye el saldo disponible y el resultante estimado.

Para aplicar y para nombrar documentos, la pantalla pide las CxC del cliente con el
[filtro `customerId`](./receivables.md#consulta-de-cxc), una página de 50 cada vez; las siguientes solo cuando el
usuario las solicita.

### Permisos por operación

El permiso de la operación lo exige el endpoint de Anticipos. Los selectores exigen el permiso de la API de su recurso y
la pantalla solo los consulta cuando se usan: sin permiso muestra la causa, nunca una lista que parezca sin datos. Nada
se concede automáticamente.

| Operación | Permiso de la operación | Permisos adicionales para usar la pantalla |
|---|---|---|
| Consulta (listado, detalle, historial) | `finance.view` | Ninguno. Opcionales para filtrar y nombrar: `masterdata.businesspartners.view`, `treasury.banks.accounts.view`, `caja.view`, `sales.view` |
| Registro por transferencia | `finance.customer-advances.create` | `finance.view`, `masterdata.businesspartners.view`, `treasury.banks.accounts.view` |
| Registro en efectivo | `finance.customer-advances.create` | `finance.view`, `masterdata.businesspartners.view`, `caja.view` y turno propio abierto en esa caja |
| Aplicación a CxC | `finance.customer-advances.apply` | `finance.view`, `sales.view` |
| Devolución por transferencia | `finance.customer-advances.refund` | `finance.view`, `treasury.banks.accounts.view` |
| Devolución en efectivo | `finance.customer-advances.refund` | `finance.view`, `caja.view` y turno propio abierto en esa caja |
| Reversa de una aplicación | `finance.customer-advances.reverse` | `finance.view`; `sales.view` solo muestra el número de documento |
| Reversa de una devolución | `finance.customer-advances.refund` | `finance.view`; hereda el destino (en efectivo exige turno propio abierto) |
| Reversa del ingreso | `finance.customer-advances.refund` | `finance.view`; hereda el destino (en efectivo exige turno propio abierto) |
| Anulación administrativa | `finance.customer-advances.reverse` | `finance.view` |

Medios de pago y sucursales autorizadas solo exigen sesión. Las sucursales son las activas de la empresa actual
autorizadas para la membresía (el operador global recibe todas las activas de esa empresa). Abrir el turno de caja es una
operación de Caja con `caja.open`.

## 12. Evidencia

`ERP.API.Tests/Integration/CustomerAdvanceApiTests`, `CustomerAdvanceApplicationApiTests` y
`CustomerAdvanceOpeningBalanceApiTests` (HTTP + PostgreSQL), `SalesInvoiceCustomerAdvanceApiTests` (aplicación directa a facturas: liquidación,
concurrencia, rollback, reintento, anulación y alcance),
`CustomerAdvanceProfileAccessHttpTests` (perfiles, selectores y sucursales de sesión), `ReceivableCustomerFilterApiTests`,
`CustomerAdvance*` en Domain, Application e Infrastructure y `CustomerAdvance*.test.tsx` en el frontend (API simulada).
La prueba operativa del propietario (ciclo bancario, 2026-11-27) y lo no ejecutado manualmente están en
[STATUS](../../STATUS.md).
