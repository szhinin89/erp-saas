# Compras — SSOT funcional

Única fuente funcional del módulo Compras: recepción electrónica, conciliación de ítems, compra, nota de crédito del proveedor y origen comercial del saldo a favor. Operación financiera del crédito: [payables.md](./payables.md). Efectos de stock y costo: [inventory.md](./inventory.md). Asientos: [accounting.md](./accounting.md). Retenciones: [Retenciones](./retentions.md). Rationale de anulación de compras: [ADR-044](../decisions/ADR-044-purchase-cancellation-and-global-sri-policy.md).

Código: `ERP.Domain/Modules/Purchases`, `ERP.Application/Modules/Purchases`, `ERP.Application/Modules/Inventory/ItemMatching`. API operativa: `/api/v1/purchases`, `/api/v1/purchases/{reception,credit-notes}`, `/api/v1/finance/supplier-credits`. `/api/v1/purchases/returns` conserva exclusivamente consultas del historial y de líneas devolvibles.

## 1. Alcance y estados

Compras gestiona adquisiciones de inventario y costos directamente atribuibles a su adquisición.
[Gastos](./expenses.md#1-alcance-y-scope) gestiona gastos independientes del período mediante sus propias
subcategorías y cuentas contables. Se mantienen ambos formularios, responsabilidades y límites modulares,
con los motores transversales existentes de recepción XML, Contabilidad, CxP y Retenciones y la distribución
de costos capitalizables. Esta separación es una política funcional del ERP, no una obligación tributaria general.
Decisión posterior aprobada: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).

- La compra (`PurchaseInvoice`) pertenece a Tenant + Company + Branch; se opera desde la sucursal activa y los Items deben ser de la empresa.
- `PurchaseStatus` persistido: Draft=1, Confirmed=2, Cancelled=3, Discarded=4. Activos = Draft/Confirmed; históricos = Cancelled/Discarded. Solo Draft se edita.
- Unicidad entre compras activas: clave de acceso SRI por Tenant (`uq_purchase_invoices_tenant_access_key`) y número por Tenant + Company + proveedor (`uq_purchase_invoices_tenant_company_supplier_number`). Una misma clave de acceso no puede registrarse como compra y como gasto.

## 2. Borrador

### Compra operativa desde XML (decisión del propietario, 2026-10-29)

- El XML y la recepción fiscal son inmutables. Producto, cantidad, presentación, bodega y
  precio/costo operativo se editan en el formulario existente antes de confirmar; no se exige
  identidad ni igualdad literal de cantidades o costos entre una línea operativa y su línea fiscal.
  La edición manual queda sujeta al cuadre fiscal/financiero del documento, sin exigir restablecer
  los valores operativos del XML. Se conservan unidades base, conversiones,
  pertenencia de producto/bodega y trazabilidad de todas las líneas XML. Cambiar un producto ya
  vinculado en la compra no reescribe el aprendizaje del código del proveedor.
- `OperationalCostBase` representa cantidad × precio menos descuento a precisión fiscal.
  La fórmula vigente redondea esa base a 2 decimales; `CostsOf` suma costos asignados netos,
  redondea el total a `FiscalPrecision.UnitCost` (6) y divide por la cantidad base exacta a
  `UnitCostDecimals`. La vista previa reutiliza esas mismas funciones del dominio. Por ello,
  sin costos adicionales, 25 × 2.1235 produce base 53.09 y costo unitario 2.1236; el criterio
  de redondeo no fue modificado por ADR-053 §21.
  `TaxableBase` representa la base final conciliada. La confirmación conserva las clasificaciones
  y tarifas IVA/ICE/IRBPNR del XML y concilia cada grupo fiscal por separado. Los cambios operativos
  no recalculan ICE específico/mixto ni inventan bases físicas; sus importes siguen siendo fiscales.
  Al recalcular y congelar costos, `CostsOf` recibe esa `TaxableBase` final (en recepción XML puede
  diferir de la base operativa); el análisis del redondeo no altera la conciliación existente.
- Los resúmenes de cabecera se verifican contra el detalle XML. Para impuestos porcentuales se
  verifica también base × tarifa con `FiscalPrecision.TaxAmount` y `AwayFromZero`. Un descuadre
  solo admite conciliación automática dentro del intervalo matemático de redondear los sumandos y
  su suma: diferencia estrictamente menor que `(n + 1) / (2 × 10^TaxAmount)`; no hay tolerancia
  monetaria configurable ni compensación entre categorías/tarifas diferentes.
- El residuo verificable se asigna de forma determinista a una línea ordinaria con base operativa
  positiva (mayor base, desempate por orden), sin alterar promociones gratuitas ni el origen de
  transporte distribuido. Se reutilizan las filas normales de impuestos, `TotalLineCost` y
  `LandedUnitCost`; no se crean tablas, historiales, cuentas ni asientos de ajuste. Los costos
  finales congelados son los usados por inventario, Kardex y contabilidad.
- El total de CxP cuadra exactamente con `importeTotal` más las distribuciones externas
  explícitas ya existentes. Se rechazan discrepancias no justificadas, impuestos desconocidos o
  incompatibles y cabeceras incompletas. Una propina distinta de cero sin representación
  explícita conciliable se bloquea; no se fabrica su contrapartida.
- El desglose de combos conserva su implementación y asignaciones fiscales exactas existentes.
  No se redistribuyen automáticamente sus impuestos para absorber residuos de cabecera; si no hay
  una línea ordinaria elegible, un residuo se bloquea para revisión.

### Bodega por línea y aplicación masiva

Las operaciones de presentación, origen XML, cantidad y costo a registrar aplican únicamente la
última respuesta de su línea, si las entradas siguen vigentes. Guardar y confirmar rechazan una
operación pendiente; una respuesta atrasada no sobrescribe una edición posterior.

La bodega pertenece a cada línea Product: una compra admite múltiples bodegas.
El selector general aplica una bodega a las líneas actuales una sola vez mediante
`applyGlobalWarehouse`, delegando en `updateLineWarehouse` para actualizar el contexto
del ítem. No sincroniza permanentemente las líneas mediante watchers; una selección
individual posterior se conserva. Limpiar el selector general aplica null por el mismo
flujo. No duplicar recálculos ni validaciones entre ambos selectores. Service conserva
su tratamiento sin inventario y sin exigencia de bodega.

El contexto comercial de la línea (`GET /api/v1/purchases/items/context`, INVENTORY-AVAILABILITY-SSOT-05)
se consulta por un único flujo (`fetchItemContext`) para la identidad vigente de la línea: producto, bodega
efectiva (la de la línea o, sin ella, la general) y proveedor. Solo se aplica la última consulta de cada línea,
tanto si responde como si falla; las respuestas de una línea quitada, de otro documento o de una pantalla
cerrada se descartan, y una respuesta vigente cuyo producto, bodega o proveedor ya no coinciden invalida sus
lecturas en vez de aplicarlas. Cambiar de producto descarta el contexto anterior; cambiar de bodega, de
proveedor o quitar la bodega oculta de inmediato existencias, reserva, disponible, costo promedio y último
costo hasta la respuesta vigente (un error los deja como desconocidos, nunca los de la bodega anterior),
conservando los datos del ítem (presentaciones, IVA, participación en inventario, PVP) y sin tocar cantidades,
presentaciones, costos editados ni datos XML. Cambiar de proveedor vuelve a consultar las líneas con producto.
La marca de vigencia es solo del formulario y nunca viaja en el payload. Sin bodega, un producto inventariable
sigue sin contexto y exigiendo bodega, y un Service conserva el suyo (B8).

La información comercial muestra existencia, reserva y disponible exactos en unidad base (precisión
`baseQuantity`, rotulados con la palabra genérica de unidad base, nunca con códigos de UOM). El disponible lo
clasifica `ZHStockAvailability` (disponible, sin stock, disponibilidad negativa, no aplica inventario o stock no
determinado; [Inventario § Lectura de disponibilidad](inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01)),
no la existencia física; mientras se consulta se indica «Consultando existencias…». Es informativa: no bloquea
guardar ni confirmar. En un documento confirmado o anulado los saldos y costos de referencia son los actuales
y se rotulan así; el registro original de la línea sigue saliendo de su snapshot histórico.


- Requiere un proveedor activo con configuración SRI y una condición de pago (cuotas ≥ 1). Desde una recepción solo una factura genera compra; la NC sigue su propio flujo.
- Líneas: la bodega debe pertenecer a la sucursal de la compra; el Item debe ser de la empresa; la presentación debe pertenecer al Item y estar activa; el factor de conversión es la cantidad base de la presentación, sin redondear, y la cantidad en unidad base es su producto exacto por la cantidad (ADR-053 §21); los códigos IVA/ICE seleccionados manualmente deben estar activos en el catálogo SRI. Si el XML trae un impuesto que no está en el catálogo, se rechaza.
- El descuento exacto de una línea vinculada a recepción XML se compara contra el subtotal
  redondeado con `FiscalPrecision.TaxAmount` y `AwayFromZero`, no contra el producto de cantidad
  por precio sin redondear. El precio y descuento originales se conservan en el XML inmutable;
  esto no bloquea editar el costo o la cantidad operativos. Una promoción del
  100 % de 19.00 sobre 18.9960 tiene base fiscal cero. Un descuento de 19.01 se rechaza.
  No se introduce tolerancia ni se cambia el control de líneas manuales. Esta validación no
  concilia diferencias entre la cabecera y la suma de líneas del XML; sigue vigente el guard
  de conciliación al confirmar.
