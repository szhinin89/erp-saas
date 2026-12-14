# Cuentas por pagar — SSOT funcional

## Propósito, alcance y fronteras

Fuente funcional única de obligaciones a proveedores, saldo, cuotas, pagos, política de pagos sin CxP,
anticipos por remanente, aplicaciones, reembolsos y reversas. Aplica la
[jerarquía global](../../CLAUDE.md#jerarquía-documental) y la [política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

El ciclo comercial de origen pertenece a [Compras](./purchases.md) y [Gastos](./expenses.md);
la carga inicial a [Carga inicial](./initial-load.md). Contabilidad conserva toda
autoridad sobre posting, períodos y reversos ([Accounting](./accounting.md#10-integración-y-matriz-de-atomicidad)).
Destinos, turnos y disponibilidad: [Caja y bancos](./cash-banks.md). Precisión y tiempo:
[data-standards.md](../architecture/data-standards.md); seguridad transversal: [security.md](../security/security.md).
Fiscalidad y retenciones: [SRI](../sri/README.md) y [Retenciones](./retentions.md).
Esta SSOT no modifica CxC ni comparte con ella sus agregados de pago.

## Modelo de dominio y origen de obligaciones

| Agregado | Responsabilidad |
|---|---|
| `AccountsPayable` / `AccountsPayableInstallment` | Obligación genérica, documento y tipo de origen, proveedor, fechas y cuotas; única fuente viva de saldo para Compras y Gastos. |
| `SupplierPayment` | Pago confirmado en una sola operación, sin borrador, con sucursal de origen, fecha, número de sistema y recibo opcional. |
| Líneas de medio, aplicación y distribución | `SupplierPaymentMethodLine`: fuente financiera; `SupplierPaymentApplicationLine`: cuota e importe; allocations: cobertura medio ↔ aplicación. |
| `SupplierCredit` / `SupplierCreditMovement` | Libro único de saldo a favor del proveedor, compartido por devolución y anticipo de pago; origen exclusivo, moneda y movimientos inmutables compensados por otros movimientos. |
| `SupplierCreditRefundTransaction` | Evidencia financiera de ingreso por reembolso y de su reversa, destino, fecha, referencia y vínculo al crédito. |

Las obligaciones proceden de compra confirmada, gasto confirmado o saldo inicial IL-6. Los cronogramas
pertenecen a cada documento y se copian como cuotas: número, vencimiento e importe. No se recalculan
documentos confirmados al editar el catálogo/default ([ADR-033](../decisions/ADR-033-payment-term-ssot-and-document-schedules.md),
[Backend](../architecture/backend.md#condiciones-de-pago-y-cronogramas)).
`IAccountsPayableService` evita duplicar el origen por `(TenantId, CompanyId, OriginType, OriginId)`;
`StageFromOriginAsync` incorpora la obligación al guardado/transacción del documento llamador.
La API de CxP es de lectura; la existencia de un origen `Manual` en el modelo no implica una operación
manual pública ni que todos los tipos sean destinos admitidos para créditos.

Las lecturas de CxP/pagos son de empresa. Registrar un pago exige sucursal activa como trazabilidad de
origen, sin limitar las obligaciones a esa sucursal; efectivo conserva además el control real del turno.
Tenant, empresa y sucursal no se aceptan desde el cuerpo de registro.

## Cuentas por pagar — saldo pendiente vigente

`AccountsPayableInstallment.OutstandingAmount` representa el saldo pendiente vigente: una cuota
`Cancelled` devuelve cero; las cuotas activas restan de `Amount` los pagos, retenciones y créditos
aplicados. `AccountsPayable.OutstandingAmount` suma exclusivamente los getters de sus cuotas;
no existe un acumulador persistido de cabecera. Anular conserva los importes originales, aplicaciones,
identificadores y vencimientos, y marca cabecera y cuotas `Cancelled`; no simula un pago.
Listado y detalle exponen ese saldo, incluso al consultar anuladas. Las consultas SQL/LINQ que
proyectan la fórmula respetan también el estado de la cuota. Cartera pendiente/vencida y selectores
operativos excluyen obligaciones anuladas; pagos y créditos siguen rechazándolas en servidor.
Este contrato no modifica CxC ni la reversión de asientos publicados ([Contabilidad](./accounting.md)).

Cabecera y cuotas utilizan `Pending`, `PartiallyPaid`, `Paid`, `Cancelled`; el dominio recalcula el estado
desde sus aplicaciones vigentes. Una obligación anulada no se presenta como pagada por tener saldo cero.
Listado/detalle incluyen cuotas, vencimientos y datos del origen; permiten filtros por proveedor, origen,
estado, vencimientos y búsqueda, con paginación en servidor.

## Registrar un pago

El registro recibe proveedor, fecha de pago, total, medios, aplicaciones a cuotas, distribución entre
medios y aplicaciones, recibo opcional, confirmación de remanente e intención `ClientRequestId`.

- El total es positivo y coincide exactamente con la suma de medios. Aplicaciones positivas no pueden
  superar el total ni el pendiente de cada cuota; se rechazan cuotas pagadas/anuladas, sin saldo,
  de otro proveedor o fuera de la empresa. Un pago puede cubrir varias obligaciones del mismo proveedor.
- Cada aplicación debe quedar cubierta al 100% por allocations; ningún medio se distribuye por encima
  de su monto. Índices de líneas inválidos o importes fuera de precisión se rechazan; no se ajustan
  importes para forzar el cuadre ([data-standards.md](../architecture/data-standards.md)).
- El catálogo `PaymentMethod` decide el destino: Crédito está prohibido; efectivo físico exige caja;
  los demás medios exigen cuenta bancaria. Exactamente uno de los destinos debe informarse por línea.
  Destino de empresa existente/activo y requisitos contables conservan sus validaciones canónicas.
- Una fuente bancaria requiere `TransactionDate` explícita, nunca completada con `PaymentDate`;
  está prohibida en fuentes de caja. Si el medio exige referencia, se requiere operación bancaria
  o número de cheque según su tipo. No se crea un movimiento bancario operativo por inferencia.
- Efectivo exige sesión abierta de la caja, controlada por el ejecutor, de la sucursal activa. Las líneas
  se acumulan por caja para validar disponible bajo lock; sin override. El pago crea `SupplierPayment`
  en Caja y enlaza sesión/movimiento a su línea, sin una segunda contabilización desde ese movimiento.
- Si cualquier validación o persistencia falla, no quedan pago, aplicaciones, movimiento ni anticipo
  parciales. La obligación contable durable comparte el núcleo; el procesamiento posterior conserva
  [Accounting](./accounting.md#19-integraciones-durables-accounting-continuity-04).

## Remanente no aplicado y anticipo de proveedor

Se preserva [ADR-035](../decisions/ADR-035-supplier-payment-unapplied-advance.md):
`AppliedAmount` y `UnappliedAmount` se derivan de las líneas, no se persisten como acumuladores.
Si Σ aplicaciones < total, `ConfirmUnappliedAmount` debe ser `true`; Application lo exige antes
de abrir la transacción y dominio lo revalida. El remanente crea un `SupplierCredit` por exactamente
ese importe, en la misma transacción. No existe otro agregado `SupplierAdvance` ni un libro paralelo.

Cero aplicaciones solo se permite con `payables.allow_supplier_payment_without_payable`, default `false`,
resuelta por `IOperationalPreferencesResolver` en el grupo Payables. La política no gobierna el sobrepago
cuando ya hay aplicaciones. `GET /api/v1/supplier-payments/policy` permite al formulario consultar la regla
con `supplier-payments.create`, sin requerir `settings.operations.view`; el servidor vuelve a aplicarla.

El crédito tiene exactamente un origen: `SourcePurchaseReturnId` XOR `SourceSupplierPaymentId`,
con guard de dominio, CHECK e índice único filtrado por pago. `SourceType` es derivado. La parte no
distribuida de cada medio (`Amount − Σ allocations del medio`) identifica cómo se financió el anticipo;
no se agrega otro registro de distribución. Su tratamiento contable pertenece a Accounting.

## Aplicaciones y reembolsos del saldo a favor

El saldo de `SupplierCredit` es la suma de movimientos: aplicación a CxP, reembolso, sus reversas y
movimientos de sistema de cancelación del origen. Las consultas ofrecen origen generalizado, documento
de origen, saldo, indicador abierto/cerrado e historial; se filtran por proveedor, origen y saldo abierto.
El comando exitoso de aplicación/reversa devuelve el mismo detalle enriquecido de la consulta.

Aplicar exige crédito disponible, CxP no anulada del mismo proveedor, empresa y moneda, e importe
positivo dentro de ambos saldos. El destino puede ser compra, gasto o saldo inicial; `Manual` y otros
orígenes se rechazan. `TargetPurchasePayableId` es el nombre vigente del contrato, aunque identifica
la CxP genérica. La aplicación reduce la CxP, sin nuevo dinero. Su reversa registra otro movimiento,
valida el destino real del original y rechaza CxP anulada; no edita ni borra el original.

Reembolsar un crédito de proveedor representa **dinero que el proveedor devuelve a la empresa**.
Exige exactamente cuenta bancaria o caja, destino activo de la empresa, moneda compatible, medio
activo coherente con el destino y referencia cuando la exige. Efectivo requiere turno abierto
controlado por el usuario y genera ingreso de caja; banco conserva la evidencia financiera sin
inventar un libro bancario operativo. Monto dentro del saldo y fecha efectiva se revalidan en servidor.

Reversar reembolso exige transacción original de ingreso, no ya revertida, motivo y fecha efectiva.
Registra movimiento compensatorio y, si fue efectivo, exige que exista la sesión original y un turno abierto de **esa caja**,
controlado por el usuario; no exige que siga abierto el mismo turno histórico. La reversa hereda
destino, cuenta, método, importe y moneda congelados, sin revalidar su configuración vigente. La ruta
admite Id del movimiento de reembolso o de su transacción. Se conserva el vínculo a transacción/movimiento original. La referencia
visible de Caja nunca se trunca: si no cabe, se omite y se resuelve completa por el Id de transacción.
Integración contable y sus límites: [Accounting](./accounting.md).

## Reversa del pago

Solo `Confirmed` puede pasar a `Reversed`, una sola vez, con motivo. Es corrección documental de un
pago erróneo, no devolución de dinero. Restituye cuotas, mantiene las líneas originales y registra
actor/instante/motivos. Con efectivo exige `CashNotDeliveredConfirmed`; el ingreso compensatorio
solo procede en el turno original abierto, controlado por el usuario y de la sucursal activa.
Con banco exige `BankReversalReason`. El gate de período y reversión del asiento pertenecen a Accounting.

Si el pago creó anticipo, debe seguir íntegro (`AvailableAmount == OriginalAmount`, `IsIntact`).
Se bloquea el crédito antes de caja, se cancela mediante `SourcePaymentReversed` y queda saldo cero,
sin borrarlo. Un crédito aplicado o reembolsado impide la reversa mientras no se restauren sus efectos.
Pago, cuotas, crédito, compensaciones y reversión contable conservan la transacción de todo o nada.

## Concurrencia e idempotencia

| Flujo | Protección efectiva |
|---|---|
| Registro directo de pago | Clave de intención y huella del snapshot canónico; índice único Tenant + ClientRequestId. Misma clave/payload devuelve pago original (201), distinta huella responde 409; un fallo previo no consume la clave. |
| Dos pagos distintos sobre cuotas | Token `xmin` de `AccountsPayable`; conflicto al guardar rechaza y revierte todo, sin perder saldo. No se afirma un lock pesimista de cuota que este flujo no toma. |
| Efectivo de pago | Sesiones `FOR UPDATE` en orden de CashRegisterId antes de decidir disponible, retenidas hasta commit. |
| Aplicación/reversa de crédito | Lock A del origen destino → Lock B de SupplierCredit. Compra usa advisory financiero; gasto y saldo inicial usan `xmin` de CxP. Después se recargan y revalidan saldos/estado. |
| Reembolso/reversa de crédito | Lock B → destino/cuenta contable cuando corresponde (`FOR SHARE`) → sesión de efectivo `FOR UPDATE`; revalidación y persistencia atómicas. |
| Reversa de pago con anticipo | Lock B del crédito antes de sesiones de Caja; concurrencia del pago/CxP se valida al persistir. |

La convención técnica común está en [Backend](../architecture/backend.md#idempotencia-de-comandos-financieros-creadores-de-dinero-zh-financial-command-idempotency-01).
Los comandos de `SupplierCreditController` exigen `ClientRequestId`, pero conservan su contrato específico:
misma intención devuelve lo registrado; payload distinto o colisión conservadora responde **422**, no 409.
Aplicación/reversa devuelve 200 con detalle enriquecido; reembolso/reversa devuelve 200 con transacción.
No se uniforman estas respuestas por documentación. Las solicitudes de efectivo y su replay de entrega
pertenecen a [Caja](./cash-banks.md#solicitudes-de-efectivo) y ejecutan el mismo `SupplierPaymentRegistrar`.

## Permisos, implementación responsable y referencias API

Las rutas orientan; contratos Application/controllers y OpenAPI son la autoridad de payloads/respuestas
([registro API](../integration/contracts.md)).

| API y permiso | Responsable |
|---|---|
| `GET /api/v1/payables`, `GET /api/v1/payables/{id}`: `payables.view` | [PayablesController](../../backend/src/ERP.API/Controllers/PayablesController.cs), [AccountsPayableQueryUseCases](../../backend/src/ERP.Application/Modules/Payables/UseCases/AccountsPayableQueryUseCases.cs) |
| `/api/v1/supplier-payments`: POST y GET `policy`, `supplier-payments.create`; GET listado/detalle, `supplier-payments.view`; POST `{id}/reverse`, `supplier-payments.reverse` | [SupplierPaymentsController](../../backend/src/ERP.API/Controllers/SupplierPaymentsController.cs), [SupplierPaymentRegistrar](../../backend/src/ERP.Application/Modules/Payables/Services/SupplierPaymentRegistrar.cs), [ReverseSupplierPaymentUseCases](../../backend/src/ERP.Application/Modules/Payables/UseCases/ReverseSupplierPaymentUseCases.cs) |
| `/api/v1/finance/supplier-credits`: GET listado/detalle, `finance.view`; POST `{id}/apply`, `apply/{movementId}/reverse`, `refund`, `refund/{movementId}/reverse`, `finance.update` | [SupplierCreditController](../../backend/src/ERP.API/Controllers/SupplierCreditController.cs), [casos de Finance](../../backend/src/ERP.Application/Modules/Finance/UseCases), [SupplierCreditPayableTarget](../../backend/src/ERP.Application/Modules/Finance/UseCases/SupplierCreditPayableTarget.cs) |
| Creación interna desde origen | [CreateAccountsPayableFromOrigin](../../backend/src/ERP.Application/Modules/Payables/UseCases/CreateAccountsPayableFromOrigin.cs) |

## Evidencias y limitaciones

Se conservan [pagos a proveedor](../evidence/supplier-payments-e2e-01/README.md),
[Compras/CxP](../evidence/purchases-payables-e2e-01/README.md),
[reversa/anulación](../evidence/payables-reversal-cancel-e2e-01/README.md) y
[cierre Compras/Gastos/CxP](../evidence/closeouts/purchases-expenses-payables-closeout.md).
Cobertura existente: [FinancialCommandIdempotencyTests](../../backend/src/ERP.API.Tests/Integration/FinancialCommandIdempotencyTests.cs),
[PayablesControllerTests](../../backend/src/ERP.API.Tests/Payables/PayablesControllerTests.cs),
[SupplierPaymentsControllerTests](../../backend/src/ERP.API.Tests/Payables/SupplierPaymentsControllerTests.cs),
[SupplierCreditControllerTests](../../backend/src/ERP.API.Tests/Finance/SupplierCreditControllerTests.cs).
Cada evidencia conserva su alcance/fecha; no acredita nuevas pruebas funcionales en esta tarea.

No hay borrador ni edición de un pago confirmado, ni endpoint de escritura de obligaciones en
`PayablesController`. El reembolso de crédito no es reversa de pago ni recuperación automática de dinero
ya entregado. La existencia de un destino bancario no implica conciliación bancaria implementada.
Las aceptaciones, restricciones y preparación de producción conservan [STATUS](../../STATUS.md).
