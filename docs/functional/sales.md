# Ventas — SSOT funcional

## Propósito, alcance y autoridad

Fuente única del comportamiento comercial de Ventas: POS, facturas, precios y descuentos aplicados,
contexto operativo, autorización, anulación, devoluciones y reembolsos. Describe el producto vigente bajo
[CLAUDE.md](../../CLAUDE.md#jerarquía-documental) y la [política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

| Materia relacionada | Autoridad |
|---|---|
| Órdenes de Pedido y protección comercial de la factura vinculada | [sales-orders.md](./sales-orders.md) |
| Obligaciones, cuotas, cobros y movimientos de CxC | [receivables.md](./receivables.md) |
| Turno, efectivo y destinos bancarios | [cash-banks.md](./cash-banks.md) |
| Naturaleza del ítem; stock, valoración, costos y obligaciones de costo | [items.md](./items.md), [inventory.md](./inventory.md) |
| Posting, reversos y continuidad contable | [accounting.md](./accounting.md#10-integración-y-matriz-de-atomicidad) |
| Precisión y fechas; seguridad y aislamiento | [data-standards.md](../architecture/data-standards.md), [security.md](../security/security.md) |
| Fiscalidad, emisión electrónica y RIDE | [SRI](../sri/README.md), [RIDE](../architecture/backend.md#ride) |
| Contratos API y transporte | [Contratos](../integration/contracts.md), controllers y OpenAPI efectivos |

Las decisiones [ADR-031](../decisions/ADR-031-credit-note-v1-activation.md),
[ADR-033](../decisions/ADR-033-payment-term-ssot-and-document-schedules.md),
[ADR-041](../decisions/ADR-041-negative-sale-inventory-cost-obligations.md) y
[ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md) conservan su alcance y justificación;
esta SSOT no las reinterpreta ni amplía.

## Modelo de dominio y contexto operativo

- `SalesInvoice` contiene cliente y datos comerciales/fiscales de origen, fecha de emisión, líneas,
  pagos (`SalesInvoicePayment`), cronograma (`SalesPaymentSchedule`), sesión de caja y snapshots de emisión.
  Los importes autorizados congelan el documento; el cliente vigente no sustituye su snapshot.
- `SalesInvoiceDetail` identifica ítem, presentación, factor, cantidad capturada y en unidad base,
  bodega cuando aplica, precio, descuento e impuestos. Conversión y valores exactos/declarados
  obedecen exclusivamente a [data-standards.md](../architecture/data-standards.md).
- `SalesReturn` referencia una factura; sus detalles apuntan a las líneas originales y sus
  `SalesReturnRefundAllocation` expresan los destinos liquidados del total (crédito CxC y anticipo del cliente).
- El contexto autenticado aporta tenant, empresa, sucursal y actor. Crear exige turno abierto del usuario;
  punto y tipo de emisión provienen del servidor, no del cuerpo. La bodega informada debe pertenecer a
  la sucursal activa y ser admisible para la naturaleza del ítem.
- `invoice-defaults` propone configuración y advertencias; `runtime-context` reúne defaults y política
  fiscal de Consumidor Final. Son lecturas de apoyo: las escrituras revalidan sus requisitos.
- Al iniciar o reiniciar el formulario (incluida «Nueva venta»), la bodega seleccionada prioriza la caja,
  luego el default de sucursal resuelto por backend y, sin ambos, queda vacía. Esta misma referencia
  determina los cambios pendientes por selección manual; reiniciar descarta la selección anterior.
  Se conservan las advertencias existentes y la selección por línea para ventas multibodega.
- El encabezado POS usa la caja abierta para una venta nueva o de esa sesión. Para una factura de otra
  sesión usa su número definitivo para establecimiento/punto; no le atribuye la caja actual. Un borrador
  de otra sesión sin número definitivo no inventa esos códigos (`salesOperationalContext.ts`).
- Incorporación de productos (SALES-INDEPENDENT-LINES-01): junto al buscador, «Normal» (predeterminado)
  consolida el reescaneo en la línea compatible (`findMergeableLineIndex`: mismo ítem, precio, IVA/ICE,
  bodega y presentación, sin descuento). «Nueva línea» omite esa consolidación solo en la siguiente
  incorporación **exitosa** —escaneo, código digitado o resultado del buscador— por el mismo
  `addLineWithItem` (precio, impuestos y bodega sin cambios) y vuelve a «Normal». Un rechazo (sin bodega,
  precio no resuelto, búsqueda sin resultados o respuesta obsoleta) lo conserva; ante incorporaciones
  concurrentes solo una lo consume. F4 alterna el modo (no desde otros campos editables, salvo el
  buscador); Escape cierra primero los resultados y luego cancela «Nueva línea»; «Nueva venta», limpiar o
  abrir otra factura restablecen «Normal». Es estado de UI: no se persiste ni cambia contratos. Las
  líneas resultantes se editan, guardan, recuperan y devuelven por separado (cada devolución referencia
  su línea original).
- Checkout de cobro (ZH-COLLECTION-01 C03): «Cobrar (F8)» abre `SalesCheckoutModal` (sobre
  `ZHCollectionModal`) antes de completar el cobro. Lo bloquean solo los `emitBlockers` previos: todos
  salvo el cobro y la configuración que depende de las formas de cobro elegidas (la misma regla evaluada
  sin cobros, `configBlocksBeforeCollection`); con líneas observadas lleva a la primera. F8 no actúa con
  el foco en un control editable ni con el checkout abierto. Allí se capturan condición de pago,
  anticipos, efectivo, referencias (tarjeta, transferencia, cheque) y cuotas como vistas internas de un
  único modal; Escape regresa de la vista interna sin aplicarla o, desde el resumen, vuelve a productos
  conservando los cobros. El resumen reúne el del confirmador anterior (importes, ICE/IRBPNR declarados,
  advertencia de Consumidor Final) con lo aplicado, efectivo recibido y vuelto; anticipos y crédito se
  rotulan aparte, nunca como dinero recibido. «Confirmar cobro y emitir» (o Enter en «Efectivo
  recibido») es la única confirmación: exige `canEmit` vigente e invoca `confirmIssue` (persistencia,
  autorización y bloqueo de doble emisión sin cambios). Abrir o cerrar el checkout no persiste ni
  autoriza. Durante el procesamiento y el resultado se muestra solo `SalesIssueModal`; un error de
  guardado o autorización devuelve al checkout con los datos conservados, y las líneas observadas por el
  servidor regresan a productos. La factura emitida muestra sus cobros en modo consulta en el lateral.
  El total a cobrar se destaca una sola vez en el resumen; «Detalle fiscal y cliente» despliega
  los importes fiscales completos. Las advertencias y errores permanecen fuera del desplegable.
  «Exacto» captura explícitamente `collection.cashApplied` mediante el mismo callback, formato
  monetario y foco de los montos rápidos; respeta multipagos y anticipos y no registra efectivo
  recibido automáticamente. El importe asignado a efectivo se rotula aparte del dinero recibido.
  Los montos rápidos (`quickTenderAmounts`) sugieren hasta tres importes únicos, ascendentes y
  estrictamente superiores al efectivo asignado. Según la escala, priorizan en este orden el redondeo
  cercano, las monedas o billetes reales que por sí solos cubren el importe y las combinaciones
  redondas: menos de $1, monedas de $0.05 a $1, billete de $5 y dos monedas de $1; de $1 a menos de
  $5, redondeo a $0.50 y $1 y billetes de $5, $10 y $20; de $5 a menos de $20, redondeo a $1 y $5 y
  billetes de $10 a $100; de $20 a menos de $100, redondeo a $5 y $10 y billetes de $50 y $100;
  desde $100, redondeo a $10 y combinaciones de billetes de $50 y $100. Si la escala ofrece menos
  importes, se muestran menos, sin completar el cupo. Se calculan con aritmética decimal exacta y
  solo sugieren: el ingreso manual y «Exacto» se mantienen.
- Espacio de trabajo (SALES-POS-WORKSPACE-01): «Punto de venta» (`/sales`) es solo la captura y
  consulta del documento en curso; su cabecera muestra el título operativo y «Consultar factura», sin
  pestañas, y al iniciar no consulta el historial. «Facturas de venta» (`/sales/invoices`) es el listado
  administrativo: `GET /api/v1/sales` paginado por el servidor (`total`/`page`/`pageSize`), búsqueda y
  estado comercial (cambiar un filtro vuelve a la página 1), estados comercial y SRI separados, y
  distingue carga, error y ausencia de resultados; solo se aplica la respuesta de la consulta más
  reciente. Reabrir una factura o reintentar un borrador navega a `/sales?invoiceId=`, la misma entrada
  que usan Kardex y Pedidos. El cliente predeterminado (el de la caja o, en su defecto, Consumidor Final) y su
  condición de pago se aplican solo a una venta nueva: ninguna respuesta pendiente sustituye el cliente de un
  documento abierto ni el que eligió el usuario; al abrir un documento, la configuración solo completa el tipo de
  documento y la forma de pago SRI que este no traiga. Kardex se ofrece para facturas `Authorized` y el RIDE solo para
  `Authorized` electrónicas (snapshot de cada fila). «Consultar factura» abre ese mismo listado en un
  modal de solo lectura: consulta al abrir, el detalle se lee con `GET /api/v1/sales/{id}` y muestra
  cliente, documento, líneas, importes, impuestos, descuentos, cobros, anticipos, cuotas y estados
  persistidos sin recalcular; ofrece Ver/Descargar RIDE bajo la misma condición. No reinicia, hidrata
  ni modifica la venta activa (cliente, productos, cantidades, precios, descuentos, bodegas,
  anticipos, cobros y cronograma), descarta respuestas pendientes al cerrar o cambiar de factura,
  suspende F2, F4 y F8 mientras está abierto (Escape solo lo cierra, devolviendo el foco a «Consultar
  factura», sin actuar sobre el formulario); al cerrarse los atajos recuperan su comportamiento. Tras
  una anulación confirmada el POS navega al listado (sujeto a la protección de cambios sin guardar);
  si falla, el documento permanece abierto con su aviso de error.

## Operaciones y estados de factura

| Operación | Precondiciones y resultado |
|---|---|
| Crear borrador | Cliente existente, activo y con rol Cliente; líneas y pagos válidos; caja/punto utilizables. Número provisional `DRAFT-…`. No consume secuencial definitivo ni genera stock, CxC o posting. |
| Editar | Solo `Draft`; reemplaza cliente, fecha, líneas, pagos y cronograma de forma atómica. Ruta y cuerpo deben coincidir. Cambiar condición regenera el cronograma y descarta su personalización anterior. |
| Aplicar descuento | Solo `Draft`; aplica el porcentaje a todas las líneas y recalcula desde la configuración tributaria vigente. |
| Autorizar | `Draft` → `Authorized` (UI: Confirmada). Repetir sobre `Authorized` devuelve el estado vigente sin duplicar efectos; `Cancelled` se rechaza. |
| Anular | Solo `Authorized`, con motivo, sujeto a los caminos excluyentes detallados abajo; termina en `Cancelled`. |
| Consultar/imprimir | Detalle y tirilla acotados a sucursal activa; tirilla solo de `Authorized`. El listado exige sucursal activa autorizada, pero consulta la empresa sin restringirse a esa sucursal. |
| Reportar | Fechas de negocio, por defecto hoy de la empresa. Las filas incluyen todos los estados; los totales suman únicamente facturas autorizadas. |

Antes de autorizar se comprueban condición activa, fecha no futura ni anterior a 90 días respecto a hoy
de la empresa, códigos tributarios, consistencia de cobros/condición, política fiscal de Consumidor Final,
ítems de empresa, bodegas, disponibilidad cuando la política la exige y requisitos de emisión efectivos.
La venta sin existencia solo opera bajo su política vigente; no permite inventar costo ni inferirlo del precio
([Inventario](./inventory.md), ADR-041).

**Existencias acumuladas (SALES-STOCK-ACCUMULATED-PRECHECK-01).** La disponibilidad es del producto en
la bodega. Antes de anticipos, secuencial y demás efectos, `AuthorizeSalesUseCases` agrupa las líneas sujetas a
`SaleStockPolicy.RequiresAvailableStock` por (ítem, bodega), suma exactamente sus `QuantityInBaseUom`
(cualquier precio, descuento, presentación o modo de incorporación) y la compara, con una sola lectura por
grupo, contra `AvailableQuantity` (existencias menos reservas; sin registro de stock = 0). Un faltante
rechaza la autorización sin efectos, identificando la línea, la bodega, lo disponible y la demanda
acumulada en texto decimal canónico. El Kardex conserva un movimiento por línea (`sourceDocLineId`). El
POS anticipa el mismo criterio (`accumulatedStockShortages`, `salesCalc.ts`): un único resultado alimenta
las incidencias de línea, el bloqueo de emisión y el aviso de cada fila del grupo; sin disponibilidad, sin
cantidad base vigente del servidor (ADR-053 §21) o con snapshots distintos en el grupo no estima ni
bloquea. El buscador entrega la disponibilidad desde el lector único de Inventario (sin registro = 0) y
cada fila la presenta con `ZHStockAvailability` ([Inventario § Lectura de disponibilidad](./inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01)),
sin consultas adicionales por escaneo. Un rechazo de stock del servidor marca todo el grupo y caduca al cambiar, entrar o salir
cualquiera de sus líneas. El snapshot de disponibilidad es único por grupo (`useSalesPage`): el dato
del servidor —buscador al incorporar (Normal o Nueva línea), selector de bodega de la línea o consulta
oficial por producto al reabrir un borrador o cambiar la bodega general (una consulta por producto por
carga, distribuida por bodega)— se aplica a todas las líneas del grupo; cambiar de bodega sin dato
válido deja la línea sin snapshot, nunca con el de otra bodega. Una respuesta anterior a un dato más
reciente del grupo, o de otra factura, se descarta; si la consulta falla no se fabrican existencias.

La autorización asigna secuencial, congela líneas/totales, registra salidas de inventario y CxC por el saldo
legítimo, y registra la obligación contable durable en el núcleo transaccional. Caja integra los cobros físicos
a través de `SalesInvoiceAuthorizedHandler`, por `Amount`, no por efectivo entregado. El procesamiento contable
y sus fallos conservan [Accounting](./accounting.md#19-integraciones-durables-accounting-continuity-04).
La estrategia física/electrónica se ejecuta después del commit; un fallo de emisión no desautoriza la venta
ni repite sus efectos, y se informa mediante `electronicIssueError`.

## Precios y descuentos

El POS consume `IPricingResolver` para el precio del ítem/cliente en la presentación de la línea: su precio
propio, de lista o general, o el proporcional a la unidad base si no lo tiene ([precedencia](../decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-29--resolución-por-presentación-pricing-presentations-01-f2)).
Cero es un precio válido y un precio inactivo no participa. El cliente no convierte precios por su cuenta. `preview-repricing` compara en lote precios del cliente anterior y nuevo, sin persistir cambios;
distingue presentaciones y omite ítems sin precio resoluble. La cotización de precio unitario admite precio
sin impuestos o total objetivo (excluyentes), no modifica el maestro y señala si el objetivo es representable.

Los descuentos manuales de línea y globales están sujetos a `sales.pos.allow_manual_discount` y
`max_discount_percent`; cero no queda bloqueado por deshabilitar descuentos. Un máximo positivo limita
el porcentaje; el rango es 0–100. El descuento por pricing ya forma parte del precio resuelto y no es el
porcentaje manual. El piso de precio del ítem es una validación distinta: `PriceFloorError` comprueba el
precio contra el precio resuelto y `MaxDiscountPercent` del producto. La referencia es el precio propio de la
presentación o, sin él, el de la unidad base escalado a ella. Es la misma regla de
[Pedidos](sales-orders.md#4-reglas-de-línea-y-cálculo), también para las facturas que nacen de uno.
Todas las entradas respetan la precisión publicada; no se redondea una entrada inválida para aceptarla.

## Condición de pago y liquidación

Catálogo y defaults compartidos: [Backend](../architecture/backend.md#condiciones-de-pago-y-cronogramas).

**Condición efectiva de Facturación (SALES-PAYMENT-CONDITION-01).** En ventas directas,
la condición habitual del cliente propone el plazo, sin obligar a comprar a crédito.
Al crear o editar el borrador, `SalesSettlementPolicy` determina el saldo excluyendo el
método Crédito de los pagos reales. Si está totalmente cubierto, se congela el snapshot
Contado resuelto por `ISalesCreditRequirementPolicy.GetCashFallbackAsync` (código oficial,
activo), sin cuotas ni vencimiento pendiente. Una condición explícita inexistente o inactiva
se rechaza incluso si el pago es completo y aunque su ID coincida con el snapshot anterior.
Con saldo, el plazo de crédito y las cuotas se conservan por ese saldo; al volver de pago
completo a parcial se puede seleccionar una condición activa, o recuperar el default de
crédito del cliente si no se envió condición explícita. La ficha del cliente no se modifica.
La UI conserva esa selección durante la edición y muestra Contado efectivo cuando todos los
pagos son inmediatos y cuadran; la autoridad del snapshot permanece en backend.

Autorizar conserva `SalesPaymentModality` y el rechazo de combinaciones inconsistentes:
Crédito como medio nunca se trata como dinero recibido ni se autoriza sin CxC legítima.
Un borrador previo con snapshot inconsistente debe guardarse antes de autorizar; la UI lo
hace en el flujo de emisión. Consumidor Final mantiene sus restricciones. CxC y cuotas:
[receivables.md](./receivables.md); destinos reales del cobro y contabilización:
[accounting.md §10](./accounting.md#10-integración-y-matriz-de-atomicidad).

**Excepción protegida de Pedidos:** una factura vinculada no normaliza automáticamente su
condición comercial congelada; conserva los guards y rechazos de
[sales-orders.md §7](./sales-orders.md#7-protección-comercial). Pagar totalmente con medios
inmediatos una factura de pedido con condición Crédito sigue siendo incompatible: admitirlo
requiere una decisión específica del propietario sobre ese contrato, fuera de esta corrección.

### Aplicación de anticipos del cliente al confirmar

La liquidación de una factura tiene tres componentes y una sola fórmula (`SalesSettlementPolicy`):
**total = cobros reales + anticipos aplicados + deuda comercial**. Los anticipos del cliente
([Anticipos](./customer-advances.md)) se seleccionan en el borrador como componente propio
(`advanceApplications`: anticipo e importe), independiente de las formas de cobro; aplicarlos es
opcional, ninguno se preselecciona y una factura puede usar varios, parcial o totalmente.

| Momento | Regla |
|---|---|
| Borrador (crear o editar) | Importes positivos con la precisión monetaria, sin anticipos repetidos, del cliente de la factura y de la empresa activa (otro → 422; inexistente o fuera de alcance → 404), dentro del saldo utilizable vigente; anticipos + cobros reales ≤ total. No reserva ni consume saldo. En la edición, una lista (incluso vacía) reemplaza la selección y su ausencia la conserva; cambiar de cliente la descarta |
| Confirmación | Revalida todo bajo los locks (abajo); consume cada anticipo con una aplicación directa cuya fecha efectiva es la emisión de la factura (no anterior a la fecha del anticipo ni posterior al día de negocio) |
| CxC | Solo por la deuda comercial real (pago con método Crédito); una factura cubierta con cobros y anticipos no genera CxC ni cronograma |
| Caja y bancos | Solo los cobros reales; el consumo de anticipos no genera ingresos de caja ni de bancos |
| Consumidor Final, modalidad y crédito | Mismas reglas vigentes |

Una factura cubierta por completo con anticipos no necesita formas de cobro. Pedidos e
integraciones que crean facturas sin anticipos conservan su contrato.

**Forma de pago SRI de los anticipos.** Se configura por empresa en Configuración → Empresa →
Ventas («Forma de pago SRI para aplicación de anticipos», catálogo activo
`global.sri_payment_method`, sin valor predeterminado). Solo se exige al confirmar una factura
**electrónica** con anticipos (sin código válido → 422 antes de capturar el secuencial); una
factura física o sin anticipos no la necesita. El código usado se congela en la factura
(`advanceSriPaymentMethodCode`): un cambio de configuración afecta solo a las facturas que se
confirmen después. No determina movimientos financieros, cuentas ni el comportamiento del anticipo.
Una factura cubierta solo con anticipos declara ese código también en su cabecera.

**Confirmación atómica.** Toda la confirmación (factura, consumo de anticipos, cobros, CxC,
Kardex, secuencial, auditoría y obligaciones contables) ocurre en una transacción explícita; el
guardado del Kardex y la captura del secuencial participan de ella. Orden de locks: factura
`FOR UPDATE` (revalidada bajo el lock) → anticipos seleccionados en Id ascendente → devolución de
origen de cada anticipo (elegibilidad fiscal con `CustomerAdvanceConsumptionGuard`) → secuencial →
inventario → contabilidad. Se confirma antes de cualquier comunicación con el SRI; un fallo
operativo revierte todos los efectos y un reintento lee el estado confirmado sin repetir el consumo.
Dos confirmaciones concurrentes de la misma factura se serializan en su lock: la segunda responde
con la factura ya confirmada. Contabilidad: [accounting.md §10](./accounting.md#10-integración-y-matriz-de-atomicidad);
comprobante electrónico: [backend.md § RIDE](../architecture/backend.md#ride).

**Anulación.** Anular una factura con anticipos aplicados restituye exactamente cada aplicación
con un reverso ligado a la original (una sola vez), en la transacción de la anulación y con los
anticipos bloqueados después de la factura y antes de la CxC; no exige elegibilidad fiscal ni mueve
caja o bancos, y su efecto contable es el reverso de `Sales/InvoiceIssued`. Las restricciones
fiscales y comerciales de anulación no cambian (un comprobante autorizado se corrige con
devolución) y el rechazo del SRI no restituye anticipos. Las devoluciones comerciales siguen la
[liquidación automática de la devolución](#liquidación-automática-de-la-devolución).

**Pantalla.** En «Formas de Cobro» del checkout (Ventas/POS), con `finance.view`, se listan los anticipos
utilizables del cliente con su saldo utilizable y restante; el cajero indica el importe de cada uno
(o «Aplicar», hasta el saldo utilizable sin superar el total) y los cobros cubren el restante. Un
importe sobre el saldo o anticipos sobre el total bloquean la confirmación hasta corregirlos; los rechazos
de disponibilidad concurrente del servidor se muestran por el sistema oficial de mensajes. El
detalle de la factura muestra los anticipos aplicados con su importe; el vínculo al detalle del
anticipo solo con `finance.view`.

## Emisión, estados y efectivo entregado

### Revertir una venta: un solo camino por factura (ZH-SALES-CANCEL-AUTHORIZED-RETURN-RULE-01)

Una venta autorizada se revierte por **uno** de dos caminos excluyentes, decididos bajo el lock de la `SalesInvoice`:

| Situación de la factura `Authorized` | Anular (`CancelSalesInvoice`) | Devolver (`AuthorizeSalesReturn`, sujeto a elegibilidad fiscal abajo) |
|---|---|---|
| Sin devoluciones, CxC sin cobros | Permitido: revierte el núcleo de la factura (CxC, Kardex) | Permitido |
| Con devolución `Draft` (o `Cancelled`) | Permitido; el Draft no tiene efectos, queda Draft y ya no puede autorizarse | Permitido mientras la factura siga `Authorized` |
| Con devolución `Authorized` (parcial o total, efectivo o crédito a CxC) | **Rechazado** — `SalesInvoiceCancellationPolicy` (422 `DOMAIN_RULE_VIOLATION`) | Permitido por el remanente |
| CxC con cobros | Rechazado (`SalesReceivable.Cancel`) | Permitido |
| Factura `Cancelled` | Rechazado (ya anulada) | **Rechazado** — `SalesReturnInvoiceEligibility` |
| Comprobante electrónico `Authorized` | **Rechazado** — `ELECTRONIC_DOCUMENT_REQUIRES_SRI_ANNULMENT` | Permitido (la Nota de Crédito es la corrección fiscal) |
| Comprobante con resultado SRI incierto (`Signed`/`Sent`/`Received`/DeadLetter de ellos) | **Rechazado** — `ELECTRONIC_DOCUMENT_IN_PROCESS` | Permitido |
| Comprobante `Draft`/`Failed` (o DeadLetter de ellos) o `Rejected` | Permitido; el `Draft`/`Failed` queda `Discarded` en la misma transacción | Permitido |

**Elegibilidad fiscal de devoluciones (SALES-RETURN-CONSUMER-FINAL-NC-01, F1):**
`SalesReturnInvoiceEligibility`, en `SalesReturnDraftUseCases.cs`, es la única autoridad compartida por
Create, Update y Authorize. Exige factura internamente `Authorized` y rechaza notas de crédito sobre
facturas a Consumidor Final emitidas desde el **2026-01-01** que salieron o pudieron salir al SRI.
El receptor proviene exclusivamente de `SalesInvoice.Customer` (snapshot original), mediante
`TaxIdentification.IsConsumidorFinal()`; nunca del nombre ni del maestro vigente. La autorización
interna no acredita transmisión: se consulta y recarga el `ElectronicDocument` por origen `Sales`,
con el scope vigente de tenant/empresa. Se reutilizan sus estados y `CanBeDiscarded`: sin documento,
`Draft`, `Failed`, `XmlGenerated`, `Discarded` y DeadLetter de esos estados no activan la restricción;
`Signed` (ambiguo según ADR-036), `Dispatching`, `Sent`, `Received`, `Authorized`, `Rejected`,
`AnnulmentPending`, `Cancelled` y DeadLetter sin certeza de ausencia de intento externo la activan.
Authorize revalida después de adquirir el advisory lock y `SalesInvoice FOR UPDATE`, antes de
asignaciones, Kardex, Caja, CxC, Contabilidad, secuencias y emisión electrónica. El mensaje normativo
es distinto del de factura no autorizada. Cancelar un borrador sigue permitido; clientes identificados
y facturas anteriores a la vigencia conservan el comportamiento existente. Frontend informa en el
formulario de devolución y advierte en la confirmación de emisión electrónica a Consumidor Final con
`ZHPageNotice` dentro del checkout de cobro (`SalesCheckoutModal`).
Fundamento: [NAC-DGERCGC25-00000014, art. 3, último inciso](https://www.sri.gob.ec/o/sri-portlet-biblioteca-alfresco-internet/descargar?id=137046a6-787c-47fb-a2d7-176595d292dc&nombre=NAC-DGERCGC25-00000014.pdf),
con vigencia diferida por [NAC-DGERCGC25-00000017, art. 1.f](https://www.sri.gob.ec/o/sri-portlet-biblioteca-alfresco-internet/descargar?id=e98fc8a6-299e-4ea9-8de7-2f6c70dbb4f5&nombre=NAC-DGERCGC25-00000017.pdf).
F1 no implementa recuperación de rechazos con efectos internos ni regulariza documentos históricos.

Una devolución autorizada es terminal y ya reingresó Kardex, reembolsó, emitió su Nota de Crédito; la anulación revierte la factura completa, así que nunca se combinan: Σ devuelto + Σ anulado ≤ vendido en cantidad, costo, reembolso/CxC e impuestos. Mismo criterio que Compras (PI-CANC-01). Ambas reglas se evalúan bajo el lock de la factura antes de cualquier efecto, por lo que la anulación y la autorización concurrentes se serializan y la segunda ve el resultado de la primera. La UI muestra "Anular" en toda factura autorizada; el servidor es la autoridad (ocultarlo requeriría exponer las devoluciones en el DTO — mejora de UX opcional, no implementada). Las filas del comprobante electrónico (R12 Fase A) las decide `IElectronicDocumentSourceCancellation` bajo ese mismo lock de la factura, que es también el que toma el reclamo de envío de su comprobante (guard `Sales`, [ADR-023](../decisions/ADR-023-electronic-documents-v1-closure.md)): anular y enviar se serializan, y un envío nunca sale después de la anulación.

`SalesInvoice` y `Payment` nunca se toman en el mismo flujo; ningún flujo que tenga la CxC vuelve a pedir factura, pago o advisory. El cobro no toma `CashSession`. Sin `advisory lock` adicional ni migración: la fila existente es el recurso compartido.

### Búsqueda por barcode de presentación (A5)

La búsqueda de productos para facturar incluye el barcode exacto de una presentación
activa entre los candidatos de la empresa y tenant solicitados, dentro del contexto
autenticado. Conserva la prioridad de barcode exacto sobre coincidencias textuales y
devuelve `MatchedPackagingLevelId` junto con las presentaciones activas para la
autoselección existente del POS. No requiere coincidencia adicional por SKU o nombre.
El código exacto, de unidad o de presentación, se compara literalmente y sin distinguir mayúsculas: `%` y `_` no son comodines.

El código del producto, su SKU o su nombre seleccionan la unidad base; después se puede elegir cualquier presentación activa,
tenga o no código. El resultado muestra la presentación identificada y su precio para el cliente
(`presentationPrice`), el mismo que se propone al agregarla ([ADR-021](../decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--búsqueda-y-códigos-de-barras-pricing-presentations-01-f4-c)).
Un precio propio no se muestra como promoción.

### Tipo de emisión de una venta: snapshot inmutable (POS-EMISSION-TYPE-SNAPSHOT-01)

`SalesInvoice.EmissionPointId` y `SalesInvoice.EmissionType` son **snapshots inmutables** fijados al crear el borrador (`CreateSalesDraftHandler`, desde `ICurrentCashSession` → `EmissionPoint.EmissionType`) y gobiernan **todo** el lifecycle de la factura: estrategia de emisión al autorizar (`ISalesInvoiceEmissionStrategyResolver`), XML/provider electrónico, RIDE, tirilla y DTO.

- Un cambio posterior de `EmissionPoint.EmissionType` solo afecta **ventas nuevas**. `AuthorizeSalesInvoiceHandler` resuelve la estrategia desde `inv.EmissionType`, nunca desde el EP vivo (si divergen, solo registra un warning).
- **Fail-closed al crear**: si la caja no tiene punto de emisión, el punto no existe para la empresa o está desactivado → `ValidationFailure` claro. Prohibido el fallback silencioso a `Electronic` en cualquier capa: `SalesInvoice.CreateDraft` exige `emissionType` explícito (sin parámetro por defecto; un valor no definido lanza) y `sales_invoices.emission_type` no tiene default de BD.
- El frontend deriva el tipo efectivo igual: venta nueva = caja abierta; venta existente = snapshot de la factura (`resolveSalesEmissionType`). La UI electrónica (SRI, clave de acceso, RIDE, XML, diagnóstico, Forma de pago SRI) depende de ese tipo, nunca de la caja actual.

### Estado comercial vs. estado SRI de una venta (SALES-ELECTRONIC-STATUS-CLARITY-01)

`SalesInvoice.Status` (comercial) y `ElectronicDocument.CurrentState` (tributario) son estados independientes; ninguno se infiere del otro.

- Detalle (`SalesInvoiceDto.ElectronicStatus`) y listado (`SalesListDto.ElectronicStatus`) exponen el estado real del documento electrónico, o `"None"` si la factura no lo tiene. El listado lo resuelve con una sola lectura en lote por página (`IElectronicDocumentRepository.GetCurrentStatesBySourcesAsync`, sin tracking), nunca una consulta por factura.
- UI de Ventas (solo presentación, `salesStatusPresentation.ts`): comercial `Authorized` = «Confirmada»; electrónico `Draft` = «Sin emitir» (sin XML firmado ni autorización SRI); «Autorizada por SRI» solo para `Authorized`; venta física = «No aplica»; dato ausente = «No disponible». El Monitor conserva sus etiquetas y explica los estados confundibles (Borrador, Firmado, en trámite).

### Efectivo entregado: dato operacional del settlement (POS-CASH-TENDERED-01)

El efectivo entregado es dato operacional del settlement y **no modifica el importe aplicado ni el total financiero**.

- `SalesInvoicePayment.Amount` = importe aplicado (único valor financiero: total cobrado, caja, CxC, contabilidad, conciliación).
- `SalesInvoicePayment.TenderedAmount` (`numeric(18,2)`, nullable) = efectivo físico entregado para ESE pago. Solo en formas de cobro con `PaymentMethod.AffectsPhysicalCash`; ≥ `Amount`; > 0; 2 decimales. Lo valida `SalesPaymentHelper` (contrato `SalesPaymentInput.TenderedAmount`), el dominio (`SetTenderedAmount`) y un CHECK de BD.
- `ChangeAmount` = `TenderedAmount − Amount`, derivado (no persistido). En multipago solo la porción efectivo lo tiene.
- La tirilla (`receipt-print-payload`) reconstruye "Efectivo recibido / Vuelto" desde los pagos persistidos, así que la tirilla inicial y cualquier reimpresión muestran lo mismo. Las ventas anteriores a este dato no lo muestran (no se infiere).

## Devoluciones, remanentes y reembolsos

Crear una devolución exige factura elegible, motivo y líneas de origen con cantidades positivas dentro del
remanente. Hereda cliente, precio, descuento, códigos, tarifas y presentación originales; no toma impuestos
del catálogo actual. Editar reemplaza líneas solo en `Draft`; el motivo queda fijado al crear. Cancelar un
borrador lo conserva en `Cancelled`, sin efectos. Autorizar solo admite `Draft`; no es un endpoint idempotente:
un segundo intento sobre una devolución autorizada se rechaza.

El remanente excluye las devoluciones canceladas y descuenta las autorizadas, más las líneas ya asignadas
del mismo borrador. La asignación monetaria consume el saldo **declarado** de la línea original mediante
`SalesInvoice.DeclaredBalance` y `SalesReturnDetail.Allocate`/`SriTaxCalculator.AllocatePending`.
La devolución de toda la cantidad pendiente liquida su saldo; una parcial puede tener una base que difiera
en un centavo de cantidad × precio menos descuento. Rige ADR-053, sin recalcular históricos ni alterar su precio.
Bajo lock se compara cada componente del borrador contra la asignación vigente: si otra devolución consumió
saldo, se rechaza sin efectos y sin recalcular silenciosamente el importe del borrador.

### Liquidación automática de la devolución

El backend liquida el total de la devolución dentro de la transacción de autorización, con la CxC de la factura
bloqueada (orden de locks: devolución → factura → CxC → secuencias) y su saldo pendiente vigente
(SALES-RETURN-CUSTOMER-ADVANCE-01):

| Situación | Crédito CxC (`ReceivableCredit`) | Anticipo del cliente (`CustomerAdvance`) |
|---|---|---|
| Total ≤ saldo pendiente | Total | — |
| Total > saldo pendiente | Saldo pendiente | Total − saldo |
| Sin CxC o CxC saldada | — | Total |
| CxC anulada | Rechazo sin efectos | — |

Solo se persisten destinos positivos y su suma es exactamente el total fiscal (`SalesReturn.SettleRefund` +
`Authorize`). El crédito usa `SalesReceivable.ApplyReturnCredit` ([CxC](./receivables.md#devolución-y-anulación)).
El excedente crea un anticipo con origen `SalesReturn` (`CustomerAdvance.CreateFromSalesReturn`) después de
capturar el número de Nota de Crédito: hereda factura, devolución, cliente, empresa, tenant, sucursal de la
factura, número de NC y fecha de negocio; su identidad de operación es la propia devolución y la base admite a
lo sumo un anticipo por devolución ([Anticipos](./customer-advances.md#12-origen-por-devolución-de-venta)).
Ningún destino mueve caja ni banco: autorizar no exige turno de caja abierto. El endpoint
`POST /api/v1/sales/returns/{id}/authorize` no recibe cuerpo; cualquier asignación enviada se ignora.
Las devoluciones históricas con destino `Cash` (que registraron `SaleRefund` en la sesión de quien las
procesó) se conservan y se leen y contabilizan como se autorizaron.

Autorizar conserva en una transacción estado, destinos, crédito CxC, anticipo, reingreso físico, numeración
NC cuando corresponde y obligación contable. Cualquier rechazo revierte el núcleo completo.
El registro/emisión electrónica posterior al commit puede fallar o reintentarse sin repetir efectos
comerciales, financieros, contables ni de inventario; la corrección fiscal no se presume completada por el
éxito comercial (ADR-031 y [SRI](../sri/README.md)). Hasta que la NC electrónica esté `Authorized`, el
anticipo conserva su saldo pero no es utilizable ([saldo utilizable](./customer-advances.md#11-saldo-utilizable)).

`AuthorizeSalesReturnModal` consulta en cada apertura `GET /api/v1/sales-receivables/by-invoice/{invoiceId}`
mediante el service de Finance y su facade pública (exige `sales.view` y sucursal activa; 404 `NOT_FOUND` sin
CxC en el ámbito). Muestra el saldo y la liquidación prevista, solo informativa: el backend la recalcula bajo
lock, por lo que un cobro concurrente puede cambiarla. Una CxC anulada o un error de consulta bloquean la
autorización y ofrecen reintento; cerrar, reabrir o cambiar de documento invalida la respuesta anterior, y un
rechazo de autorización exige actualizar el saldo antes de volver a confirmar
([contrato de concurrencia](../architecture/backend.md#saldos-compartidos-lock-pesimista-antes-de-decidir-zh-collections-receivable-concurrency-01)).

Autorizada, la devolución presenta su «Liquidación de la devolución» persistida (`refundAllocations`): cada destino
con su efecto (reducción de la CxC de la factura o anticipo generado a favor del cliente) e importe, sin recalcular. La
factura original se enlaza a su detalle en Ventas solo si se pudo consultar. Cada asignación expone
`customerAdvanceId`: el anticipo generado, solo en el destino `CustomerAdvance` (null en los demás), resuelto por la
relación persistida del anticipo con su devolución (`SalesReturnId`, única por tenant y empresa) con una lectura acotada
a la empresa operativa, igual en `GET /api/v1/sales/returns/{id}` y en la respuesta de la autorización. «Ver anticipo»
aparece solo con ese identificador y `finance.view`; el anticipo enlaza a su vez su devolución de origen
([Anticipos](./customer-advances.md#11-pantallas)).

## Permisos e integridad transaccional

| Capacidad | Permiso efectivo |
|---|---|
| Consultar factura/devolución, líneas devolvibles, reporte y tirilla | `sales.view` |
| Crear factura/devolución | `sales.create` |
| Editar, aplicar descuento, autorizar o anular factura; editar/cancelar/autorizar devolución | `sales.update` |
| Defaults y contexto operativo | Sesión autenticada; guards del contexto aplicables |

Las consultas de precios/cálculo conservan las políticas específicas de `SalesController`; no se deduce un
permiso de escritura del acceso a estas ayudas. Aislamiento y autorización transversal: [Seguridad](../security/security.md).
Idempotencia y orden de locks compartidos con cobros/anticipos: [Backend](../architecture/backend.md#saldos-compartidos-lock-pesimista-antes-de-decidir-zh-collections-receivable-concurrency-01).
La devolución toma transacción → advisory por factura → factura `FOR UPDATE` → CxC cuando aplica → secuencias;
la anulación toma factura y CxC antes de decidir. La protección de saldo y estado no depende de ocultar botones.
El cuadre del settlement exige cobros aplicados + anticipos aplicados + crédito = total declarado, sin tolerancia habilitante
([ADR-053 §20](../decisions/ADR-053-sales-fiscal-calculation-engine.md#20-arquitectura-de-precisión-corregida-importes-exactos-persistidos-2026-12-04));
precisión y contrato de transporte: [data-standards.md](../architecture/data-standards.md).

## Implementación responsable y referencias API

Los contratos ejecutables y OpenAPI prevalecen sobre esta orientación de rutas; no se reproduce su esquema.

| API / responsabilidad | Implementación |
|---|---|
| `/api/v1/sales`: alta, listado, detalle, edición, `apply-discount`, `authorize`, `cancel`, `report`, `invoice-defaults`, `runtime-context`, cálculo y precios; tirilla en `invoices/{invoiceId}/receipt-print-payload` | [SalesController](../../backend/src/ERP.API/Controllers/SalesController.cs) |
| `/api/v1/sales/returns`: alta, edición, cancelación de Draft, consulta y autorización; `/api/v1/sales/invoices/{invoiceId}/returnable-lines` | [SalesReturnController](../../backend/src/ERP.API/Controllers/SalesReturnController.cs) |
| Borradores, precio y validación comercial | [SalesDraftUseCases](../../backend/src/ERP.Application/Modules/Sales/UseCases/SalesDraftUseCases.cs), [SalesLineCommercialRules](../../backend/src/ERP.Application/Modules/Sales/Services/SalesLineCommercialRules.cs) |
| Autorización y anulación de factura | [AuthorizeSalesUseCases](../../backend/src/ERP.Application/Modules/Sales/UseCases/AuthorizeSalesUseCases.cs), [CancelSalesUseCases](../../backend/src/ERP.Application/Modules/Sales/UseCases/CancelSalesUseCases.cs), [SalesInvoiceCustomerAdvanceHandler](../../backend/src/ERP.Application/Modules/Sales/UseCases/SalesInvoiceCustomerAdvanceHandler.cs) |
| Elegibilidad, remanente, autorización y reembolso de devolución | [SalesReturnDraftUseCases](../../backend/src/ERP.Application/Modules/Sales/UseCases/SalesReturnDraftUseCases.cs), [AuthorizeSalesReturnUseCases](../../backend/src/ERP.Application/Modules/Sales/UseCases/AuthorizeSalesReturnUseCases.cs), [SalesReturnRefundHandler](../../backend/src/ERP.Application/Modules/Sales/UseCases/SalesReturnRefundHandler.cs) |

## Evidencias y limitaciones aplicables

Evidencia conservada: [Caja/POS](../evidence/r3-cash-sales-e2e-01/README.md),
[Devoluciones y CxC](../evidence/sales-return-receivable-e2e-01/README.md).
Cobertura ejecutable existente: [SalesReturnEndToEndTests](../../backend/src/ERP.API.Tests/Integration/SalesReturnEndToEndTests.cs),
[SalesReturnInvoiceStateConcurrencyTests](../../backend/src/ERP.API.Tests/Integration/SalesReturnInvoiceStateConcurrencyTests.cs),
[SalesCancelAuthorizedReturnRuleTests](../../backend/src/ERP.API.Tests/Integration/SalesCancelAuthorizedReturnRuleTests.cs),
[SalesCancelCollectionConcurrencyTests](../../backend/src/ERP.API.Tests/Integration/SalesCancelCollectionConcurrencyTests.cs).
Son referencias de cobertura y evidencia con su alcance; esta consolidación no acredita nuevas ejecuciones funcionales.

- La devolución autorizada es terminal; no se ofrece cancelación comercial posterior ni recuperación general
  de efectos internos ante rechazo fiscal definitivo. F1 previene NC no elegibles; F2 general es FUTURE,
  sin implementación autorizada. Aplica la [contingencia](#contingencia-por-rechazo-fiscal-insubsanable) siguiente.
- ICE específico (D2) está excluido del alcance operativo aprobado. D3 está cerrada por
  [decisión del propietario (2026-12-19)](../decisions/ADR-053-sales-fiscal-calculation-engine.md#decisión-posterior-del-propietario-sobre-d3-2026-12-19):
  la diferencia entre el redondeo del total exacto y la suma declarada es inherente al criterio monetario aprobado. El extremo de 80 líneas mantiene su riesgo residual aceptado sin emisión electrónica real.
  Siguen las limitaciones matemáticas, de históricos rechazados y descuentos históricos de seis decimales
  de [ADR-053 §23](../decisions/ADR-053-sales-fiscal-calculation-engine.md#23-cierre-técnico-condicionado-2026-12-07),
  incluidas sus referencias a L1–L7 y §§20–21.
- El tamaño máximo de comprobante R16 no se resuelve limitando líneas en Ventas; las restricciones de RIDE y
  las limitaciones conocidas de COR-02 están en [Backend — RIDE](../architecture/backend.md#ride) y [STATUS](../../STATUS.md).
- Aceptaciones y producción corresponden exclusivamente a [STATUS](../../STATUS.md); esta SSOT no cambia estados.

### Contingencia por rechazo fiscal insubsanable

Decisión del propietario (2026-12-19): contingencia operativa no bloqueante para producción del ERP independiente.
Comprende la devolución autorizada, con efectos económicos ejecutados, cuya Nota de Crédito queda rechazada sin
corrección posible.

- **Medios existentes:** la elegibilidad fiscal F1 previene las NC no elegibles a Consumidor Final; la
  [retransmisión corregida R12 Fase B](../architecture/backend.md#límites-y-finalización) atiende solo los códigos
  corregibles de su contrato; los [asientos manuales](accounting.md#11-asientos-manuales-y-ajustes) permiten registrar
  un ajuste contable, pero no revierten submayores (inventario, caja, CxC) ni documentos fiscales.
- **Tratamiento obligatorio:** ante un rechazo insubsanable, obtener evaluación contable y tributaria profesional antes
  de cualquier ajuste. No duplicar efectos económicos ya ejecutados (otra devolución, reembolso, reingreso o asiento
  equivalente) ni alterar registros históricos.
- **Límites:** no existe regularización automática y esta contingencia no acredita conformidad tributaria. La
  incidencia histórica de Pruebas NC-003 se conserva íntegra, sin regularización ejecutada, en
  [STATUS](../../STATUS.md#decisiones-de-cierre-vigentes).