- ICE: el XML conserva tarifa, base e importe originales. La compra conserva sus clasificaciones e importes fiscales aunque cambien cantidad, precio o presentación operativos, sujetos a la conciliación anterior. Un código ICE inactivo se reconoce como dato del XML; la selección manual admite solo ICE porcentual activo. ICE específico/mixto sin importe XML se rechaza (`PURCHASE_ICE_DATA_REQUIRED`), sin derivarlo de cantidades comerciales. La protección existente del descuento global para ICE específico/mixto no exige igualdad de costos ni cantidades operativas con el XML ni autoriza recalcular sus bases físicas. Las devoluciones prorratean cada fila fiscal con su tarifa conservada.
- Costos: descuento global 0–100. Flete y otros costos tienen una única fuente de verdad:
  `PurchaseCostDistribution` (identidad, tipo `Freight`/`OtherCost`, origen opcional, importe,
  `Revision`) con sus asignaciones por línea destino. `FreightAllocated`/`OtherCostsAllocated` por
  línea y `TotalFreight`/`TotalOtherCosts` de cabecera son derivados, nunca editables ni enviados en
  el guardado del borrador.
  - Operación canónica (solo Draft): `PUT /purchases/{id}/cost-distributions/{distributionId}`
    (`costType`, `expectedRevision`, `amount`, `targetLineIds`, `sourceLineId`) crea o reemplaza
    —nunca suma— la distribución; un reintento idéntico no cambia importes ni revisión; una revisión
    obsoleta responde 409 `PURCHASE_COST_DISTRIBUTION_STALE` y un cambio concurrente de la compra 409
    `CONFLICT`. `DELETE …?expectedRevision=n`
    la retira de forma atómica y revierte los derivados; repetirla no tiene efecto. Confirmed es inmutable.
  - Costo externo (sin origen): importe > 0 con precisión monetaria (2 decimales), destinos ítems
    Product o Service de la empresa (nunca líneas sin ítem) con cantidad base > 0; se suma al total
    del documento y a la CxP. Confirmar vuelve a validar los destinos con el maestro de Items.
  - Transporte incluido en el XML (origen = línea fiscal Service de recepción, sin desglose): el
    importe es su base neta (`TaxableBase`), los destinos son exclusivamente Product y una línea
    fiscal admite una sola distribución. Se conservan la línea, sus descuentos e impuestos; el total y
    la CxP no cambian; el costo operativo de la línea Service queda en cero y se transfiere a los
    productos. Confirmar vuelve a validar origen Service y destinos Product con el maestro de Items.
  - Prorrateo único (`ProrateAmount`): proporcional a la base neta de cada destino (equitativo si es
    0), asignaciones con `FiscalPrecision.UnitCost` (6) y la última línea absorbe el residuo.
    Descuento global, recálculo y guardado re-prorratean cada distribución solo entre sus propios
    destinos; el transporte XML nunca se convierte en costo externo. Si la línea de transporte queda
    sin base, se exige retirar su distribución.
  - El guardado del borrador conserva el Id de cada línea enviada con `LineId` (de la misma compra,
    sin duplicados). Eliminar o desglosar una línea origen o destino se rechaza con un mensaje que
    pide editar o retirar la distribución; el guardado completo se revierte.
  - Frontend: solo sobre un borrador guardado y sin cambios locales. El modal lista las distribuciones
    con las asignaciones del servidor y crea, edita (misma identidad y revisión) o retira; no calcula
    prorrateos. Ante 409 recarga la compra y conserva el motivo. Eliminar o desglosar una línea
    referenciada se deshabilita con el motivo. El resumen muestra "Costos adicionales externos" (suman
    al total) y el transporte XML redistribuido como dato informativo (ya incluido en las líneas).
- Las cuotas manuales del borrador se guardan solo con validación estructural (número ≥ 1 sin duplicados, monto > 0).
- Plazo de recepción XML: un único `<pago>` con plazo entero no negativo y unidad días
  propone emisión + plazo; el operador debe aceptar la propuesta o elegir usar la condición
  seleccionada antes de guardar. No se busca ni selecciona una condición por coincidencia de días.
  Unidades distintas, plazos inválidos y múltiples pagos se muestran como información sin inferir
  fechas. Sin propuesta válida se aplica el default activo de empresa/proveedor; sin él se exige
  selección explícita. La condición activa sigue siendo obligatoria en todos los casos.
- Precedencia de vencimientos: edición manual explícita → propuesta XML aceptada → condición
  predeterminada del proveedor → selección obligatoria. Las cuotas aceptadas se guardan como
  cronograma documental existente, se recuperan al reabrir y no se sobrescriben al cambiar la
  condición. Contado (una cuota, cero días) con vencimientos posteriores a emisión bloquea confirmar
  y requiere una condición de crédito activa. `PurchaseInvoice.DueDate` refleja el último
  vencimiento del cronograma guardado/generado; CxP recibe exactamente sus cuotas.
  No se modifican documentos confirmados ni se conserva nueva procedencia estructurada XML/default/manual.
- Descartar: Draft → Discarded, con motivo opcional (`Borrador descartado.` por defecto). Sin reversos; libera la clave de acceso, el número y la recepción de origen.

### Desglose documental XML

- Una línea fiscal puede originar dos o más `PurchaseInvoiceDetail` operativos. Todos conservan `PurchaseReceptionLineId`; `XmlAllocatedSubtotal` identifica explícitamente los componentes. La promoción permanece exclusivamente como origen fiscal en recepción: no se agrega como otra línea operativa ni genera efectos duplicados. La recepción, su XML y sus impuestos no se modifican.
- Los comandos existentes de alta/actualización aceptan `XmlAllocation` por componente: `Subtotal` bruto antes del descuento, `Discount` exacto y `Taxes` con `PurchaseReceptionLineTaxId`, `TaxableBase` y `TaxAmount`. Cantidad, presentación y precio unitario son operativos; el subtotal documental asignado es explícito, no se infiere de cantidad × precio. Se devuelve como `XmlAllocatedSubtotal`, junto con los identificadores de impuestos de origen (`PurchaseReceptionLineTaxId`, también en la evidencia XML del borrador), al consultar la compra; la consulta por id incluye la evidencia XML en cualquier estado.
- Cada impuesto asignado tiene `Source=XmlAllocation`: el servidor obtiene código, tarifa y clasificación del origen/catálogo; el cliente solo asigna bases e importes. No calcula bases físicas, azúcar, volumen ni tributos desde cantidades comerciales. No se aprende una equivalencia proveedor→producto por el desglose, ni se interpreta la promoción como una presentación de sus componentes.
- Guardar y confirmar exigen cuadre exacto de las asignaciones fiscales del grupo en subtotal bruto, descuento, base neta y total; además, por cada impuesto documental y código tributario, suma de bases e importes fiscales asignados igual al original, conservando tarifa y procedencia. Este cuadre documental del desglose no exige que cada producto, cantidad, presentación o precio operativo coincida con la línea XML. Se rechazan grupos incompletos, impuestos ajenos/duplicados, mezcla de promoción y componentes, y cruces de tenant/empresa/sucursal/proveedor/comprobante. Las cantidades operativas no se comparan con la cantidad comercial de la promoción.
- Una línea que participa en una distribución de costos no puede desglosarse hasta editar o retirar la distribución.
- Los componentes se guardan con la misma operación atómica del borrador y se reabren con sus asignaciones. Recalcular, distribuir costos o confirmar no recalcula sus impuestos; modificar el descuento global de un componente se bloquea y requiere reasignar explícitamente el grupo. Las líneas sin desglose aplican la regla única de edición operativa y conciliación fiscal de § 2.
- La confirmación reutiliza los motores existentes: entrada por detalle Product, Kardex/promedio ponderado, una CxP y el hecho contable de la compra. Costo inventariable = base neta asignada + flete + otros costos + ICE e IRBPNR no recuperables de la línea si genera entrada de inventario ([ADR-054](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md)); el IVA (recuperable) permanece separado y los servicios no capitalizan impuestos. Las devoluciones continúan referenciando el detalle operativo y prorrateando su snapshot asignado; no hay conciliación automática de NC promocionales.
- Precisión de las columnas nuevas: `xml_allocated_subtotal` es monto fiscal, `FiscalPrecision.TaxAmount`, `numeric(18,2)`; representa el subtotal documental asignado sin derivarlo de un precio redondeado. El descuento y las bases/importes tributarios reutilizan las columnas existentes y su precisión fiscal. Los identificadores de origen tributario tienen FK restrictiva e índice único por detalle + impuesto original. El modelo y la instalación se consolidan en la única baseline V1; no se aplican cambios a bases existentes en esta entrega.
- Interfaz (mismo formulario de Compras, sin pantallas ni tablas paralelas): la acción «Desglosar» aparece solo en líneas XML cuyos impuestos traen su identificador de origen. El modal se titula «Desglosar productos · código XML» con un subtítulo breve, resume en una línea la descripción original, subtotal bruto, descuento, impuestos y total, y ubica el buscador de productos (resultados flotantes sobre el contenido, con SKU, nombre completo y presentación) sobre una tabla compacta: una fila por producto con presentación (o unidad base), cantidad, costo asignado (subtotal bruto) y acceso a sus impuestos. Descuento, bases e importes de cada impuesto original (IVA, ICE, IRBPNR) y flete/otros costos se asignan explícitamente en el detalle de la fila, abierto bajo demanda. Una única barra inferior muestra distribuido y pendiente/excedente, la conciliación por concepto (bajo demanda) y Cancelar/Aplicar; el motivo de bloqueo de «Aplicar» se consulta con el disclosure textual «Ver motivo», accesible por teclado y toque, sin depender de `title`. «Aplicar» exige al menos dos componentes, diferencia cero por concepto y por impuesto, y conservar flete y otros costos asignados del grupo.
- Al aplicar, los componentes reemplazan la línea promocional en su misma posición como filas normales; sus totales e impuestos salen de la asignación, nunca de cantidad × precio. Producto, cantidad, precio y presentación operativos se pueden modificar mediante «Editar desglose» sobre el grupo completo; los campos de sus filas quedan protegidos frente a cambios aislados que rompan la asignación fiscal. Descuento, duplicación o eliminación de componentes se resuelven en ese mismo flujo existente. Esta protección del grupo no exige reproducir los valores operativos del XML. La bodega es operativa y sigue editable por fila. El formulario rechaza guardar un grupo descuadrado; borrador, recálculo, reapertura y confirmación usan el mismo payload.
- Historial: el modal puede consultar, página a página, compras confirmadas del mismo proveedor con componentes del mismo código XML. Solo propone productos, presentación y cantidades; todos los importes fiscales se vuelven a asignar y no se crea ninguna equivalencia ni aprendizaje.

