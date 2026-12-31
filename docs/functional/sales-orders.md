# Órdenes de Pedido de venta — SSOT (Sales)

Fuente vigente del comportamiento **implementado y probado** de las Órdenes de Pedido de venta («Gestión de Ventas»):
pedido comercial en borrador (PEDIDOS-VENTA-V1 F1) y su facturación completa con trazabilidad (F1-B).

Decisiones y diseño conservado para la siguiente versión:
[ADR-049](../decisions/ADR-049-sales-order-v1-architecture.md) (alcance vigente en
[§17](../decisions/ADR-049-sales-order-v1-architecture.md#17-alcance-simplificado-de-la-versión-actual-28112026)).
Precisión y fechas: [data-standards.md](../architecture/data-standards.md). Seguridad: [security.md](../security/security.md).
Ampliaciones pendientes: [ROADMAP](../roadmap.md). Entrega y evidencia: [STATUS](../../STATUS.md).

## 1. Alcance

El pedido registra un acuerdo comercial y permite facturarlo completo por el proceso oficial de Facturación.
**No** genera reservas, movimientos de inventario (Kardex), facturas por sí mismo, CxC, Caja, contabilidad ni
comprobantes electrónicos. Fuera de alcance (siguiente versión, [ROADMAP](../roadmap.md)): reservas y protección de
existencias, vencimiento, facturación parcial, preparación, entregas, conciliación avanzada y regularización.

## 2. Modelo y estados

- `SalesOrder` (tenant + empresa + sucursal) con líneas, impuestos por línea (`sales_order_line_taxes`), auditoría de
  entidad e historial. Número `PED-00000001` por tenant y empresa, con secuencia comercial propia (no es numeración
  documental fiscal).
- Estado persistido: `Draft` (Borrador) y `Cancelled` (Cancelado). No existe «Confirmado».
- **Estado operativo único** (derivado, no persistido): `SalesOrderOperationalStates` (dominio) combina el estado
  persistido con la factura vigente: Sin facturar, Facturación en proceso (factura vigente en borrador), Facturado
  (factura vigente autorizada) y Cancelado. Una factura anulada cuenta como Sin facturar; un borrador nunca es
  Facturado. El servidor lo devuelve como `billing.operationalState`; la interfaz solo lo presenta.

## 3. API

Base `api/v1/sales/orders`, envelope `ApiResponse<T>`, sucursal activa autorizada.

| Método y ruta | Permiso |
|---|---|
| `GET /?search&state&customerId&fromDate&toDate&page&pageSize` | `sales.orders.view` |
| `GET /{id}`, `GET /{id}/history`, `GET /{id}/invoices` | `sales.orders.view` |
| `POST /` → 201 (idempotente por `clientRequestId`) | `sales.orders.create` |
| `PUT /{id}` (con `rowVersion`) | `sales.orders.update` |
| `POST /{id}/cancel` (motivo obligatorio, con `rowVersion`) | `sales.orders.update` |
| `POST /calculate` (cálculo referencial, sin guardar ni numerar) | Sesión |
| `POST /stock` (existencia informativa) | Sesión |
| `GET /item-search`, `GET /items/{itemId}/pricing` | Sesión; búsqueda propia sin costos |
| `POST /{id}/invoice-preview`, `POST /{id}/invoice` | `sales.orders.invoice` **y** `sales.create` |
| `POST /{id}/invoices/{invoiceId}/release` (motivo) | `sales.orders.selection.release` |
| `GET /by-invoice/{invoiceId}` (origen de una factura) | `sales.view` |

El filtro `state` usa el estado operativo y se aplica en SQL antes de paginar. Ningún permiso se concede
automáticamente a perfiles existentes.

## 4. Reglas de línea y cálculo

- Precio y descuento se validan al guardar con las reglas comerciales de Ventas compartidas con Facturación
  (`SalesLineCommercialRules`): descuento manual según preferencias de la empresa y piso de precio del ítem.
- Cantidad y porcentaje de descuento no pueden exceder los decimales de `CompanyPrecisionPolicy`
  (`QuantityDecimals`, `PercentageDecimals`): se rechazan, no se redondean. El precio unitario se normaliza a
  `SalesUnitPriceDecimals`; el factor de presentación es la cantidad base de la presentación, sin redondear, y la
  cantidad en unidad base es su producto exacto por la cantidad (ADR-053 §21).
- «Total con impuestos (referencial)»: subtotal, descuento, base por tarifa, IVA, ICE porcentual y específico e IRBPNR.
  Lo calcula solo el backend con el motor de líneas de Facturación (sin reglas paralelas); los impuestos quedan
  guardados por línea y no se recalculan al consultar ni al cancelar. La pantalla descarta respuestas atrasadas y no
  permite guardar mientras un cálculo está en curso o fue rechazado.
- El precio sugerido es el de la presentación elegida, con el mismo caso de uso y la misma precedencia que Facturación: su
  precio propio, de lista o general, o el proporcional a la unidad base si no lo tiene
  ([ADR-021](../decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--pedidos-y-conversión-a-factura-pricing-presentations-01-f4-b)). El piso
  usa esa misma referencia.
- El buscador es el de Ventas, también por [código de presentación](sales.md#búsqueda-por-barcode-de-presentación-a5). Un lector puede
  enviar Enter sin esperar los resultados: se agrega el primero de ese código y el foco vuelve al buscador. Cada lectura
  agrega una línea; no se acumulan cantidades.
- Al cambiar la presentación de una línea se envían su precio, su presentación de origen y si el precio sigue siendo el
  propuesto. El servidor convierte ese precio, con sus redondeos, si es manual, si la línea ya estaba guardada o si ninguna
  de las dos presentaciones tiene precio propio. Si es el propuesto y alguna lo tiene, propone el de la nueva presentación.
  Lo acordado o editado no se reemplaza por el catálogo vigente. Mientras se
  resuelve un precio se bloquean la edición y el guardado, también el envío directo del formulario; una respuesta
  solo se aplica si cliente y línea siguen correspondiendo a la solicitud.

## 5. Existencia informativa

Por línea de producto: existencia disponible (existencia menos reservado) en su bodega y presentación, redondeada hacia
abajo, con la equivalencia en unidad base. Usa la lectura oficial de inventario y la bodega validada de la sucursal. No
bloquea el guardado ni reserva. Un servicio no la muestra; un error se informa como «no disponible», nunca como cero.

## 6. Facturación desde el pedido

- Solo desde Borrador y sin factura vigente autorizada. «Facturar pedido» crea, con el comando oficial de borrador de
  Facturación, una factura con el pedido **completo** (cliente, ítems, presentaciones, cantidades, precios, descuentos,
  bodegas, condición de pago y observaciones) y la abre en `/sales?invoiceId=`. Facturación calcula impuestos, valida y
  emite con sus reglas; exige turno de caja abierto como cualquier factura.
- Confirmación explícita: sin diferencias, diálogo con número y total; si los valores vigentes difieren de los del
  pedido, se muestran y deben confirmarse (`SALES_ORDER_INVOICE_DIFFERENCES_UNCONFIRMED`). El pedido no se reescribe.
  Cancelar, cerrar o Escape no generan documentos.
- Una sola factura vigente por pedido: con el pedido bloqueado se reutiliza el borrador vigente o se crea uno, en una
  transacción; índice único sobre vínculos vigentes. Un rechazo no deja factura ni vínculo.
- La factura conserva los precios y descuentos acordados aunque cambie el catálogo, y revalida las reglas vigentes: si un
  precio acordado queda bajo el piso actual, se rechaza y el pedido se corrige; nunca se sustituye. Aplica también a
  los pedidos guardados antes de que la presentación tuviera precio propio.

## 7. Protección comercial

Con origen en un pedido, Facturación rechaza por API cambios de cliente, ítems, descripciones, cantidades,
presentaciones, precios, descuentos, bodegas, código de IVA y condición de pago, y el descuento global
(`SALES_INVOICE_COMMERCIAL_DATA_LOCKED`). Se pueden completar pagos, cronograma y fecha de emisión. La protección son
tres controles previos (`IPipelineBehavior`) sobre editar, aplicar descuento y autorizar; los handlers de Facturación no
se modifican. Las ventas directas no cambian. Con factura vigente el pedido no se edita ni se cancela; con una factura
autorizada en su historial no se cancela.

## 8. Liberación y anulación

- Liberar (motivo obligatorio) solo con la factura en Borrador: el vínculo queda `Released` de forma irreversible y ese
  borrador ya no se modifica ni se autoriza (`SALES_ORDER_INVOICE_RELEASED`). El borrador se conserva.
- Anulada la factura autorizada, el pedido puede volver a facturarse manualmente.
- Exclusión liberación–autorización: candado de PostgreSQL por factura, mantenido durante toda la autorización; la
  liberación lo toma tras bloquear el pedido. Gana exactamente una operación y el rechazo ocurre antes de capturar el
  secuencial.

## 9. Trazabilidad

`sales_order_invoice_links` conserva el historial de vínculos (vigente, liberado, anulado) con actor, fecha y motivo. El
detalle muestra la factura vigente (número, estado interno «Borrador»/«Confirmada») y separa el historial de borradores
liberados y facturas anuladas; Facturación muestra el origen («Origen: PED-… · Ver pedido»).

## 10. Persistencia y navegación

Tablas del pedido y de vínculos en la baseline única. Menú Ventas → «Gestión de Ventas» (`/sales/orders`, alta,
detalle y edición); textos es/en. Navegación en [MENU_MAP](../navigation/menu-map.md).

- **Acceso inicial:** con `sales.orders.create`, `/sales/orders` abre el alta sin montar ni consultar el listado; sin ese
  permiso muestra el listado. `/sales/orders?view=list` es la consulta explícita: la usan «Consultar pedidos» y
  «Cancelar» en el alta y «Volver» en el detalle.
- **Alta:** «Guardar y nuevo» (acción principal, también al enviar con Enter) guarda y deja el formulario como recién
  abierto, con el foco en el cliente y sin volver a pedir los catálogos; «Guardar y ver» abre el detalle. La bodega del
  buscador se conserva solo si es válida para la sucursal activa; al cambiar de sucursal o empresa se limpia. La edición conserva «Guardar pedido».
- El formulario solo se limpia cuando el servidor confirma. Ante un error o una respuesta incierta conserva los datos y el
  `clientRequestId`; tras un éxito, el pedido siguiente usa otro aunque sus datos sean idénticos. Una respuesta pendiente
  del pedido anterior no altera el nuevo.