## Incidencias de linea

Compras utiliza [ZH-DS-LINE-ISSUES-01](../frontend/frontend.md#incidencias-flotantes-de-linea-zh-ds-line-issues-01)
mediante `ZHLineIssuesTag`. `PurchaseLineIssuesTag` es solo el adaptador de traducciones;
la construccion de incidencias, prioridad y callbacks correctivos permanece en Compras.
El DS es la fuente unica de presentacion, apertura, accesibilidad, posicionamiento y cierre.

### Rentabilidad de línea

- En Draft, la línea cuyo `lineId` coincide con `sourceLineId` de una distribución canónica
  existente muestra «Costo distribuido a productos» en lugar del margen. No se deduce por la
  descripción ni por ser Service. Al retirar la distribución reaparece el margen ordinario;
  los destinos conservan su rentabilidad. El campo editable y la vista previa backend mantienen
  su semántica de costo de compra; esta presentación no cambia precios, impuestos ni totales.
  Confirmed y Cancelled conservan su presentación histórica.
- En Draft la fuente de cantidad y costo es la vista previa oficial vigente. En Confirmed y
  Cancelled la presentación usa la cantidad base y los costos persistidos `LandedUnitCost` y
  `TotalLineCost`, incluido el costo histórico cero, sin solicitar preview ni volver a capitalizar
  impuestos con la regla actual. El margen conserva el PVP actual definido abajo. Equivalencias
  usan el factor persistido y el costo total histórico; la frase informa el registro original.
  Los avisos operativos de corregir costo/presentación y guardar no se aplican a esos históricos.
  El rótulo completo «Costo unitario de compra» se distribuye dentro de su columna compacta con
  el `ZHFieldLabel` y las reglas responsivas existentes.

- El detalle `GET /purchases/{id}` distingue `PurchaseUnitCost` (costo de compra derivado por
  el servidor) de `LandedUnitCost` y `TotalLineCost` (costo inventariable histórico persistido).
  `PurchaseUnitCost` reutiliza `PurchaseInvoiceDetail.AcquisitionCosts(UnitCostDecimals)` sobre
  componentes persistidos, sin consultar tarifas actuales ni mutar la línea. Su presentación usa
  `unitCost`; Draft mantiene su preview e input existentes. En respuestas que no resuelven esa
  precisión el campo es null: nunca se sustituye por `LandedUnitCost`.
  **Precisión histórica:** el bloqueo de `CompanyPrecisionPolicy` impide el cambio oficial cuando
  `IsLocked` o `HasRealOperationsAsync` detectan operaciones (compras Confirmed, Kardex, pagos o
  asientos Posted, entre otras). No existe versión de precisión por documento y el bloqueo
  persistido se establece al intentar cambiar la política; por sí solo no acredita la escala original
  de todo histórico. Por ello el costo de compra se declara derivado a `UnitCostDecimals` efectivo,
  no un valor unitario histórico congelado exacto. El margen sigue usando exclusivamente
  `LandedUnitCost` persistido y PVP actual, independientemente de esa derivación.

- Fórmula única `lib/margin.ts`: margen sobre PRECIO `(PVP − costo) / PVP` (misma que
  `ItemProfitabilityUseCases.CalcMargin` y el guard de confirmación); el recargo sobre costo
  (`calcMarkupPercent`) no se usa en Compras.
- Bases homogéneas: costo = costo inventariable en unidad base (neto de descuento, con flete/gastos
  asignados y con el ICE/IRBPNR no recuperables de un ítem inventariable, sin IVA): el `LandedUnitCost` que
  registrará la línea, calculado por el servidor (`InventoriableUnitCost` de la vista previa, ADR-054). El
  campo editable de la línea es el «Costo unitario de compra» (`BaseUnitCost`, sin esos impuestos); PVP = `Item.BaseSalePrice` vía `PricingResolver`, sin IVA y por unidad base. Nunca el precio
  por presentación.
- Vista previa de línea (ADR-053 §21, `POST /api/v1/purchases/lines/preview`, `purchases.view`): el
  formulario no convierte. El servidor aplica la acción de la línea (cambio de presentación, «Recalcular
  desde XML», cantidad o costo a registrar), convierte con `BaseUnitQuantity`, calcula el costo con las
  fórmulas de `PurchaseInvoiceDetail` (base de costo a centavos, como el registro) y decide la forma de
  guardado (documento, presentación exacta o unidad base). El costo de compra y el inventariable (ADR-054)
  salen de la misma función del dominio que el congelado (`PurchaseInvoiceDetail.InventoriableCostsOf`), con
  la base y los impuestos que guardará la línea, resueltos por el servidor con las fuentes y validaciones del
  guardado del borrador: línea del XML de Recepción (descuento declarado y base de su fila de IVA mientras
  cantidad, precio y descuento no cambien; impuestos declarados validados contra el catálogo SRI), importes
  asignados de un desglose XML, o ICE manual con su validación oficial (inexistente, inactivo, específico sin
  XML o sin tarifa rechazan la línea con el mensaje del guardado). Una línea que no puede calcularse informa su
  motivo sin afectar a las demás. La línea conserva la vista previa con la huella de su entrada: un
  resultado de otro estado se ignora. Guardar y Confirmar calculan antes las líneas sin vista previa
  vigente; el guardado envía la forma que decidió el servidor.
- `marginState` del VM (`purchaseLinePresentation.ts`): `positive`/`zero`/`negative` a la escala
  visible del porcentaje; `noSalePrice` y `unavailable` muestran «Sin PVP»/«—», nunca un 0 % ficticio.
- Avisos (slot comercial `readiness.warning`, mutuamente excluyentes, no bloqueantes, solo productos
  inventariables): sin precio de venta, margen negativo (−50 % ≤ m < 0) y margen cero. Bajo −50 % rige
  el bloqueo existente de presentación sospechosa, sin aviso adicional. No existe aviso de margen bajo:
  no hay umbral empresarial configurable.
- «Cantidad o costo distintos al documento del proveedor» compara en unidad base contra la
  presentación de origen y contra `xmlLineSubtotal` (`precioTotalSinImpuesto`, ya neto de descuento);
  una conversión válida (30 SIXPACK X6 = 180 unidades) no lo dispara. Es un aviso informativo:
  una diferencia operativa legítima no bloquea guardar ni confirmar y no obliga a volver al XML.
  Se mantienen los bloqueos por datos inválidos, presentación sospechosa y falta de conciliación fiscal/contable.

### Validaciones y errores UX P0

- Los errores existentes de Zod/RHF y API `lines[n].*` se presentan una vez junto al campo o dato
  afectado. Cantidad, costo, bodega y presentación se asocian mediante `aria-invalid` y
  `aria-describedby`; impuestos y producto mantienen su contexto. Los demás errores, incluido
  descuento, permanecen identificados en el detalle. La etiqueta global resume los campos por
  corregir aun con el detalle colapsado, sin copiar sus mensajes; «Ir al campo» abre el detalle
  y dirige el foco. Corregir un campo revalida ese campo, sin borrar errores API de otros campos.
- Los motivos antes exclusivos de `title` en Confirmar, Distribuir y Aplicar desglose se consultan
  mediante `ZHBtn` disclosure «Ver motivo». No se habilita la acción bloqueada ni se añade una franja permanente.
- El buscador general y `ProductPicker` distinguen buscando, resultados vacíos y error de consulta.
  El error ofrece reintento de la misma consulta/filtro y no se representa como ausencia de productos.
  Las respuestas obsoletas se descartan y el foco de resultados se reinicia al cambiar de consulta.
- Desglose XML conserva sus validadores y cuadre actuales. Cantidades e importes inválidos se asocian
  a sus controles; los fallos de carga/historial/sugerencias y aplicación permanecen dentro del modal.
  La conciliación sigue disponible bajo demanda; el motivo de Aplicar es consultable sin hover.

Evidencia focal P0 (2026-10-23): 91/91 pruebas PASS de `PurchaseLineCard.compact`, `ProductPicker`,
`PurchaseLineBreakdownModal`, `PurchaseActionReason`, `usePurchaseProductSearch` y regresiones del
hook de Compras (pilotFix/draftRecovery/retention); TypeScript, ESLint focal y arquitectura.
Capturas con componentes reales y fixtures, sin sesión ni datos persistidos:
[campos](../evidence/purchases-ux-p0/line-fields.png),
[línea colapsada](../evidence/purchases-ux-p0/line-collapsed.png),
[búsqueda fallida móvil](../evidence/purchases-ux-p0/search-error-mobile.png),
[desglose](../evidence/purchases-ux-p0/breakdown.png).
Limitación de captura: Material Symbols externo no cargó; los iconos muestran sus nombres de ligadura.
Sin cambios de reglas, cálculos, contratos, backend, datos u otros módulos.

### Mensajes compactos P1

- Una sola fila presenta el estado documental y distingue «No permite guardar» de
  «Puede guardar · no confirmar» usando los bloqueos existentes: Guardar con sus mismos predicados
  y Confirmar con `documentState` (mas la intencion de retencion). No modifica validaciones ni
  los predicados de Guardar/Confirmar. Los cambios locales sin guardar se marcan en la misma fila. El disclosure «Incidencias» permite localizar cada linea
  afectada, proveedor, documento, cuotas, retencion o Guardar; desplaza y dirige el foco al destino.
- `buildPurchaseLineIssues` es el modelo de presentacion unico de Compras para la etiqueta global
  y la navegacion del resumen. El detalle individual permanece en `ZHLineIssuesTag`; el resumen
  no vuelve a enumerar sus mensajes. El aviso inferior de productos pendientes y el banner
  superior de borrador guardable/no confirmable se retiran, conservando acceso a todas las lineas.
- El total XML se integra en la cabecera existente. Se retiran los contadores duplicados de
  resueltas/pendientes y solo se muestra el contador de advertencias cuando es positivo.
  Estado, solo lectura, fecha y motivo se presentan juntos; los documentos historicos no ofrecen guardar.
- Los estados normales de retencion y la equivalencia de guardado en unidad base son informacion:
  texto en su seccion, sin contarlos como incidencias ni crear banners. Se conserva el motivo de
  omision de retencion; numero automatico y emision conjunta se explican en el control de intencion.
- Un rechazo general aparece una vez, con detalles sin repeticiones; no genera tambien un toast.
  Los errores de campo/linea/cuotas/retencion permanecen en su contexto; Distribuir conserva sus
  rechazos dentro del modal. La duplicidad SRI mantiene su aviso unico y «Ver compra existente».
- Una distribucion local informa que falta guardar; los mensajes de operaciones persistidas
  conservan su significado. Confirmar explica sus efectos y las restricciones reales de anulacion,
  sin afirmar que es irreversible. Registrar una solicitud SRI es informacion, no compra anulada:
  el estado persistido y `RetentionAnnulmentPanel` siguen siendo la fuente de su resultado.

Validacion focal P1 (2026-10-23): 516/516 pruebas PASS en `src/modules/purchases`, notices ZH y
disclosure de `ZHBtn` (mensajes, navegacion/foco por prioridad, bloqueos de borrador, duplicidad SRI,
campos, retencion, confirmacion/anulacion y regresiones P0). `tsc -b`, ESLint (0 errores; advertencias
previas), build y `architecture:check` (0 infracciones nuevas) PASS.
Capturas con el formulario real y fixtures (API simulada), sin sesion ni datos persistidos:
[borrador antes](../evidence/purchases-ux-p1/before-draft.png) y
[despues](../evidence/purchases-ux-p1/after-draft.png),
[incidencias desplegadas](../evidence/purchases-ux-p1/after-draft-issues.png),
[estado historico antes](../evidence/purchases-ux-p1/before-readonly.png) y
[despues](../evidence/purchases-ux-p1/after-readonly.png),
[confirmacion](../evidence/purchases-ux-p1/after-confirm.png).
En las capturas «antes» Material Symbols no cargo y los iconos se ven como ligaduras de texto.
Sin suites completas, cambios de calculos/contratos/backend/datos, commit, push ni deploy.

### Mensajes de modales P2

- Confirmar: `buildConfirmChecklist` conserva todas las comprobaciones y bloqueos; presentaciones
  vinculadas/faltantes forman un único control. Bloqueos y advertencias aparecen primero, una línea
  cada uno; los controles correctos se resumen en una sola línea «Correcto». El aviso de bloqueo solo
  aparece si existe un bloqueo. La compra manual conserva su nota neutral.
  Las advertencias no bloqueantes vigentes de cada línea (`buildConfirmLineWarnings`, que reutiliza
  `buildPurchaseLineIssues`: cantidad/costo distintos al XML, costo fuera de rango) se agrupan en
  «Advertencias (N)», una fila «Línea N · producto — motivo», entre los bloqueos y «Correcto». No
  bloquean ni alteran el aviso de bloqueo; los bloqueos de línea no se repiten ahí. Las advertencias
  comerciales (ver [Rentabilidad de línea](#rentabilidad-de-línea)) no se enumeran por producto:
  `buildConfirmCommercialRisk` las resume en una sola fila «Rentabilidad por revisar (N línea(s))»
  con el conteo por tipo; el detalle vive en el `ZHLineIssuesTag` de cada línea.
- Desglose XML: un importe pendiente total de cero no se presenta como cuadrado. El pie muestra
  «Pendiente»/«Excedente» si el total difiere, «Conceptos sin cuadrar» si difiere algún concepto o
  impuesto, y «Cuadrado» solo sin diferencias. El conteo vive en «Conciliación (n)»; el motivo de
  Aplicar indica una sola vez revisar la conciliación. Validez y cuadre siguen en `breakdownBalance`.
- Distribuir: se mantiene la advertencia de transporte. El monto vacío es una indicación en su campo,
  no un aviso; la selección inválida de ítems se advierte una vez. Los totales repetidos se unifican
  (factura después/CxP esperada; redondeo/por cuadrar) y el rechazo del servidor sigue en el modal.
  Presentación (solo UI; cálculo intacto en `simulateCostDistribution`): modal `2xl`, tabla
  `.table` compacta dentro de `.table-scroll` (scroll horizontal solo en la tabla, columna Ítem fija
  con `table--sticky-column`), checkbox y descripción en la misma celda (máx. 2 líneas, texto completo
  en `title`). En móvil, `responsive-table` apila cada producto en dos columnas etiqueta/valor
  (`data-label`). Los ocho totales se agrupan en «Distribución» y «Factura» (`zh-summary-grid`), cada
  grupo con su resultado primero. Es un preview calculado en vivo: excepción documentada de
  `ZHDataTable`.
- Productos pendientes: los motivos atribuibles a una fila se agrupan en su `PurchaseLineIssuesTag`,
  sin resumen superior ni mensajes inline repetidos. Solo los motivos sin fila visible permanecen globales.
- Anular: `buildPurchaseCancelMessage` informa efectos locales, que la anulación local no anula ante el
  SRI la factura del proveedor y, si existe, la anulación terminal de la retención. Con retención
  autorizada por el SRI solo indica ese requisito, sin anunciar efectos que no ocurrirán. El modal de
  solicitud SRI no cambia.

Validación focal P2 (2026-10-23): 534/534 pruebas PASS en `src/modules/purchases`, notices ZH y
disclosure de `ZHBtn` (checklist con cero, una y varias incidencias; desglose cuadrado y descuadrado
por concepto con total cero; distribución; rechazo parcial; anulación con retención y SRI).
`tsc -b`, ESLint (0 errores; advertencias max-lines previas), build, `architecture:check` e i18n PASS.
Capturas con componentes reales y fixtures, sin API, sesión ni ERP real; el resumen de identificación
de Confirmar no se incluye porque no cambió. Material Symbols no cargó: los iconos aparecen como nombres.
[confirmar sin incidencias](../evidence/purchases-ux-p2/confirm-zero.png),
[una](../evidence/purchases-ux-p2/confirm-one.png),
[varias](../evidence/purchases-ux-p2/confirm-many.png) y
[móvil](../evidence/purchases-ux-p2/confirm-many-mobile.png);
[desglose descuadrado por concepto](../evidence/purchases-ux-p2/breakdown-concept-unbalanced.png) y
[cuadrado](../evidence/purchases-ux-p2/breakdown-balanced.png);
[distribuir](../evidence/purchases-ux-p2/distribute-initial.png),
[con advertencia](../evidence/purchases-ux-p2/distribute-lines-warning.png) y
[móvil](../evidence/purchases-ux-p2/distribute-mobile.png);
[rechazo parcial](../evidence/purchases-ux-p2/pending-partial-rejection.png);
[anular sin retención](../evidence/purchases-ux-p2/cancel-no-retention.png),
[con retención](../evidence/purchases-ux-p2/cancel-retention.png) y
[retención autorizada](../evidence/purchases-ux-p2/cancel-retention-sri-authorized.png).

### Productos pendientes compactos

- `ResolvePendingProductsModal` integra el formulario único (RHF + `pendingProductsFormSchema`), la
  carga de presentaciones, el envío todo o nada y el pie. `PendingProductsBulkBar` (edición masiva),
  `PendingProductRow` (fila + detalle) y `PendingProductFacts` (datos XML y desglose del PVP) solo
  presentan. `PurchasesPage` no cambia de rol: abre el modal y aplica el resultado.
- Cada línea XML es una fila compacta (selección, línea del proveedor, acción, producto ERP) con
  detalle expandible que conserva todos los campos. El detalle colapsado permanece montado: expandir
  o colapsar no pierde datos. Con una sola línea abre expandido; cambiar la acción abre la fila.
- Datos por completar: `pendingRowIssues` deriva de `pendingProductsFormSchema` y de la comprobación
  de precio sin IVA del envío (`lacksNetSalePrice`), sin reglas alternativas. Se muestran con
  `PurchaseLineIssuesTag` (adaptador único de Compras de `ZHLineIssuesTag`, compartido con las líneas
  de la compra) y su acción abre la fila. El pie cuenta seleccionadas, listas y pendientes
  (seleccionadas con incidencias o rechazadas por el servidor).
- Al enviar con errores se expanden las filas afectadas antes de enfocar el primer campo; un rechazo
  del servidor expande sus filas. Ningún campo con error queda oculto.
- Los conflictos de SKU, barcode y código de proveedor reutilizan el diagnóstico global de Ítems
  (`useItemCodeConflicts`) y `ZHCodeConflicts` en modo compacto dentro del popup de la fila.
  El detalle muestra código, propietario y «Ver ítem» en otra pestaña; los duplicados del lote
  muestran las filas implicadas sin enlace. SKU/barcode se marcan en sus campos y el código del
  proveedor en la línea XML. El rechazo conserva los datos, refresca el diagnóstico y evita repetir
  el mismo conflicto. No cambia validación, envío ni persistencia.
- El diagnóstico asíncrono vigente también alimenta el pie y la habilitación de Resolver.
- PVP de venta de los productos nuevos (ADR-053 §18): el PVP final ingresado en cada fila que crea producto se
  cotiza en el servidor en una sola solicitud (`POST /api/v1/items/sale-price-quote`, con el IVA de venta y el ICE
  de la fila, la configuración con la que se crea el producto); se envía como `BaseSalePrice` el precio sin impuestos cotizado y se muestra el PVP oficial y, si el
  ingresado no es alcanzable con la precisión de precios, el aviso. El margen sugerido da el precio sin impuestos
  (`lib/margin`) y el servidor el PVP final. Sin cotización vigente (calculando o error) no hay precio y Resolver
  queda bloqueado. Un ICE del XML no operable en venta (`saleOperationalError` del catálogo, p. ej. específico por
  cigarrillo) se conserva en la compra con su importe, no se configura como impuesto de venta del producto nuevo ni
  entra en la cotización, y la fila lo indica. No se calcula ningún impuesto de venta en el cliente; los importes, impuestos y costos de la
  factura de proveedor no cambian.
  Una fila seleccionada con códigos sin verificar o con conflictos no se cuenta como lista.
  Durante debounce/consulta se muestra «Verificando códigos» en su etiqueta compacta y se impide
  resolver el lote. Cambiar códigos invalida inmediatamente el diagnóstico anterior; solo una
  respuesta correspondiente a los candidatos actuales puede confirmar la verificación. Un fallo
  de consulta no confirma unicidad. Corregir un código recalcula etiqueta y contadores sin guardar.

Validación (2026-10-23): caracterización previa y posterior con los mismos escenarios (crear,
vincular, sugerencia, agrupar presentación, edición masiva, margen, edición individual, errores,
selección parcial, 23 productos), más diseño compacto (expandir/colapsar, contadores, etiqueta,
foco). Vitest de Compras, notices ZH y disclosure 589/589, `tsc -b`, ESLint (0 errores), build,
`architecture:check` y guardrail PR-7 PASS; retirada la excepción ADR-047 del modal (≤ 500 líneas).
[Evidencia antes/después](../evidence/purchases-pending-products-compact-01/README.md).

## 3. Recepción electrónica y conciliación de ítems

- Importar el TXT del SRI crea un `PurchaseReceptionDocument` por comprobante en la sucursal activa. Descargar el XML autorizado solo opera sobre documentos Imported; si falla, el documento conserva su estado. Al descargarlo se persisten sus líneas con la conciliación automática.
- **Receptor del TXT** (`PurchaseReceptionReceiverRule`): antes de consultar o escribir nada, `IDENTIFICACION_RECEPTOR` de cada fila debe pertenecer a la empresa operativa: RUC idéntico al de la empresa o, solo para persona natural, la cédula válida (módulo 10, tercer dígito 0–5) cuyo RUC es exactamente esa cédula + `001`. Una sola fila ajena, sin receptor o con identificación inválida rechaza el archivo completo (422) indicando solo los números de línea, nunca la identificación ajena. Una empresa con RUC temporal o inválido no puede importar.
- **Clave de acceso entre empresas:** la clave es única por tenant (`uq_purchase_reception_documents_tenant_access_key`) y las búsquedas se acotan a la empresa. Si la clave ya pertenece a otra empresa del tenant o la inserta una importación simultánea, el archivo completo se revierte (un único `SaveChanges`) con un conflicto genérico (409) que no identifica a la otra empresa; reimportar reutiliza los documentos propios. Solo se traduce esa restricción.
- **Permisos:** consultar (refrescar estados, ver XML, líneas) exige `purchases.view`; importar, consultar o descargar XML (individual o en lote) y preparar la compra exigen `purchases.create`; preparar un gasto exige `expenses.documents.create`. Conciliar líneas (vincular, desvincular, corregir, conciliar en lote, resolver) escribe solo la recepción y las equivalencias de código de proveedor, y su permiso se decide en el servidor según el comprobante: con una compra activa (Draft/Confirmed) de esa clave en la empresa, `purchases.update`; sin ella, `purchases.create`; sin ninguno de los dos, 403 antes de leer el documento. Con la compra ya Confirmed, ninguna de las cinco operaciones modifica las líneas de recepción ni las equivalencias (409; los códigos del proveedor se gestionan en la ficha del producto). Un lote se valida completo antes de escribir. La pantalla de recepción oculta las acciones sin permiso; sin `purchases.create` no se ofrece la carga del TXT.
- **Proveedor** (misma regla para factura y NC): está identificado si el socio y su rol Proveedor pertenecen al tenant, activos o no, de modo que un documento histórico ya registrado se reconoce aunque el proveedor esté hoy inactivo; `SupplierIsActive` refleja socio y rol. Una operación nueva (borrador de compra o de gasto) exige socio y rol activos y rechaza sin escribir. La NC del proveedor siempre afecta una compra existente del mismo proveedor, por lo que se procesa aunque el proveedor esté inactivo.
- La NC se interpreta con su parser propio, sin Item Matching de factura. Si el XML autorizado no tiene líneas utilizables, se conserva como `Verified` con procesamiento `Failed`, conteos y diagnóstico; `Processed`/`ProcessedWithWarnings` requieren al menos una línea procesada. Una descarga repetida sobre `Verified` se rechaza sin volver a consultar SRI ni reemplazar el snapshot. La NC continúa por la entrada única de §6.
- En el detalle de NC, `descuento` es opcional según los XSD SRI 1.0.0/1.1.0 existentes: su ausencia representa cero descuento y no descarta la línea. Si el elemento está presente, su valor debe ser válido. Se conservan los importes e impuestos del XML, incluido IVA 0 %.
- "Actualizar estados" recalcula el estado de compra, gasto y documento sin reimportar, guardar ni consultar al SRI. La recepción refleja la compra por `PurchaseState` (None/Draft/Confirmed/Cancelled/Discarded) + `PurchaseId`.
- "Crear compra" desde la recepción precarga el formulario a partir del XML guardado y la conciliación persistida. La compra se crea solo al guardar el borrador. Una recepción puede generar compra o gasto, nunca ambos.
- Seguimiento en `/purchases/reception` (frontend, sobre el lote del TXT importado; sin listado ni filtrado de servidor):
  - Las tarjetas son una partición exclusiva por comprobante: Registrados en ERP (compra borrador/confirmada, gasto o NC activos), Por procesar y Pendientes de proveedor. Pulsar una tarjeta filtra exactamente esa partición; tarjeta y «Situación ERP» son un único criterio. «Sin registrar» = Por procesar + Pendientes de proveedor; «Historial anulado» = sin registrar y con compra, gasto o NC anulados/descartados.
  - Los conteos son por `documentId` único. Filas repetidas idénticas se unifican. Un mismo `documentId` con datos distintos queda «En revisión»: se muestran todas sus filas sin elegir una, fuera de las tarjetas y contado una vez en el total.
  - «Solo requieren atención»: sin registro ERP activo y con proveedor pendiente o inactivo, XML no almacenado o lectura `Failed`/`ProcessedWithWarnings`. No equivale a «Sin registrar».
  - XML «Almacenado» solo cuando el documento salió de `Imported`. «Consultando» y «Error en esta sesión» no se persisten: no existe historial de intentos ni estado de XML validado.
  - La descarga de XML pendientes envía lotes secuenciales de máximo 50 documentos (límite del endpoint). Mientras corre no admite otra descarga en lote ni consultas individuales. Un documento solo se da por descargado con confirmación del backend; un lote fallido deja sus documentos con error de sesión.
- Conciliación (`ItemMatchStatus`: Pending, NeedsReview, AutoMatched, ManuallyMatched):
  - Código principal o auxiliar de proveedor exacto → vínculo por una relación `ItemSupplierCode` activa del mismo proveedor y empresa. No se interpreta como SKU general; sin relación queda pendiente de revisión manual.
  - Si la línea trae código de proveedor desconocido → revisión manual; nunca se reemplaza por descripción.
  - Sin código de proveedor → candidatos por descripción normalizada (score 95) o por similitud pg_trgm (umbral 0.80, score mínimo 75), solo como sugerencia.
  - Confirmar (individual o en lote) crea el `ItemSupplierCode` si no existía. Desvincular desactiva el código aprendido no principal. La conciliación nunca crea Items ni infiere impuestos.

## 4. Confirmación

En una sola transacción, todo o nada:

Un rechazo o fallo antes del commit conserva el borrador y las cuotas manuales guardadas,
incluidos sus identificadores, fechas, importes y notas, sin efectos parciales. La eliminación
o sustitución de cuotas forma parte de esa misma transacción. Un Service vinculado no exige
bodega ni genera inventario; Product conserva la exigencia de bodega. Su confirmación está
sujeta al cuadre contable con Kardex descrito a continuación.

**Guard de Inventario (PURCHASES-INVENTORY-POSTING-GUARD-01):** después de congelar los costos
en memoria y antes de sustituir cuotas o generar efectos económicos, se compara el importe
de Inventario del evento `PurchaseInvoiceConfirmedEvent` (CostSubtotal en `AccountingDecimals`,
más ICE e IRBPNR fiscales completos, componentes de la regla vigente `InvoiceReceived`) con la
suma de las entradas preparadas para los ítems `ParticipatesInInventory`. Esas mismas entradas
usan el redondeo acumulado del Kardex y se envían sin recalcularlas. Se exige igualdad exacta,
sin tolerancia adicional. Un descuadre responde con la validación existente (`VALIDATION_ERROR`),
los dos totales, la diferencia y las líneas responsables (orden, descripción, identidad, costo,
ICE e IRBPNR), y revierte íntegramente el intento.

El transporte XML cuya base se distribuye correctamente sigue permitido, incluido su IVA
recuperable, que permanece separado de Inventario. Los servicios sin distribuir, las líneas
manuales sin ítem, los costos externos destinados a servicios y los impuestos no recuperables
de líneas sin entrada se rechazan cuando generan diferencia. Distribuir la base de un servicio
no distribuye automáticamente su ICE/IRBPNR. Una factura mixta que requiere contabilizar gasto
del período no está soportada por esta confirmación; no se divide ni se redistribuye de oficio.
La ampliación contable de `PURCHASES-SERVICE-LINES-POSTING-DEBT` es **FUTURE**, fuera del alcance
operativo V1 ([§8](#8-pendiente-no-operativo)). La diferencia semántica de la vista previa backend del
origen distribuido permanece como **DEBT independiente no bloqueante para V1**, no corregida: muestra el costo de compra previo al reparto
mientras el costo congelado del origen es 0 (`DistributedSourceAmount` no forma parte del contrato de
la vista previa); no afecta al costo inventariable ni al Kardex. La presentación de su rentabilidad en
Draft, **CLOSED técnico**, se describe en [Rentabilidad de línea](#rentabilidad-de-línea); no modifica
el contrato ni el cálculo del preview backend y no resuelve esa DEBT.
La clasificación residual se basa en revisión independiente estática: el contexto oficial excluye Service de
las consultas de stock y costos de referencia, devuelve `AverageCost` y `LastPurchaseCost` en cero, el aviso de
desviación exige referencia positiva y los controles de rentabilidad bloqueantes y comerciales excluyen servicios.
No se ha demostrado afectación operativa adicional en los flujos soportados; no se acredita nueva ejecución de
pruebas ni validación visual. Fundamento y cierre documental en [STATUS](../../STATUS.md#purchases-expenses-scope-v1-01--closed-documental-2026-12-09).

- **Bloquean la confirmación:**
  - Estado distinto de Draft, o compra sin líneas.
  - Condición de pago inactiva.
  - Bodega de otra sucursal.
  - Línea de recepción sin Item.
  - Product de una línea XML sin presentación.
  - Product sin bodega, o Service con bodega.
  - Cantidad ≤ 0 o línea sin IVA.
  - Descuadre fiscal/financiero no justificable contra el XML autorizado o pérdida de trazabilidad (`PURCHASE_XML_RECONCILIATION_REQUIRED`).
  - Importe previsto en Inventario distinto de las entradas preparadas de Kardex (guard anterior).
  - Margen contra el precio de venta resuelto < −50 % (presentación o costo sospechoso).
- **Requisito por empresa:** con `purchases.allow_confirm_without_reception_xml` OFF, al menos una línea debe venir de recepción.
- **Efectos:**
  - Congela costos y resúmenes de impuestos.
  - Cronograma de pagos: el enviado; si no, el del borrador si cuadra con el total y no vence antes de la emisión; si no, el generado desde la condición. Nunca se ajusta en silencio.
  - `PurchaseEntry` por línea Product al costo unitario con flete/gastos incluidos, con la fecha de emisión.
    Una entrada con costo cero solo se admite para una promoción XML documentada del 100 %:
    compra confirmada y detalle congelado, neto y costo finales cero, descuento positivo que
    agota el subtotal fiscal original y vínculo a esa línea de recepción. Se verifican identidad
    fiscal, producto, bodega, unidad y cantidad base positiva del movimiento. No exige igualdad
    de cantidad/precio operativos con el XML. Sin esa evidencia se mantiene el rechazo de costo
    cero; costo nulo o negativo continúa bloqueado. La promoción conserva su línea, cantidad,
    procedencia y costo conocido cero, sin ajustes ni costos artificiales.
  - CxP (`AccountsPayable`) si el total > 0. El total incluye los costos externos distribuidos; el transporte XML distribuido ya está en el total y no se suma otra vez.
  - Retención opcional ([Retenciones](./retentions.md#documentos-de-origen-y-emisión)).
  - Actualiza `Item.BaseSalePrice` con el PVP de la línea cuando difiere.
  - Obligaciones contables durables. La transmisión de la retención ocurre después del commit.

## 5. Anulación (Confirmed → Cancelled)

- Requiere motivo (≤ 500). **Se rechaza si:**
  - La compra no está Confirmed.
  - Tiene pagos aplicados.
  - Tiene una devolución autorizada.
  - Tiene saldo a favor aplicado.
  - Tiene una NC o un crédito de devolución aplicados.
  - Existe cualquier salida de inventario posterior a la entrada original del mismo Item + Bodega, aunque esa salida se haya revertido (`CancellationSubsequentInventoryExit`). Las entradas posteriores solas no bloquean.
- La comprobación y el reverso ocurren bajo los mismos advisory locks de inventario. Efectos: anula la retención emitida (si requiere anulación SRI, sigue el flujo de Retenciones), cancela la CxP, registra `PurchaseCancelled` por línea Product (`ParticipatesInInventory`, mismo criterio que Confirmar; un Service con bodega global no se revierte) con el importe exacto de su entrada original (`TotalCost`; identificación inequívoca o falla cerrada, ver [inventory.md](./inventory.md#4-valoración-promedio-ponderado)) y la fecha de la empresa y libera la recepción de origen.
- El saldo pendiente vigente de la CxP anulada es cero, conservando sus cuotas e importes históricos
  ([contrato de CxP](./payables.md#cuentas-por-pagar--saldo-pendiente-vigente)).
- Cancelar localmente una compra no anula ante el SRI la factura del proveedor. La política global de anulación SRI se resuelve por fecha de emisión desde `sri_annulment_policy_version`, con su fuente normativa (0 o varias versiones vigentes fallan cerrado). Solo se carga vía HasData + migraciones EF. La solicitud de anulación de la retención guarda el plazo ordinario como snapshot (`OrdinaryDeadline`).

## 6. Nota de crédito del proveedor — entrada única

- Única entrada operativa: **Nota de crédito del proveedor**, desde Compras o recepción electrónica, con dos modalidades: **Devolución de productos** (`Return`) y **Descuento / bonificación** (`Discount`). Ambas se crean, consultan, autorizan y cancelan desde `/purchases/credit-notes`. No existen altas independientes de devolución ni un flujo operativo «Devolución pendiente de NC».
- `PurchaseCreditNote`: Draft → Authorized | Cancelled; Authorized → Cancelled. Las operaciones financieras son idempotentes y se serializan por factura. La identidad tributaria activa es única: emisor, tipo NC, establecimiento, punto de emisión, secuencial y clave de acceso cuando corresponda. El número se captura como `001-001-000000001`; una clave electrónica debe corresponder al tipo, serie, secuencial y emisor. Se conservan los índices únicos de NC activas y la unicidad del documento de recepción.
- **Devolución de productos nueva:** guardar la NC crea y vincula su `PurchaseReturn` interno en un mismo guardado atómico. Este motor no tiene altas ni modificaciones operativas independientes. Solo se ofrecen como devolución física las líneas Product (`ParticipatesInInventory`). La cantidad no puede exceder el remanente de la línea original; la bodega y la unidad provienen de la factura. Se exige que la factura no tenga una retención emitida. Al autorizar la NC, el motor captura su número interno con `CaptureNextAsync`, registra una sola salida por línea (promedio vigente, unidad base), aplica a la CxP hasta su saldo y crea `SupplierCredit` por el excedente. Prorratea subtotal, descuento e IVA/ICE/IRBPNR desde el snapshot original; `HistoricalCostTotal` conserva el valor real retirado por Kardex (`TotalCost` canónico) y el costo unitario de la línea es el promedio consumido. El reproceso compara la reversa íntegra en `AccountingDecimals`. Los efectos y la finalización fiscal se confirman en una transacción. La obligación contable se origina exclusivamente en el evento del motor, sin duplicarla desde la NC.
- **Descuento / bonificación:** ajuste de CxP y obligación contable; sin `PurchaseReturn` ni movimientos de inventario. Se bloquea si el total excede el saldo pendiente.
- **Vinculación histórica:** dentro de la misma modalidad `Return` se puede elegir una devolución histórica autorizada, pendiente de NC, sin otro vínculo y compatible en factura, proveedor, empresa, sucursal, líneas e importes. La NC se construye desde su snapshot congelado. Al completar el vínculo se revalida bajo el lock financiero; el XML, si existe, debe estar verificado y coincidir en proveedor, moneda, factura y total. Solo completa la relación y el estado fiscal: no crea otra devolución, no mueve inventario, CxP ni `SupplierCredit`, y no emite hechos contables. No constituye otra modalidad ni pantalla operativa.
- **Historial:** `/purchases/returns` y `/purchases/returns/:id` son exclusivamente de consulta. Conservan documentos, vínculos, saldos, Kardex y asientos existentes. `/purchases/returns/new`, los endpoints de escritura y los contratos independientes antiguos se retiran de la superficie operativa.

## 7. Cancelación interna, reproceso y saldo a favor

- Cancelar una NC en el ERP es **cancelación interna**; no solicita ni acredita anulación tributaria ante el SRI. Desde Draft no hay efectos que revertir. Desde Authorized, `Return` utiliza el motor existente: exige crédito íntegro, reingresa cantidad/unidad/costo registrados, revierte el crédito de CxP y cancela el saldo a favor mediante su movimiento de sistema. `Discount` revierte su aplicación de CxP. La reversa contable utiliza la continuidad durable existente ([accounting.md](./accounting.md)). Una cancelación operativa no demuestra por sí sola que el reverso contable ya esté publicado.
- El mismo comprobante puede reprocesarse únicamente después de cancelación interna con **reversa íntegra verificable**. Se comprueban todas las NC canceladas de esa identidad antes de crear, editar o autorizar un nuevo borrador. Bajo los locks financieros se concilian CxP contra los créditos que siguen autorizados; cantidad, bodega y costo de cada salida/reingreso deben coincidir; `SupplierCredit` debe quedar en cero con su movimiento de cancelación y las aplicaciones/reembolsos revertidos. Un asiento publicado requiere su espejo publicado, sin obligación pendiente/fallida ni reversa del reverso. Una obligación que nunca se publicó debe estar cancelada sin asiento. La ausencia de obligación/asiento de un origen autorizado solo se acepta cuando la política contable canónica demuestra que no aplicaba.
- Para reprocesar documentos electrónicos se consulta **ConsultaComprobante**, fuera de la transacción financiera. Solo `AUTORIZADO`, con clave y tipo NC coincidentes, confirma vigencia. `ANULADO` bloquea; `PENDIENTE DE ANULAR`, estado desconocido, falta de configuración o fallo de consulta también bloquean. No se infiere vigencia tributaria desde la cancelación local ni desde un XML descargado anteriormente. Los comprobantes manuales sin clave conservan su identidad por emisor/tipo/serie/secuencial.
- Si falta evidencia o hay inconsistencias, se bloquea el reproceso y se informa qué NC y qué reversa requieren revisión; nunca se reparan saldos, se fabrican asientos o se borran históricos en ese intento. La nueva NC tiene identidad interna propia; la cancelada y sus relaciones permanecen consultables. Los vínculos fiscales históricos del mecanismo anterior que no puedan verificarse no se reutilizan automáticamente.
- El libro de saldo a favor, su origen exclusivo, aplicaciones, reembolsos y reversas se definen en [CxP](./payables.md#aplicaciones-y-reembolsos-del-saldo-a-favor). Compras conserva las condiciones comerciales de cancelación del origen descritas arriba.

## 8. Pendiente (no operativo)

- Órdenes de compra: existe la columna `PurchaseOrderId`, pero no hay agregado, flujo ni endpoint.
- Product + Service y las distribuciones de costos externos y transporte XML ya están implementados dentro de los alcances de [§ 2](#2-borrador) y [§ 4](#4-confirmación). La etiqueta histórica «compras mixtas y costos capitalizables — FUTURE» no excluye esos flujos vigentes. El soporte de facturas mixtas con gastos no capitalizables y la adquisición de servicios para reventa son **FUTURE**, fuera del alcance operativo V1, no implementados ni autorizados. No constituyen una ampliación obligatoria previa a producción V1; se mantienen las validaciones de §4 y la exclusividad Compra↔Gasto del comprobante fiscal.
- No existe calendario oficial de días hábiles: el plazo SRI ordinario es informativo y se verifica en SRI en Línea. No existe ventana interna de anulación por empresa.

## 9. Evidencia

Gates y cierre vigente: [Compras V1 CLOSED](../../STATUS.md#compras-v1-aprobado-y-closed-2026-11-03).
Los resultados y pendientes fechados siguientes son evidencia histórica; no acreditan
nuevas ejecuciones ni reabren el módulo aprobado por el propietario.

Distribución canónica de costos, FASE A backend (2026-10-25): cuatro probes de negocio contra la
API previa (HEAD) FAIL: reintento 20 ≠ 10, edición 25 ≠ 15, transporte XML total 120 ≠ 110 (CxP
duplicada), descuento 5 ≠ 0 en línea excluida. Después: Domain 34/34, Application 99/99, API 8/8,
PostgreSQL desechable 20/20 (`PurchaseCostDistributionPostgreSqlTests`, desglose XML y confirmación
real con transporte XML y fallo tardío), contabilización 4/4 y E2E con flete 1/1; arquitectura
140/140 + 143/143. Baseline V1 única con las dos tablas nuevas y sin columnas de costo por línea;
modelo EF sin cambios pendientes. Frontend pendiente (FASE B); no CLOSED.

FASE B frontend (2026-10-25): integración con la operación canónica; retirados la simulación local, la
distribución antes de guardar y los campos de costo del payload/formulario. Backend: revisión obsoleta
con código propio (409) y destinos externos solo ítems. PASS focal: Vitest compras 8 archivos/217 +
modal 4 + tarjeta de línea 17 + feedback/desglose; Domain 35/35, Application 99/99, API 131/131,
PostgreSQL desechable 32/32, E2E API 38/38; lint, `tsc -b`, build y arquitectura. No CLOSED.

Confirmación XML (2026-10-25): dos regresiones en
`PurchaseRetentionConfirmIntegrationTests.ConfirmationRegressions.cs` reproducidas antes del fix
contra PostgreSQL desechable (cuotas guardadas: 2 → 0 tras rechazo tardío; Service XML: rechazo
por bodega). Después, PostgreSQL focal 7/7 PASS, incluidos confirmación con/sin retención,
fallo contable posterior al commit, concurrencia y reintento sin duplicados; Application 66/66
y Domain 30/30 PASS. Domain verifica Service, Product y clasificación ausente sin relajar el
guard físico. Clase parcial existente registrada en CI `infrastructure-01`, sin nueva clase.
Sin cambios de XML fiscal, cálculos, presentaciones ni contrato de idempotencia; sin migraciones
ni ejecución sobre datos reales. Gate del propietario pendiente.

Desglose XML backend (2026-10-23): `PurchaseXmlAllocationTests`, `PurchaseXmlBreakdownTests`, confirmación por componentes en `ConfirmPurchaseHandlerTests` y `PurchaseXmlBreakdownPostgreSqlTests`. Validación focal: Domain 59/59, Application 91/91 y PostgreSQL desechable 12/12 (incluyen regresiones XML/ICE y devoluciones). Cubren asignación exacta, descuento, procedencia, rechazo de impuestos/grupos duplicados, alta, actualización, reapertura, rollback posterior al reemplazo, aislamiento por empresa/tenant y confirmación sin duplicar entradas/CxP. Caso `029-001-001341832`, código `13563`: fixture reconstruido con los importes suministrados, no verificación del XML autorizado original; bases y tarifas de prueba explícitas, nunca inferidas por el motor. Modelo EF sin cambios pendientes, guardrail de arquitectura sin infracciones nuevas y diff revisado. Sin cambios de reglas contables ni ejecución sobre bases existentes.

Desglose XML frontend (2026-10-23): `purchaseXmlBreakdown.test.ts` (9: elegibilidad, cuadre por concepto/impuesto, diferencia de un centavo, reemplazo en posición, re-desglose, flete, grupo alterado, totales desde la asignación, reapertura) y `PurchaseLineBreakdownModal.test.tsx` (5: cabecera de una línea y resumen sin códigos SRI, filas compactas con impuestos bajo demanda, reapertura cuadrada desde la barra única, bloqueo por impuesto descuadrado con conciliación bajo demanda, búsqueda visible y alta con presentación de compra). Compras frontend 462/462, TypeScript, ESLint, build y gate de arquitectura PASS; backend focal re-ejecutado: Domain 5/5, Application 51/51, PostgreSQL desechable 7/7.

ICE en Compras (2026-10-21): `PurchaseIceSnapshotTests`, `PurchaseIceSpecificResolutionTests`, `PurchaseInvoiceDetailXmlTaxSnapshotTests`, `PurchaseReturnTests` (prorrateo ICE XML) y `PurchaseIceXmlSnapshotPostgreSqlTests` (PostgreSQL real 5/5: persistencia, reapertura y tratamiento fiscal de ICE; este resultado previo no establece restricciones de edición operativa); frontend `purchaseLineReadiness.test.ts`. Sin migración ni ejecución sobre datos existentes.

Unificación de NC (2026-10-21): `PurchaseReturnEndToEndTests.UnifiedCreditNotes.cs` y `.Reprocessing.cs`, PostgreSQL real 21/21 con SRI simulado; contratos API 24/24; Application focal 79/79; contabilización PostgreSQL de devolución/descuento 6/6; frontend focal 35/35 según el registro de entrega. Cubren salida única, descuento sin inventario, idempotencia, concurrencia, vínculo histórico sin efectos, duplicados, cancelación interna, reversas incompletas y SRI anulado/pendiente/no verificable. Build/lint/TypeScript y gate de arquitectura PASS; límite externo del guardrail general en [entrega](../../STATUS.md#cierres-acreditados-y-límites). Sin migración ni ejecución sobre datos de negocio.

Domain/Application (filtro Items/Inventory/Purchases, 2026-10-19): 354/354 y 551/551 PASS. PostgreSQL 2026-10-19: `PurchaseCancelledStockMovementIntegrationTests`, `ResolvePurchaseReceptionLinesIntegrationTests` y `PurchaseInvoiceConfirmedPostingIntegrationTests` (dentro de 39/39 PASS). Cobertura adicional: `ConfirmPurchaseHandlerTests`, `CancelPurchaseHandlerTests`, `DiscardPurchaseDraftTests`, `PurchaseDraftRecoveryTests`, `PurchaseXmlConfirmationGuardTests`, `PurchaseInvoiceCostProrationConsistencyTests`, `ItemMatchFinderTests`, `ItemMatchConfirmationServiceTests`, `AuthorizePurchaseReturnHandlerTests`, `CancelPurchaseReturnUseCasesTests`, `PurchaseCreditNoteDiscountIntegrationTests`, `SupplierCreditMovementTests`, `PurchaseRetentionConfirmIntegrationTests`.

### Ausencia de barcode en productos pendientes

- Regla única (frontend `isRealBarcode`, backend `IsValidGtin`): un código del XML (auxiliar o
  principal) solo es barcode si es GTIN-8/12/13/14 con dígito verificador válido. Cualquier otro
  valor es código del proveedor. No existen listas de valores excluidos. El frontend precarga el
  GTIN válido y sugiere el tipo solo para EAN-8/EAN-13. Cuando el cliente omite el barcode, el
  backend recupera el GTIN válido del XML si su tipo es inferible (EAN-8/EAN-13). Lo conserva en su
  presentación (unidad o caja/pack), previa comprobación de unicidad.
- Un barcode explícito de la fila o la solicitud nunca se descarta. Solo el vacío o los espacios
  equivalen a ausencia. Un valor explícito conserva sus validaciones existentes: la unidad exige
  tipo de catálogo, de modo que un Interno ingresado como `5077` es válido y uno sin tipo se rechaza.
  Sin barcode de unidad, el backend genera `INT-` + GUID de 32 dígitos hexadecimales, tipo de
  catálogo `Internal`, principal de la variante base. Nunca inventa EAN ni cambia SKU.
- La generación comprueba disponibilidad por Tenant + Company y dentro del lote (hasta 10
  candidatos). El trigger PostgreSQL existente garantiza unicidad entre variantes y empaques,
  incluso en concurrencia. Una colisión del Interno al crear provoca rollback del lote completo,
  recarga y regeneración (hasta tres reintentos); el agotamiento devuelve error por producto.
- Un barcode comercial ya ocupado rechaza la creación y solicita Vincular; nunca crea otro Item
  ni reemplaza un código comercial. Se mantienen creación/vinculación atómicas, presentaciones,
  edición masiva y precios mediante los mismos comandos y componentes.
- `ItemSupplierCode` conserva por separado el código válido del proveedor (por ejemplo, un código
  corto o numérico que no es GTIN), con la normalización existente y su presentación. Vacío y `0` no generan equivalencias;
  el snapshot XML se conserva. El SKU sigue siendo el ingresado por el usuario.
- El EAN real se añade después mediante el alta de barcode existente de Ítems, sobre el mismo
  Item/variante. Se conservan Interno, Id, relaciones, presentaciones e historial.

### Trazabilidad del componente contable

Las nuevas líneas fijas del asiento conservan su componente nullable según
[Contabilidad](accounting.md#componente-monetario-por-línea-ice-capitalizado-trazabilidad-01).
El tratamiento capitalizado se verifica contra `NonRecoverableTaxesCapitalized`, el detalle/impuesto
original y su Kardex; `TaxIce` aislado no acredita capitalización. No cambia valoración, reglas,
conciliación ni documentos históricos; no se reconstruyen clasificaciones ausentes.

## 10. Contrato técnico de devoluciones, NC y saldo a favor

Detalle vigente de los agregados `PurchaseReturn`, `SupplierCredit` y `PurchaseCreditNote`. Complementa las reglas
funcionales de [§ 6](#6-nota-de-crédito-del-proveedor--entrada-única) y
[§ 7](#7-cancelación-interna-reproceso-y-saldo-a-favor) y las de [CxP](./payables.md#aplicaciones-y-reembolsos-del-saldo-a-favor).
Los comentarios del código citan estos identificadores como «§n», «diseño §n» o «P0-02 §n»; en `PurchaseCreditNote`
y sus pruebas, «§n» corresponde a [FLOW-READY-02C](#identificadores-flow-ready-02c--nota-de-crédito).

### Identificadores P0-02 — devolución y saldo a favor

| Ref. | Contrato vigente |
|---|---|
| §3.13, §3.14 | La NC la emite el proveedor; la empresa solo la registra y no emite comprobante SRI propio. Registrar o vincular la NC después de autorizar no vuelve a afectar inventario, CxP, saldo a favor ni contabilidad. |
| §4.2 | Los saldos persistidos (`AvailableAmount`, acumuladores de CxP) se recalculan en servidor dentro de la transacción; el cliente los muestra y nunca los recalcula como autoridad. |
| §4.3 | Todo o nada: ninguna línea ni efecto se confirma parcialmente. |
| §5.1 | Invariantes cruzadas, revalidadas bajo lock: (1) no se anula una compra con devolución autorizada (`PI-CANC-01`); (2) ni con saldo a favor aplicado a su CxP (`PI-CANC-02`); (3) no se paga una CxP anulada; (4) ni se le aplica saldo a favor (`SC-002`); (5) no se revierte una aplicación cuya CxP destino fue anulada (`SC-014`); (6, 7) no se cancela una devolución con saldo a favor aplicado o reembolsado (`PR-011`); (8) sí se cancela tras registrar la NC, conservando el estado fiscal; (9) anular la compra y cancelar su devolución se serializan por el Lock A. |
| §5.2 | `BranchId` obligatorio e inmutable: la devolución lo toma de `ICurrentBranch` al crear el borrador y el saldo a favor lo hereda de su origen. Nunca llega del cliente ni se sustituye por la sucursal activa. |
| §6, §6.1, §6.2 | El saldo vive en el propio agregado, sin tabla resumen. Origen exclusivo y derivado (devolución o pago), sin persistir un tipo de origen. Una devolución genera como máximo un `SupplierCredit`, y solo si el excedente es mayor que cero. |
| §6.4 | `SupplierCreditRefundTransaction` es el hecho financiero del reembolso o de su reversa, inmutable y relacionado 1:1 con su movimiento mediante `SupplierCreditMovementId`. El destino es exactamente una cuenta bancaria o una caja. |
| §6.4bis, §6.4ter | Cuenta contable, medio, moneda e importe quedan congelados en la transacción; un cambio posterior del destino no altera lo registrado. |
| §6.4quater | Reembolso: Lock B → revalidar saldo → destino y cuenta `FOR SHARE` → sesión de caja `FOR UPDATE` si es efectivo → movimiento, transacción e ingreso de Caja en un mismo commit. |
| §6.4quinquies | Reversa del reembolso: transacción original `FOR SHARE`, sin reversa previa; hereda destino, cuenta, medio, moneda e importe sin revalidar la configuración vigente; exige motivo y deja `ExternalReference` nula. |
| §7.1 | `PurchaseReturn`: totales, costo, importe aplicado a CxP y saldo a favor son snapshots de la autorización. Cuatro pares `ClientRequestId`/huella (crear, autorizar, cancelar, vincular NC), únicos por tenant. |
| §7.1bis | `ReturnNumber` (`D8`, único por empresa) usa `PurchaseReturnSequence`, nunca `DocumentSequence`, porque no es un comprobante SRI. `CaptureNextAsync` toma un advisory lock de transacción dentro de la autorización; un rollback no consume número. |
| §7.2 | `PurchaseReturnDetail` referencia una línea exacta de la compra, una sola vez por devolución. Los importes prorrateados y el costo se congelan al autorizar. |
| §7.4, §7.5 | `SupplierCredit`: importe original inmutable; abierto mientras `AvailableAmount` > 0. `SupplierCreditMovement`: importe positivo, nunca se edita ni se borra; una reversa referencia su original y solo puede existir una. |
| §9.1 | `Draft → Authorized → Cancelled`; `Draft → Cancelled` sin efectos que revertir. `Cancelled` es terminal. |
| §9.2 | Estado fiscal siempre explícito: `NotApplicable → PendingSupplierCreditNote → SupplierCreditNoteRegistered`. Cancelar conserva el valor alcanzado. |
| §9.3 | Movimientos: `Application`, `Refund` y sus reversas, por el usuario; `SourceReturnCancelled` y `SourcePaymentReversed`, solo del sistema y con el crédito íntegro. |
| §10, §10.1–§10.3 | Trazabilidad por línea: cantidad devuelta = suma de devoluciones `Authorized` sobre esa línea, sin borradores ni canceladas. `StockMovement.SourceDocLineId` identifica la línea que originó cada movimiento. |
| §11.1, §11.2, §11.3 | Importes proporcionales a cantidad devuelta / cantidad original, desde el snapshot de la compra. Aplicado a CxP = mínimo entre total y saldo pendiente; el resto es saldo a favor. |
| §12.2 | CxP usa operaciones propias para créditos de devolución y saldo a favor; nunca se registran como pago ni retención. |
| §13.2–§13.5 | Una sola colección de movimientos. `AvailableAmount` = original − aplicaciones + sus reversas − reembolsos + sus reversas − cancelaciones del origen; siempre entre cero y el original. Aplicar exige mismo proveedor y moneda. |
| §13.6, §19.1ter | El asiento del reembolso debita la cuenta congelada del destino real, no una regla por caja o banco. |
| §14.1, §14.2 | La salida usa exclusivamente la bodega original de la línea, sin alternativa elegible. Si el stock no alcanza, se rechaza completa (`PR-005`) y debe trasladarse inventario antes. |
| §15, §15.1 | Lock A: `PurchaseInvoice.FinancialLock` por tenant y compra. Lock B: `SupplierCredit.Lock` por tenant y crédito. Ambos son advisory locks de transacción. |
| §15.4 | Orden fijo: Lock A (del origen destino) siempre antes de Lock B. |
| §16.1 | Cada operación abre una transacción, toma sus locks, recarga, comprueba idempotencia y revalida antes de escribir. Vincular la NC es documental y no toma locks A ni B. |
| §16.2 | `ClientRequestId` obligatorio en crear, autorizar, cancelar, vincular NC, aplicar, reembolsar y las dos reversas. Huella SHA-256 canónica con la operación y su objetivo: la misma solicitud devuelve lo registrado; una huella distinta se rechaza (`PR-012`, `SC-006`). |
| §16.2bis, §16.2ter | Si otra solicitud gana la carrera, el índice único decide: se relee lo confirmado y se responde según su huella. Se prueba con concurrencia en PostgreSQL real. |
| §16.3, §16.5 | La escritura de Kardex participa en la transacción de la operación; el reembolso y su reversa tienen pruebas de concurrencia en PostgreSQL real. |
| §17 | Una retención emitida sobre la compra impide autorizar (`PR-006`), sin ajuste proporcional. |
| §18, §18.1bis | La NC recibida se referencia, no se copia: una por devolución y en un único sentido (`SC-009`, `SC-012`). `PurchaseReceptionDocument.CurrencyCode` permite validar la moneda (`SC-013`, `SC-019`). |
| §18.4bis | El total de la NC debe ser verificable y coincidir con el de la devolución con tolerancia de 0.01 (`SC-016` a `SC-018`). |
| §18.5, §19.5 | Vincular la NC solo cambia el estado fiscal y audita; su evento no genera hecho contable. |
| §19.1, §19.1bis | Autorizar origina un único asiento compuesto y balanceado: CxP aplicada, saldo a favor y diferencia de costo frente a inventario e impuestos. `HistoricalCostTotal` es el valor retirado por Kardex, distinto del valor reconocido. Aplicación y reembolso tienen su propio hecho y las reversas espejan el asiento original ([Contabilidad](./accounting.md)). |
| §20.1, §20.1bis | Entity Audit propia de devolución y saldo a favor, solo de adición, con `BranchId` congelado. El saldo a favor registra disponible y estado antes y después, también en la cancelación del origen. |
| §20.2 | Sin permisos nuevos: devolución y NC usan los de Compras; aplicación y reembolso, los de Finanzas. |
| §21 | Códigos internos de los rechazos: `PR-*` (devolución), `SC-*` (saldo a favor y NC) y `PI-CANC-*` (anulación de compra). Figuran en comentarios y pruebas; la API responde con mensaje de negocio. |
| §24 | El ingreso por reembolso en efectivo reutiliza `CashMovement` sin esquema propio. |

### Identificadores FLOW-READY-02C — Nota de crédito

| Ref. | Contrato vigente |
|---|---|
| §0.2, §4.2 | `Discount`: si el total excede el saldo pendiente se rechaza; nunca se trunca ni genera saldo a favor. |
| §1bis, §4 | `Draft → Authorized \| Cancelled`; `Authorized → Cancelled` revierte la aplicación a CxP. |
| §2.2 | Una NC `Discount` no tiene ítem, bodega ni cantidad, y no mueve inventario. El flujo principal usa una línea por resumen fiscal de la compra (R1.2); las líneas de concepto libre se conservan por lectura de documentos existentes. |
| §4.3 | Autorizar `Discount` registra su obligación contable mediante el traductor del evento. `Return` se contabiliza solo desde la devolución, sin doble asiento. |
| §5.2 | Unicidad de NC activas: documento de recepción, clave de acceso, y proveedor con número. |
| §5.3 | Los importes aplicados son snapshot propio de la NC; de la recepción solo se referencian sus datos fiscales, de modo que reprocesar el XML no altera lo autorizado. |
| R1.1 | `Return` se aplica por la devolución vinculada (1:1) y nunca se autoriza como `Discount`. |
| R1.2 | El usuario elige el resumen fiscal y la base a acreditar; el servidor resuelve y prorratea los impuestos desde la compra, descontando lo ya acreditado. |
