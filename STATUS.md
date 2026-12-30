# Estado vigente — ERP ZH V1

**ERP FIRST · desarrollo funcional terminado y congelado · producción NO-GO.**
ERP Standalone es independiente de Platform. Las aceptaciones funcionales, el CI y las autorizaciones
SRI en Pruebas no constituyen conformidad tributaria definitiva ni permiso de despliegue.

| Materia | Estado / fuente vigente |
|---|---|
| Aceptación funcional | Matriz ERP V1 **75/75** y núcleo operativo **43/43** aprobados; [cierre funcional](#erp-v1-functional-closure--cierre-de-desarrollo-funcional-v1-2026-12-09) |
| Alcance | [FEATURES](FEATURES.md), [freeze](erp-core-freeze.md) y [SSOT por dominio](docs/architecture/README.md) |
| Estado por módulo | [Fichas de módulo](#estado-por-módulo): estado, fuente, aceptación, limitaciones, pendientes y producción |
| Producción | **NO-GO**; [requisitos obligatorios](#requisitos-previos-a-producción) y [cola §C](docs/agent/work-queue.md#c-requisitos-previos-a-producción-producción-no-go) |
| Actuaciones abiertas | [WORK_QUEUE](docs/agent/work-queue.md); figurar allí no autoriza implementaciones |
| Ampliaciones futuras | [ROADMAP](docs/roadmap.md); no reabren V1 |
| Platform | F0 aprobado; F1–F5 y F6-A implementadas, con auditoría independiente y aceptación pendientes desde F4; F6-B pendiente de Platform operativo; integración real con Platform no cerrada ([detalle](#integración-zh-platform)) |

**Cómo leer este documento.** Cada ficha resume el estado vigente y remite a su SSOT; las reglas funcionales
solo están en las SSOT. La [evidencia de aceptación V1](#evidencia-de-aceptación-v1) conserva los registros
que acreditan la matriz 75/75. Los resultados citados acreditan su alcance y fecha; no son nuevas ejecuciones
sobre este árbol. Las evidencias detalladas están en el [índice de evidencias](docs/evidence/README.md).

## Estado global

<a id="erp-v1-functional-closure--cierre-de-desarrollo-funcional-v1-2026-12-09"></a>

### ERP-V1-FUNCTIONAL-CLOSURE — cierre de desarrollo funcional V1 (2026-12-09)

Decisión expresa del propietario: **etapa de desarrollo funcional V1 terminada y alcance funcional
congelado**. Matriz funcional ERP V1: **75/75 capacidades aprobadas (100%)**; núcleo operativo:
**43/43 capacidades aprobadas (100%)**. **Empleados, Anticipos a clientes y Pedidos de venta están
CLOSED en su alcance actual**. No se inician nuevas auditorías generales, refactorizaciones ni ampliaciones;
la deuda no bloqueante queda pospuesta con su trazabilidad en la [cola](docs/agent/work-queue.md). Solo se
admiten correcciones ante defectos bloqueantes demostrados. La siguiente etapa es la preparación para la
primera salida a producción; el cierre funcional no declara satisfechos sus requisitos.

### ZH-COLLECTION-01 C02

Extraccion de presentacion reutilizable implementada; gate del propietario 204/204 PASS y revision independiente aprobada.
Contrato tecnico en [Frontend](docs/frontend/frontend.md#presentacion-reutilizable-de-cobros-zh-collection-01-c02).
Sin cierre de fase ni cambios del alcance funcional aprobado.

### ZH-COLLECTION-01 C03

Checkout transversal de cobros implementado en la facturacion de Ventas (`ZHCollectionModal`,
«Cobrar (F8)», confirmacion unica condicionada a `canEmit`); ACCEPTED tecnico y operativo (2026-12-22). Gate del propietario 830/830 PASS, revision independiente conforme y validacion transaccional de las facturas 001-001-000000020 y 001-001-000000021: PASS en caja, inventario, contabilidad, precision y documentos electronicos en ambiente de pruebas.
Comportamiento en [Ventas](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo) y contrato tecnico en
[Frontend](docs/frontend/frontend.md#presentacion-reutilizable-de-cobros-zh-collection-01-c02).
Sin cambios de backend, API, BD, reglas financieras ni precision.

### ZH-COLLECTION-01 C04

Optimizacion visual y operativa del checkout ACCEPTED (2026-12-22).
Total dominante, efectivo recibido y vuelto destacados, detalle fiscal desplegable,
metodos con iconografia y superficie tactil, Exacto sobre el efectivo asignado
y eliminacion de importes redundantes.

Gate del propietario: 85/85 PASS (7 archivos).
Revision del patch conforme y aceptacion visual del escenario de efectivo.
Validacion responsive del agente: 320, 375, 768 y 1280 px.
TypeScript, lint, build, guardrails y diff check PASS reportados por el agente.

Contratos en [Ventas](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo)
y [Frontend](docs/frontend/frontend.md#presentacion-reutilizable-de-cobros-zh-collection-01-c02).

Sin cambios financieros, backend, API, BD, persistencia, precision ni baselines.
Sin ampliacion del alcance funcional aprobado.

### SALES-INDEPENDENT-LINES-01

Incorporación voluntaria «Nueva línea» junto al buscador del POS, autorizada por el propietario e
implementada (2026-12-23); **pendiente de gate y aceptación del propietario**. Comportamiento en
[Ventas](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo). Solo frontend (estado de UI):
sin cambios de backend, API, BD, Pricing, motores fiscales, contables, inventario ni ZH Collection.
Pruebas focales del agente: 13 frontend nuevas y 1 backend (líneas devolvibles idénticas) PASS; tsc, lint,
build, `architecture:check` y guardrails PASS. La limitación de existencias acumuladas detectada aquí
la resuelve SALES-STOCK-ACCUMULATED-PRECHECK-01; dos fallos preexistentes de suites de checkout en el
[WORK_QUEUE §B](docs/agent/work-queue.md#b-defecto-identificado-y-deuda-no-bloqueante).

### SALES-STOCK-ACCUMULATED-PRECHECK-01

Prevalidación acumulada de existencias por (producto, bodega), autorizada por el propietario e
implementada (2026-12-23) sobre SALES-INDEPENDENT-LINES-01; **pendiente de gate y aceptación del
propietario**. Comportamiento en [Ventas](docs/functional/sales.md#operaciones-y-estados-de-factura).
Backend: solo el precheck de `AuthorizeSalesUseCases` (una lectura por grupo, demanda exacta en unidad
base, mensaje con bodega y demanda acumulada). Frontend: criterio único `accumulatedStockShortages`
compartido por hook, incidencias y fila; retirada `lineExceedsStock`. Sin cambios en `CurrentStock`,
`StockRepository`, `SaleStockPolicy`, Kardex (un movimiento por línea), reservas, valoración, API, BD,
Pricing ni ZH Collection. Pruebas focales del agente: 11 casos backend nuevos (94/94 en las suites de
autorización y líneas devolvibles) y 13 frontend nuevos; regresión focal de Ventas 335/335 y, en
`SalesPage*`, solo los dos fallos preexistentes registrados; tsc, lint, build, `architecture:check` y
guardrails PASS. Sin ejecución contra PostgreSQL real.
Corrección final (2026-12-23, solo `useSalesPage`): snapshot de disponibilidad único por (producto,
bodega) en incorporación, selector de bodega de línea y `loadLinesStock` (una consulta por producto por
carga), con un guard por grupo contra respuestas obsoletas que sustituye a los dos anteriores. 7 casos
focales nuevos; regresión focal de Ventas 589/591, con solo los dos fallos preexistentes registrados;
tsc, lint, build, `architecture:check` y guardrails PASS. Backend sin cambios (no se repitieron sus suites).

### SALES-POS-WORKSPACE-01

Separación del Punto de venta (`/sales`) y Facturas de venta (`/sales/invoices`) con consulta rápida de
solo lectura desde el POS, autorizada por el propietario e implementada (2026-12-24); **pendiente de
revisión independiente, gate y aceptación del propietario**. Comportamiento en
[Ventas](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo) y
[mapa de navegación](docs/navigation/menu-map.md). Backend: solo el registro declarativo del menú
(`SalesModule`, nuevo ítem con el mismo permiso, capability y entitlement) y sus pruebas; sin endpoints ni
permisos nuevos. Frontend: listado paginado independiente, consulta rápida (sin `resetForm`/`loadForEdit`),
F2, F4, F8 y Escape del POS suspendidos mientras está abierta, anulación → listado. `SalesPage.tsx` en
436 líneas: retirada su excepción PR-7; techos activos de `SalesPage.ride.test.tsx` (517) y
`SalesPage.moneyValues.test.tsx` (583) ajustados a su conteo real (línea base de ADR-047 intacta). Sin cambios en motores fiscales, contables, inventario,
Pricing, ZH Collection, precisión, emisión ni persistencia.

### INVENTORY-AVAILABILITY-SSOT-01

Lectura única de disponibilidad de inventario, autorizada por el propietario e implementada (2026-12-24);
**READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente, gate y aceptación del propietario.
Corrige el POS, que no mostraba stock cuando no existía registro `CurrentStock`; ahora muestra 0. Contrato en
[Inventario](docs/functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01).
Backend: `IInventoryAvailabilityReader` (una consulta SQL por lote, sin N+1), usado por
`InvoiceItemSearchRepository` (lote por página; la cantidad de consultas no crece con los resultados) y
`GetItemWarehouseAvailabilityQueryHandler`. Frontend: `ZHStockAvailability` (Inventario, vía facade) en
`SalesInvoiceLineGridRow`. Sin cambios en `CurrentStock`, `StockRepository`, Kardex, reservas, costos,
`SaleStockPolicy`, `SalesWarehouseGuard`, permisos, contratos DTO, endpoints, BD ni migraciones.
Pruebas focales del agente: backend PostgreSQL real 43/43 (11 nuevas en `InventoryAvailabilityReaderTests`
y regresión de `InvoiceItemSearchRepositoryTests`, `SalesWarehouseScopeA6Tests` e `ItemCompanyScopeA1Tests`);
frontend 156/156 en 7 archivos (componente, fila, hook POS y suites de la fila). tsc, lint, build,
`architecture:check`, guardrails PR-7 y `git diff --check` PASS.
Cierre de consistencia visual (2026-12-24, autorizado, solo frontend): `SalesItemSearchResultsGrid` usa
`ZHStockAvailability`; retirados `stockBadgeInfo` y el fallback `availableStock ?? 0` (un dato desconocido ya no
se muestra como 0, un negativo ya no como «Sin stock»; «Sin control» pasa a «No aplica inventario»). Pruebas
focales 121/121 en 6 archivos; tsc, lint, build, `architecture:check`, guardrails y `git diff --check` PASS.
Backend sin cambios (no se repitieron sus suites).
Corrección de revisión independiente (2026-12-24): el lector consulta la relación exacta de pares pedidos
(`unnest` de dos arreglos `uuid[]` parametrizados) en lugar del producto cartesiano; retirado `MaxCombinations`,
se conserva el máximo de 500 pares. La disponibilidad por bodega lee en lotes de 500, sin truncar y en el mismo
orden. Buscador y líneas POS rotulan el stock con la unidad base (`uomAbbrev`/`baseUomCode`), no con la
presentación ni con «UDS» fijo. Pruebas focales: backend PostgreSQL real 47/47 (4 nuevas: 500 pares dispersos en
un comando parametrizado, más de 500 pares rechazado, más de 500 bodegas en lotes, unidad base con presentación);
frontend 224/224 en 12 archivos. tsc, lint, build, `architecture:check`, guardrails y `git diff --check` PASS.

### INVENTORY-AVAILABILITY-SSOT-02

Pedidos de venta adoptan el lector único de disponibilidad, autorizado por el propietario e implementado (2026-12-26);
**READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente, gate y aceptación del propietario. Contrato en
[Inventario](docs/functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01).
Backend: `GetSalesOrderStockHandler` usa `IInventoryAvailabilityReader` en lugar de `IStockRepository`: ítems en lote
(`GetByIdsWithCommercialIdentityAsync`), una sola lectura de pares válidos deduplicados (ninguna si no hay pares) y
respuesta en el orden y número de líneas pedidas. Se conservan `SalesWarehouseGuard`, validador (200 líneas),
`SalesLinePackagingResolver`, `BaseUnitQuantity.CompletePresentations`, estados y DTO. Frontend:
`SalesOrderStockValue` muestra la disponibilidad base con `ZHStockAvailability` (vía facade, precisión `baseQuantity`)
y las presentaciones completas del backend aparte; cero y negativo diferenciados. `ZHStockAvailability` admite
`labels` opcionales (aditivo; el POS no cambia). Sin cambios en endpoints, contratos API, permisos, reservas, Kardex,
BD ni migraciones.
Pruebas focales del agente: backend `SalesOrderInvoicingHandlerTests` 34/34 (5 de existencia: lectura agrupada,
repetidas y presentaciones en orden, reservas y negativo, ajenos/servicios/no determinables, 200 líneas) y
PostgreSQL real `SalesOrderApiTests` + `SalesOrderInvoicingApiTests.El_stock_respeta_bodega_y_presentacion_y_no_bloquea_el_pedido`
25/25; `ERP.Architecture.Tests` 173/173. Frontend 112/112 en 9 archivos (componente compartido, existencia del
pedido, detalle y formulario de pedidos, buscador y fila POS). tsc, lint, build, `architecture:check`, guardrails PR-7
y `git diff --check` PASS.

### INVENTORY-AVAILABILITY-SSOT-03

Transferencias adoptan la representación centralizada de disponibilidad, autorizado por el propietario e implementado
(2026-12-26); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente, gate y aceptación del propietario.
Contrato en [Inventario](docs/functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01).
Solo frontend (`useStockTransferPage`, `StockTransferPage`), sobre `stockService.getWarehouseAvailability`, cuyo handler
ya usa el lector único. Corrige el fallback `?? "0"`: una bodega ausente o un error ahora es «Stock no determinado».
Cada saldo queda asociado al producto y a la bodega origen; cambiar el origen invalida al instante los saldos y relee
una vez por producto, sin polling ni consultas al editar cantidad o destino; las respuestas obsoletas (origen anterior,
línea quitada, reset o cierre) se descartan; las incorporaciones concurrentes no duplican productos ni claves. Se
conservan la cantidad editada, la inicialización al agregar, el umbral de stock bajo (5) y el aviso de cantidad
superior (solo con saldo positivo; cero y negativo muestran su propia insignia). La validación preventiva usa solo
saldos conocidos del origen vigente. Tras confirmar se oculta el saldo previo. `availabilityBadge` sustituido por
`ZHStockAvailability` (componente compartido sin cambios). Sin cambios en backend, API, payload de creación,
confirmación, permisos, Kardex, costos, reservas ni precisión.
Pruebas focales del agente: frontend 27/27 en 3 archivos (`useStockTransferPage.test.tsx` 6, nuevo
`useStockTransferPage.availability.test.tsx` 12, `StockTransferPage.test.tsx` 9). tsc, lint, build,
`architecture:check`, guardrails PR-7 y `git diff --check` PASS. Backend sin cambios (no se ejecutaron sus suites).
Corrección focal de concurrencia (2026-12-26): no se crea la transferencia mientras haya incorporaciones de productos
pendientes (botón deshabilitado y protección en el handler); desde que empieza la creación se bloquean incorporaciones
y cambios del formulario; si falla se recupera la edición y, si tiene éxito, ninguna respuesta pendiente modifica las
líneas persistidas. Payload, endpoints y validaciones sin cambios. Pruebas focales 31/31 en 3 archivos (4 nuevas);
tsc, lint, build, `architecture:check`, guardrails PR-7 y `git diff --check` PASS.

### INVENTORY-AVAILABILITY-SSOT-04

Ajustes de inventario adoptan la representación centralizada de existencias, autorizado por el propietario e
implementado (2026-12-26); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente, gate y aceptación
del propietario. Contrato en [Inventario § 6](docs/functional/inventory.md#6-ajustes-de-inventario). Solo frontend
(`useStockAdjustmentFormPage`, `AdjustmentLineCard`, `StockAdjustmentFormPage`, CSS e i18n), sobre la consulta vigente
`stockService.getStock(itemId, warehouseId)`: una por producto y bodega, con física, reservado y disponible del
`CurrentStockDto` sin recalcular. Sin registro sigue siendo cero; error o sin bodega pasa a «Stock no determinado»
(antes el error ya era desconocido). Saldos asociados a la bodega consultada, invalidados al instante al cambiarla o
quitarla y releídos una vez por producto sin tocar cantidades, presentaciones, costos ni observaciones; respuestas de
otra bodega, documento, línea quitada o cierre descartadas; incorporaciones concurrentes sin duplicados ni claves
repetidas y resueltas contra bodega y tipo vigentes; prellenado del costo promedio en Ingreso conservado. Guardar se
impide con incorporaciones pendientes y bloquea edición e incorporaciones mientras envía, recuperándola si falla. En
Egreso se conserva el aviso de insuficiencia física y se añade uno informativo al superar solo la disponibilidad;
ninguno bloquea el borrador. Corrige que un ajuste ejecutado o anulado rotulara como «Stock actual» la existencia
previa: ahora muestra existencia antes y después registradas, sin saldos actuales ni reservas; al ejecutar se toman
del DTO devuelto, sin consulta adicional. `ZHStockAvailability` sin cambios. Sin cambios en backend, API, BD,
migraciones, Kardex, reservas, contabilidad, costeo, permisos, reglas de ejecución ni ADR-053 (equivalencias y costos
siguen en la vista previa del servidor).
Pruebas focales del agente: frontend 50/50 en 4 archivos (`AdjustmentLineCard.test.tsx` 15, 7 nuevas; nuevo
`StockAdjustmentFormPage.availability.test.tsx` 16; `StockAdjustmentFormPage.test.tsx` 10 y `StockAdjustmentsPage.test.tsx`
9 sin cambios). tsc, lint, build, `architecture:check`, guardrails PR-7 y `git diff --check` PASS. Backend sin cambios
(no se ejecutaron sus suites).
Corrección focal de concurrencia del ciclo de vida (2026-12-26): guardar y ejecutar/anular son mutuamente excluyentes
en la interfaz y en los handlers (al abrir y al confirmar); no se ejecuta ni anula con incorporaciones pendientes o un
guardado en curso, y durante la operación no se guarda ni se editan líneas. El bloqueo de documento no editable queda
separado del de operación en curso: terminar una operación solo libera la suya, nunca desbloquea un documento
ejecutado o anulado, y la respuesta de otro documento no se aplica; ante error se recupera la edición solo si el
documento vigente sigue en borrador. Confirmaciones, permisos y la lista de ajustes sin cambios. Pruebas focales 56/56
en 5 archivos (nuevo `StockAdjustmentFormPage.lifecycle.test.tsx` 6); tsc, lint, build, `architecture:check`,
guardrails PR-7 y `git diff --check` PASS.

### INVENTORY-AVAILABILITY-SSOT-05

Compras adopta la representación centralizada de disponibilidad y corrige la vigencia del contexto comercial de
las líneas, autorizado por el propietario e implementado (2026-12-29); **READY FOR INDEPENDENT REVIEW**, pendiente de
revisión independiente, gate y aceptación del propietario. Contrato en
[Compras § Bodega por línea](docs/functional/purchases.md#bodega-por-línea-y-aplicación-masiva) e
[Inventario § Lectura de disponibilidad](docs/functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01).
Solo frontend (`usePurchasesPage`, nuevo `purchaseLineContext.ts`, `purchaseLinePresentation`,
`PurchaseLineDetailBlocks`, esquema del formulario e i18n) sobre el contexto vigente
(`GET /api/v1/purchases/items/context`, sin el lector único): existencia, reserva y disponible exactos en unidad base
con `ZHNumberValue` (`baseQuantity`) y el disponible clasificado por `ZHStockAvailability`; se retira la insignia
local «Crítico/OK», que se basaba en la existencia física. Corrige que una respuesta atrasada del contexto pisara la
vigente, que quitar la bodega o un error conservaran existencias y costos de referencia de la bodega anterior, y que
cambiar de proveedor no reconsultara el código de proveedor: token por línea (éxito y error), descarte al quitar la
línea, cambiar de documento o desmontar, e invalidación de lecturas por producto, bodega efectiva y proveedor con la
marca runtime `_contextStale` (fuera del payload). B8, aplicación masiva de bodega, ADR-053/054, vista previa del
servidor, distribución de costos, snapshots XML e históricos, márgenes, permisos y confirmación sin cambios; el
desglose XML no se modificó (fija bodega y proveedor durante el modal y aplica sus contextos de forma atómica). En
documentos confirmados o anulados las existencias y costos de referencia se rotulan como actuales. Sin cambios en
backend, API, BD, Kardex, reservas, recepción electrónica, motores fiscales, contables, Pricing ni costeo;
`ZHStockAvailability` sin cambios.
Pruebas focales del agente: frontend 370/370 en 18 archivos (nuevos `usePurchasesPage.itemContext.test.ts` 10 y
`purchaseLineContext.test.ts` 10; `PurchaseLineCard.compact.test.tsx` 30, 5 nuevas y una aserción actualizada:
producto sin contexto muestra «Stock no determinado»; readiness, margen, recuperación de borradores, desglose y
`ZHStockAvailability` sin cambios). tsc, lint, build, `architecture:check`, guardrails PR-7 y `git diff --check`
PASS. Backend sin cambios (no se ejecutaron sus suites).

### INVENTORY-AVAILABILITY-SSOT-06

Reporte de stock con existencias centralizadas y nueva composición, autorizado por el propietario e implementado
(2026-12-29); **READY FOR FINAL INDEPENDENT REVIEW**, pendiente de revisión independiente, gate y aceptación del
propietario. Contrato en
[Inventario § Reporte de stock actual](docs/functional/inventory.md#reporte-de-stock-actual-inventory-availability-ssot-06).
Backend: `StockReportRowDto` añade `ReservedQuantity` (`ExactDecimal`), mapeado directo de
`CurrentStock.ReservedQuantity` en `GetCurrentStockReportQueryHandler`; consulta, filtros, orden, aislamiento, filas,
estado físico, costo y valoración sin cambios, sin lector adicional ni consultas por fila. Frontend
(`StockReportPage`, CSS, DTO): seis columnas funcionales más «N°» (Producto / SKU, Bodega, Existencias con Física /
Reserva / Disponible bajo cabecera agrupada, Costo promedio, Valor inventario, Estado físico); disponible con
`ZHStockAvailability` (componente sin cambios), insignia solo en cero o negativo. La agrupación de cantidades es una
excepción acotada a ZH-DS-TABLE-DENSITY-01 registrada en [Frontend](docs/frontend/frontend.md#agrupación-semántica-y-densidad-controlada-de-tablas-zh-ds-table-density-01).
KPI: Productos distintos, Registros de stock y Valor de inventario, reutilizado en el total inferior; se retira
«Unidades Totales» (sumaba unidades heterogéneas). Corrige que respuestas atrasadas o de otra empresa pisaran la
vigente, que un error dejara visibles resultados anteriores, que el cambio de empresa conservara filtros y catálogo,
y que «Limpiar» no consultara. Sin cambios en endpoints, BD, migraciones, permisos, Kardex, reservas, costos ni
valoración. OpenAPI: el snapshot de superficie solo referencia el esquema, sin cambio.
Pruebas focales del agente: backend nuevo `GetCurrentStockReportQueryHandlerTests` 2/2 y
`StockApiSurfaceSnapshotTests` + `StockEndpointsHttpContractTests` 24/24. Frontend 41/41 en 3 archivos
(`StockReportPage.test.tsx` 15, reescrito; `StockReportPage.visual.test.tsx` 8 con alineación de cabecera y cantidades;
`ZHStockAvailability.test.tsx` sin cambios). tsc, lint, build, `architecture:check`, guardrails PR-7 y
`git diff --check` PASS.
Diseño visual definitivo (2026-12-29), que sustituye los refinamientos visuales previos de SSOT-06: KPI y filtros
compactos (Bodega un tercio, Producto / SKU dos tercios); distribución orientativa de columnas sin desplazamiento
horizontal desde 1024 px (relleno horizontal reducido hasta 1280 px); Existencias como grupo único con cabecera de
fondo común, título con separador inferior, separadores verticales solo en los bordes exteriores y plantilla
30 / 30 / 40 compartida por cabecera y filas; insignia de disponible bajo la cifra; jerarquía tipográfica y cromática
aprobada con tokens oficiales; pie con registros a la izquierda y total a la derecha. Solo `StockReportPage.tsx` y su
CSS; componentes compartidos, backend, contratos y cálculos sin cambios. Pruebas focales frontend 50/50 en 3 archivos
(visual a 390, 1024, 1440 y 1920 px con casos representativos: agrupación, bordes, alineación por fila,
proporciones, densidad, tipografía y colores contra tokens, pie y desplazamiento contenido); tsc, lint, build,
`architecture:check`, guardrails PR-7 y `git diff --check` PASS. **READY FOR FINAL INDEPENDENT REVIEW.**

### PRICING-PRESENTATIONS-01 F1

Dominio y persistencia de precios específicos por presentación, autorizados por el propietario e implementados
(2026-12-29); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del propietario. Decisión en
[ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-29--presentationprice-pricing-presentations-01-f1);
esquema en la migración única ([DATABASE](docs/database/database.md#migraciones)). Sin efecto operativo: sin resolver, API,
frontend ni integraciones; los precios vigentes no cambian. Producción permanece **NO-GO**.

### PRICING-PRESENTATIONS-01 F2

Resolución de precios netos por presentación y lista en `IPricingResolver` (2026-12-29); **READY FOR INDEPENDENT REVIEW**,
pendiente de revisión independiente y gate del propietario. Precedencia y semántica en
[ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-29--resolución-por-presentación-pricing-presentations-01-f2).
Sin consumidores: Ventas, POS, Pedidos, Etiquetas, API y frontend no cambian. Sin migraciones.

### PRICING-PRESENTATIONS-01 F3-UI-01

Rediseño y reorganización del formulario de ítems (2026-12-29); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión
independiente y gate del propietario. Solo frontend: Presentaciones y descuento máximo pasan a Principal; distribución y
conservación de cambios pendientes en [Ítems § 8](docs/functional/items.md#8-evidencia). Sin precios por presentación
ni cambios de API, motores, esquema o precisión.

### PRICING-PRESENTATIONS-01 F3-A

Administración backend, API y simulación comercial de precios por presentación (2026-12-29); **READY FOR INDEPENDENT
REVIEW**, pendiente de revisión independiente y gate del propietario. Reglas en [Ítems](docs/functional/items.md) y decisión en
[ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-29--administración-y-simulación-por-presentación-pricing-presentations-01-f3-a).
Sin migraciones ni cambios de motores. Consumo: ver F4-A.

### PRICING-PRESENTATIONS-01 F3-B1

Alta atómica de ítems con presentaciones, asignaciones a listas y precios independientes (2026-12-29); **READY FOR
INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del propietario. Reglas en [Ítems](docs/functional/items.md) y
decisión en [ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-29--alta-atómica-con-configuración-comercial-pricing-presentations-01-f3-b1).
Sin migraciones ni cambios de motores.

### PRICING-PRESENTATIONS-01 F3-B2

Presentaciones, listas, precios independientes y simulación en el formulario de Ítems, en creación y edición (2026-12-29);
**READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del propietario. Comportamiento en
[Ítems § 5](docs/functional/items.md#5-variantes-empaques-y-conversiones).
**F3-B2-C01** (2026-12-29), mismo estado: `clearMaxDiscountPercent` en las dos simulaciones distingue el descuento máximo
vaciado en el formulario del omitido ([contrato](docs/integration/contracts.md)). Sin persistencia ni migraciones.
**F3-B2-C02** (2026-12-29), mismo estado: corrección visual, solo frontend. Los precios se configuran en la tabla de
presentaciones y se retiran el bloque separado y «Simular venta».
**F3-B2-C03** (2026-12-29), mismo estado: «P. venta» muestra el precio de todas las presentaciones con una consulta
agrupada de solo lectura ([contrato](docs/integration/contracts.md)); la rentabilidad con precio cero y la ausencia de
costo se corrigen en el cálculo del servidor; los servicios recuperan el precio por lista; un ítem que no carga ya no
abre un formulario vacío. Sin migraciones ni cambios de motores. **Límite conocido:** `profitability` y `simulate-price`
exponen el margen como decimal no nulo e informan 0 cuando no está definido.
**F3-B2-C04** (2026-12-30), mismo estado: adecuación visual, solo frontend. Cada presentación es una única fila con cinco
grupos alineados que se edita en su sitio; se conserva la funcionalidad de C02 y C03. Aceptación visual pendiente del propietario.
Incluye el resaltado de fila obligatorio ([ZH-DS-ROW-HOVER-01](docs/frontend/frontend.md#resaltado-de-fila-al-pasar-el-cursor-zh-ds-row-hover-01)).

### PRICING-PRESENTATIONS-01 F4-A

Facturación y POS usan los precios propios de las presentaciones, generales y por lista (2026-12-30); **READY FOR INDEPENDENT
REVIEW**, pendiente de revisión independiente y gate del propietario. Reglas en [Ventas](docs/functional/sales.md#precios-y-descuentos) y
decisión en [ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--consumo-en-facturación-y-pos-pricing-presentations-01-f4-a).
Sin precio propio, los precios no cambian. Sin migraciones ni cambios
de motores. Pedidos: ver F4-B.

### PRICING-PRESENTATIONS-01 F4-B

Pedidos usa los precios propios de las presentaciones, generales y por lista, y su factura conserva lo acordado (2026-12-30);
**READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del propietario. Reglas en
[Pedidos](docs/functional/sales-orders.md#4-reglas-de-línea-y-cálculo) y decisión en
[ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--pedidos-y-conversión-a-factura-pricing-presentations-01-f4-b).
Sin precio propio, los precios no cambian, tampoco al cambiar de presentación. El piso vigente se aplica a todos los pedidos,
también a los anteriores (F4-B-C01). El precio de línea de Pedidos admite `sourcePriceIsAutomatic` opcional; se retira
`invoiceId` de `POST /sales/calculate`. Sin migraciones ni cambios de motores. Búsqueda por
código de barras: ver F4-C.

### PRICING-PRESENTATIONS-01 F4-C

La búsqueda y la lectura de códigos de barras de Facturación, POS y Pedidos muestran y proponen el precio de la presentación
identificada (2026-12-30); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del propietario. Reglas en
[Ventas](docs/functional/sales.md#búsqueda-por-barcode-de-presentación-a5) y [Pedidos](docs/functional/sales-orders.md#4-reglas-de-línea-y-cálculo);
decisión en [ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--búsqueda-y-códigos-de-barras-pricing-presentations-01-f4-c).
`item-search` añade `presentationPrice`; sus demás campos no cambian. Sin migraciones ni cambios de motores. Etiquetas:
ver F4-D.

### PRICING-PRESENTATIONS-01 F4-D

Etiquetas, desde el módulo central y desde Ítems, imprime el precio final propio de cada presentación, general o de la lista
elegida, igual que Ventas (2026-12-30); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate del
propietario. Reglas en [Etiquetas](docs/architecture/label-engine.md#implementación-local-l3-c1) y decisión en
[ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--etiquetas-pricing-presentations-01-f4-d).
Sin precio propio, los precios no cambian. Sin cambios de API, permisos, diseñador, PDF, migraciones ni motores.

### PRICING-PRESENTATIONS-01 F5-C01

Defecto preexistente corregido (2026-12-30); **READY FOR INDEPENDENT REVIEW**, pendiente de revisión independiente y gate
del propietario. Al abrir un borrador o una factura de pedido en el Punto de venta, la inicialización sustituía el cliente
por el predeterminado: el borrador directo se emitía a Consumidor Final y el del pedido se rechazaba (422). Regla vigente en
[Ventas](docs/functional/sales.md). Solo frontend; sin cambios de API, migraciones ni motores.

### Decisiones de cierre vigentes

- **RIDE-V1-RECONCILIATION-01: CLOSED técnico y funcional** del alcance aprobado (2026-12-09), con gate del
  propietario 29/29 PASS y aprobación visual. Por **decisión expresa del propietario (2026-12-19)**, COR-02 no es
  requisito de producción y queda como limitación técnica conocida, sin certificación tributaria del SRI; producción
  sigue **NO-GO** por los demás requisitos vigentes.
  [Evidencia](docs/evidence/RIDE-V1-RECONCILIATION-01.md#cierre-del-alcance-aprobado) y
  [decisión](docs/evidence/RIDE-V1-RECONCILIATION-01.md#decisión-posterior-del-propietario-sobre-cor-02-2026-12-19).
- **SALES-RETURN-CONSUMER-FINAL-NC-01:** F1 de prevención **CLOSED**, implementada mediante
  `SalesReturnInvoiceEligibility`, compartida por creación, modificación y autorización ([SSOT Ventas](docs/functional/sales.md)).
  La implementación general de **F2 permanece FUTURE / DIFERIDA**, sin necesidad operativa demostrada ni autorización
  de desarrollo. Por **decisión expresa del propietario (2026-12-19)**, la contingencia por rechazo fiscal
  definitivamente insubsanable es **no bloqueante para producción del ERP independiente**. Fundamento técnico:
  prevención existente (F1), retransmisión corregida R12 Fase B dentro de su alcance y disponibilidad de asientos
  manuales, que no revierten submayores ni documentos fiscales. Un rechazo insubsanable exige evaluación contable y
  tributaria profesional ([contrato](docs/functional/sales.md#contingencia-por-rechazo-fiscal-insubsanable),
  [cola](docs/agent/work-queue.md#contingencias-operativas-no-bloqueantes)). No acredita conformidad tributaria; el
  freeze ERP V1 se conserva y producción sigue **NO-GO** por los demás requisitos vigentes.
- **Incidencia de Pruebas NC-003, preservada íntegra (no es incidencia de producción):** `DEV-1cef7f35e2`, NC `001-001-000000003`, 6.70 USD,
  2026-12-07, SRI ambiente 1 (pruebas), error 69 (NC no admitida para Consumidor Final). Efectos internos
  conservados (devoluciones 5.98, IVA 0.74, ICE 0.20, IRBPNR 0.02, Caja −6.70, Inventario +4.07); **sin
  regularización ejecutada** ni ajuste de datos. La consulta de solo lectura del propietario en `erp_zh_dev`
  identificó esta única devolución Authorized con documento Rejected; no descarta rechazos futuros.

<a id="requisitos-previos-a-producción"></a>

### Requisitos previos a producción

Producción **NO-GO** hasta satisfacerlos. Detalle y responsables en la
[cola §C](docs/agent/work-queue.md#c-requisitos-previos-a-producción-producción-no-go).

| Requisito | Ámbito | Ficha |
|---|---|---|
| Condiciones legales y operativas del SRI aplicables a la instalación y a cada empresa (no bloquean el cierre técnico y funcional V1) | Administrativo / tributario | [SRI](#facturación-electrónica-sri-ride-y-retenciones) |
| SEC-A01: proxy/IP real, Redis e instancias, BCrypt, límites y bloqueo dirigido | Seguridad / despliegue | [Identidad](#identidad-seguridad-y-sesión) |
| Redis de autorización (SEC-06) conforme al contrato | Seguridad / despliegue | [Identidad](#identidad-seguridad-y-sesión) |
| Revisión de perfiles productivos con `purchases.view` | Seguridad | [Compras](#compras) |
| Exclusión de backfills contables de caja y gastos frente a otra instancia | Contable / despliegue | [Contabilidad](#contabilidad) |
| Transición Coolify, collector del worker y ajuste de carga | Despliegue | [Instalación y operación](#instalación-inicial-operación-y-despliegue) |
| Revisión o depuración de logs de autenticación anteriores a la corrección | Operación | [Identidad](#identidad-seguridad-y-sesión) |

## Riesgos y limitaciones vigentes

Registrados sin autorización de implementación; no constituyen trabajo abierto.

- **Aprobación documental:** elegir `SingleStep`/`MultiStep` en Políticas de documentos bloquea la
  confirmación de Gastos, porque no existe flujo de aprobación
  ([security.md](docs/security/security.md#permisos-vs-política-de-flujo-documental-document-flow-policy-01));
  la aprobación es intención futura en [ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core).
- **Comprobantes sin respuesta concluyente (Caso #32, límites V1 aceptados el 2026-11-04):** se consultan
  durante las 24 h del SRI y nunca se reenvían; un comprobante que no consta recibido permanece en «Requiere
  conciliación» y se escala, sin reenvío ni cierre manual (R32, D1). Una retención anterior al ciclo de
  ADR-036 con origen anulado admite evidencia, no consulta (D2). D3: 0 registros heredados en `erp_zh_dev`;
  otros entornos no verificados. [Contrato](docs/architecture/backend.md#límites-y-finalización).
- **Comprobante que excede el tamaño admitido (R16):** se bloquea antes del envío, sin recuperación
  automática; Ventas no limita líneas (≈ 420 ítems en el peor caso medido). Decisión pendiente del
  propietario ([SRI §5](docs/sri/sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked)).
- **Logs de autenticación anteriores a la protección de datos sensibles:** pueden contener `successorHash` de la
  rotación de refresh token. No se acredita exposición; su revisión depende de la operación de cada entorno.
- **Aislamiento entre empresas tras SEC-03/SEC-04**
  ([contrato](docs/security/security.md#aislamiento-entre-empresas-del-mismo-tenant)):
  `CreateCompanyUserPreferences` es consumidor interno sin marcador de empresa; `INV_E2` no cubre todos los
  módulos ni detecta un marcador TENANT puesto por error, y no impide que un request nuevo omita marcador y
  guard; `IRuntimePermissionAuthorizer.IsAuthorizedAsync` conserva el parámetro `role` sin efecto.
- **Revocación de permisos con caché (SEC-06):** (1) varias instancias exigen `Redis:Required=true`; el
  repositorio no conoce las instancias reales. (2) La política `noeviction` verificada al arrancar evita el
  desalojo de marcas. (3) En el alta de usuario la invalidación termina antes del commit externo. (4) La
  caché de navegación se invalida solo en el proceso local. (5) Escrituras de caché con más de 60 s desde el
  sello se descartan. (6) No cambiar Redis en caliente, restaurar respaldos ni promover réplicas; con memoria
  llena los cambios de permisos responden 503. (7) Un Redis gestionado que bloquee `CONFIG` impide el
  arranque. (8) El Redis productivo (Coolify) no está inspeccionado: si no cumple, la API no arranca.

<a id="estado-por-módulo"></a>

## Estado por módulo

<a id="instalación-inicial-operación-y-despliegue"></a>
<a id="background-processing-y-despliegue"></a>

### Instalación inicial, operación y despliegue

- **Estado:** First Run cerrado; baseline única `20261101012214_InitialProductionBaseline` (GREENFIELD);
  Background Processing implementado y aceptado en aislamiento; despliegue real pendiente.
- **Fuente:** [First Run](docs/architecture/first-run.md), [GLOBAL](docs/architecture/architecture.md#global-immutable-schema-global),
  [DATABASE](docs/database/database.md), [ADR-043](docs/decisions/ADR-043-background-processing-ssot.md),
  [runbook](docs/deployment/README.md).
- **Aceptación:** instalación única validada manualmente por el propietario en `erp_zh_dev` (INEC 2026
  25/224/1048 y SRI cargados); oráculo PostgreSQL de 212 tablas equivalentes; Infrastructure focal 256/256.
  Background Processing: API 20/20 e Infrastructure 4/4 con PostgreSQL 16 y SMTP simulado; Fase D Compose
  4/4, focal 21/21 y smoke Compose aislado PASS.
- **Limitaciones:** las bases que ya aplicaron la baseline no reciben tablas o columnas añadidas después a la
  misma baseline (mismo identificador); toda recreación o SQL aditivo exige autorización expresa. El arranque
  local sobre datos existentes no quedó acreditado; no hay benchmark de producción.
- **Pendientes y producción:** transición Coolify real (inspección, respaldo y autorización), collector del
  worker y ajuste de carga real.

<a id="gov-002--closed"></a>

**Gobierno de errores (GOV-002, CLOSED):** contrato central vigente; dos deudas no
bloqueantes (códigos de módulo sin catalogar y formateador frontend alternativo) en
[error-handling.md](docs/integration/error-handling.md#deudas-conocidas-y-límite-del-cierre). No certifica
cumplimiento exhaustivo de todos los módulos.

<a id="identidad-seguridad-y-sesión"></a>

### Identidad, seguridad y sesión

- **Estado:** CLOSED: login/JWT/refresh, aislamiento y revocación de permisos (SEC-03 a SEC-06), límites de intentos
  (SEC-A01, implementación), suspensión de empresas (SEC-SUSP-01/02b), IAM-V1-F1, F2 y F3 y gate de protección de
  la política de precisión. **IAM-V1-F2 CLOSED (2026-12-22).** Sin siguiente fase IAM autorizada.
- **Fuente:** [Seguridad](docs/security/security.md); administración real por `perm:`.
- **Aceptación:** capacidades Security-01/02 y Session-01/02/03 aprobadas
  ([evidencia](#evidencia-de-aceptación-v1)); IAM-V1-F3 aceptado por el propietario (2026-11-11); IAM-V1-F2
  con aceptación funcional expresa del propietario (2026-12-22): perfiles, resumen de permisos, asignación de
  perfiles, acceso operativo restringido, actualización de permisos y administrador sin perfil.
- **Limitaciones:** las de [riesgos vigentes](#riesgos-y-limitaciones-vigentes); `E2ESeedService` no siembra
  perfiles iniciales; una empresa por defecto parcial ya existente en algún entorno no se repara
  automáticamente (COMPANY-DEFAULT-PROVISIONING-ATOMICITY-01); la recuperación de ventas de una empresa
  suspendida sigue create-only y una pausa mayor a 90 días expone pendientes al error SRI 65.
- **Pendientes:** ninguno funcional en IAM; requisitos de despliegue en **Producción**.
- **Producción:** verificaciones de SEC-A01 en el servidor productivo (IP real tras el proxy y proxies
  confiables, Redis e instancias, `t_bcrypt` en el hardware real, concurrencia/cola/límites, bloqueo temporal
  dirigido K3, HTTPS/`X-Forwarded-Proto` y mensajes 429/503); Redis de autorización conforme a SEC-06; revisión
  de logs de autenticación anteriores.

<a id="empresas-configuración-navegación-e-interfaz"></a>

### Empresas, configuración, navegación e interfaz

- **Estado:** CLOSED/aceptado: perfil, branding y fiscal de empresa; configuración organizacional;
  administración empresarial única; sucursales y bodegas; navegación por permisos e idioma es/en; Design System
  consolidado. Ajustes de cabecera, navegación y condiciones de pago implementados.
- **Fuente:** [Frontend](docs/frontend/frontend.md), [Arquitectura](docs/architecture/architecture.md),
  [preparación de empresa](docs/architecture/company-readiness.md), [precisión](docs/architecture/data-standards.md).
- **Aceptación:** Companies-01, Configuration-01 y Navigation-01/02/03 aprobadas
  ([evidencia](#evidencia-de-aceptación-v1)).
- **Limitaciones:** UIUX-PRICELISTS-TABS-OVERFLOW y UIUX-PERMISSIONS-HEADER-390 registradas sin corregir,
  pendientes de decisión del propietario; hallazgo `LEGACY_REDIRECT_PREFIXES` de NAV-COVERAGE sin corregir;
  los `<Navigate>` existentes no conservan query/hash; excepciones vigentes del DS (controles nativos de Ítems
  y Compras, pestañas de `ConfigTabsLayout` y Kardex, [ADR-047](docs/decisions/ADR-047-historical-tsx-size-debt.md));
  accesibilidad con tecnología asistiva no validada.
- **Ayuda general (DS-HELP-01) — CLOSED (2026-12-22):** `helpKey` en `ErpPageTemplate`/`PageShell`/`ZHScreenHeading`/`ZHModal`, con carga
  diferida, Escape y foco dentro de modales; aplicada a Etiquetas. **Aceptación funcional:** expresa del propietario
  (2026-12-22) de las siete validaciones: ubicación del icono, contenido, funcionamiento en modales, Escape, cierre
  exterior, español/inglés y uso móvil. [Contrato](docs/frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01).
- **Extensión de la ayuda general (DS-HELP-02) — CLOSED (2026-12-22):** 52 ayudas generales es/en sobre el estándar
  DS-HELP-01, en 50 pantallas y 2 modales de Ventas, Compras, Gastos, Inventario, Precios, Terceros, CxC, CxP, Anticipos,
  Caja y Bancos, Contabilidad, Configuración, Accesos, Sucursales, Empleados y Carga inicial; 18 rutas declaran el
  dominio i18n de su ayuda. Sin cambios de backend, API ni reglas de negocio. **Revisión técnica:** favorable, limitada
  al alcance revisado. **Aceptación funcional:** representativa, aprobada por el propietario el 2026-12-22. Commit
  `f011aad`, CI #1377 SUCCESS, verificado de forma independiente. No acredita producción (NO-GO).
  - **Exclusiones de alcance:** sin ayuda general el POS (sin encabezado de pantalla; conserva sus ayudas de campo y
    sección); Recepción de comprobantes, Reportes contables, Reglas contables y Monitor SRI (ya tenían ayuda propia);
    catálogos simples; Cajas registradoras, Cobros de ventas y Políticas de documentos (sin contrato funcional que
    describa sus efectos). La conciliación bancaria no está implementada.
  - **Deuda no bloqueante (hallazgos previos, sin autorización de corrección):** `HELP_KEYS.SALES_EMISSION_SECTION` y
    `SALES_STOCK` sin consumidor; 14 entradas antiguas de Ventas y Compras sin `i18nPrefix` (solo español).
  [Contrato](docs/frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01).
- **Traducciones por dominio (I18N-BUNDLE-01) — CLOSED (2026-12-22):** 6726 claves descargadas bajo demanda; chunk
  inicial de 207.0 KB (límite 650 KB). **Revisión técnica:** independiente y estática, favorable, del núcleo i18n, la
  carga diferida, la integración de rutas y los guardrails; sin defectos bloqueantes dentro del alcance revisado.
  **Aceptación:** expresa del propietario el 2026-12-22. No acredita producción (NO-GO).
  - **Limitaciones aceptadas:** siete pantallas cubiertas exclusivamente por el guardrail estático; las claves sin
    consumidor se conservan agrupadas en `unreferenced` por decisión autorizada del propietario.
  [Contrato](docs/frontend/frontend.md#i18n).
- **Fallos de prueba conocidos, ajenos a esas entregas (observados el 2026-12-19, sin causa corregida acreditada):**
  `AppLayout.test.tsx` (3), `AccountingReportsPage.test.tsx` (2, fecha fija de noviembre de 2026) y e2e
  `expense-form` (1) y `purchases-form` (4). Los 3 de e2e `help-popover` se corrigieron en DS-HELP-02 (fixture sin
  `I18nProvider`; 3/3 PASS el 2026-12-22).
- **Pendientes:** ninguno funcional; UIUX-GLOBAL-ARCHITECTURE-02 bloques 4–5 en
  [ROADMAP](docs/roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1).

<a id="terceros-y-empleados"></a>

### Terceros (clientes y proveedores) y Empleados

- **Estado:** ficha única de terceros CLOSED y aceptada (2026-11-26); protección de navegación con cambios sin guardar
  (BP-NAV-GUARD-01) CLOSED con limitaciones aceptadas. Empleados V1 **CLOSED** (2026-11-26).
- **Fuente:** [Clientes y proveedores](docs/functional/business-partners.md), [Seguridad](docs/security/security.md), [Empleados](docs/functional/employees.md),
  [ADR-050](docs/decisions/ADR-050-employees-v1-architecture.md).
- **Aceptación:** Employees-01 a 05 aprobadas ([evidencia](#evidencia-de-aceptación-v1)); aceptación visual y
  funcional del propietario de Empleados (2026-11-25).
- **Limitaciones:** BP-NAV-GUARD-01: «Salir» del overlay de inactividad, shell AdminCore y fin automático de
  sesión con confirmación abierta. Empleados: la búsqueda de socios no informa el rol Employee; responsive
  (T-14) sin prueba automatizada; `Down` de la baseline sin verificar; la baja con asignaciones futuras se
  bloquea, sin procedimiento de regularización. F-51 (desactivar tercero con documentos en curso) es KEEP por
  decisión del propietario.
- **Abreviatura del tipo de identificación (SRI-ID-TYPE-SHORT-NAME-01) — CLOSED (2026-12-22):** `short_name` en
  `global.sri_id_type`, expuesto como `shortName`. **Revisión:** del consumidor frontend. **Evidencia:** visual del
  formulario y del listado de Clientes, con las abreviaturas CF y RUC correctas. **Aceptación:** expresa del
  propietario el 2026-12-22. **Límite:** la respuesta JSON de la API no se inspeccionó directamente; la aceptación se
  fundamenta en la evidencia funcional y la revisión del código. No acredita producción (NO-GO).
- **Pendientes:** BP-CONSOLIDATION-01-DEBT (deuda no bloqueante); procedimiento de regularización de
  asignaciones futuras de Empleados (decisión del propietario); integración con Spa no autorizada.

<a id="ítems-y-precios"></a>

### Ítems y precios

- **Estado:** Ítems FROZEN; Pricing Engine v2 CLOSED; A1 y reactivación de imagen (FUNC-ITEM-IMAGE-REACTIVATION-01) aceptados.
- **Fuente:** [Ítems](docs/functional/items.md), [infraestructura congelada](docs/architecture/frozen-infrastructure.md).
- **Aceptación:** Items-01 ([evidencia](#cierres-acreditados-y-límites)); E2E visual Product/Service
  Chromium 48/48 ([evidencia](docs/evidence/items-e2e-visual-01/README.md)).
- **ITEMS-LOOKUP-PICKER-FOCUS-RACE-01 — CLOSED (2026-12-22):** reinicio de foco con `useLayoutEffect`,
  conservando `[results]`, dentro de la reapertura puntual autorizada. Regresión: FAIL esperado antes
  (0 selecciones); después, `ItemLookupPicker.test.tsx` 8/8 PASS. ESLint, TypeScript y guardrail documental PASS.
  **Aceptación funcional expresa del propietario (2026-12-22):** comprobada desde Impresión de etiquetas
  mediante ArrowDown y Enter. Reapertura puntual terminada; **Ítems restablecido a FROZEN**.
  ProductPicker de Compras intacto; restantes resoluciones preservadas. Producción permanece **NO-GO**.
- **Limitaciones:** ICE específico sin base física por producto (D2 de ADR-053): FUTURE, fuera del alcance operativo.

<a id="inventario"></a>

### Inventario

- **Estado:** Inventario V1 CLOSED: Kardex canónico, promedio ponderado, ajustes, transferencias y protección del
  asiento Inventario/Kardex en compras (PURCHASES-INVENTORY-POSTING-GUARD-01).
- **Fuente:** [Inventario](docs/functional/inventory.md).
- **Aceptación:** Inventory-01 a 04 ([evidencia](#evidencia-de-aceptación-v1)).
- **Limitaciones:** transferencias sin listado ni detalle (H-3); validación visual del buscador de documento
  del Kardex no acreditada con datos reales.

<a id="compras"></a>

### Compras

- **Estado:** Compras V1 **CLOSED** (2026-11-03); formulario de Nueva compra aceptado (2026-11-26); alcance
  Compras/Gastos (PURCHASES-EXPENSES-SCOPE-V1-01) CLOSED documental; vista previa del transporte distribuido,
  trazabilidad del ICE capitalizado y costo inventariable con impuestos no recuperables (ADR-054, OV-04 PASS)
  CLOSED técnico.
- **Fuente:** [Compras](docs/functional/purchases.md), [ADR-054](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md),
  [matriz QA](docs/evidence/closeouts/purchases-expenses-payables-closeout.md).
- **Aceptación:** Purchases-01 a 05 ([evidencia](#compras-v1-aprobado-y-closed-2026-11-03));
  recepción con documentos SRI auténticos y seguridad de recepción CLOSED (2026-11-08).
- **Limitaciones:** compras locales de mercaderías por comercializadores; supuestos especiales de ADR-054 §3
  fuera del alcance; al cambiar de idioma, los mensajes de validación visibles de Nueva compra conservan el
  idioma anterior hasta revalidar; ICE-CAPITALIZADO sin validación visual manual.
- **Aceptación ampliada de ProductPicker — CLOSED (2026-12-22):** ejecución local por el propietario de
  `npm run test:unit -- src/modules/purchases`: 62/62 archivos PASS, 694/694 pruebas PASS, ProductPicker 14/14 PASS,
  32,22 s, código de salida 0, sin reproducción de la intermitencia. El alcance actual comprende 62 archivos de
  Compras frente a los 63 históricos; no se identificó el archivo de diferencia. PURCHASES-PRODUCT-PICKER-RACE-01
  se mantiene CLOSED. No acredita producción (NO-GO).
- **Pendientes:** preview backend del transporte distribuido (DEBT no bloqueante);
  PURCHASES-SERVICE-LINES-POSTING-DEBT es FUTURE en
  [ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core).
- **Producción:** los supuestos de ADR-054 §3 **no son requisito de producción** por
  [decisión expresa del propietario (2026-12-19)](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19):
  el marco contable (NIC 2 o NIIF para PYMES) lo determina cada empresa; el ICE especializado de fabricantes e
  importadores es FUTURE, fuera del alcance; y la exclusión del ICE discriminado de la base de retención de renta se
  respalda en el artículo 111 del Reglamento de la LRTI. No se declara certificación profesional.
  La [revisión estática de ADR-054 §7](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#7-evidencia-de-revisión-estática)
  acredita fórmulas que excluyen el ICE discriminado, sin defecto funcional demostrado;
  costo inventariable e impuestos no recuperables permanecen CLOSED dentro del alcance aprobado.
  Permanece la revisión de perfiles productivos con `purchases.view`
  ([cola §C](docs/agent/work-queue.md#c-requisitos-previos-a-producción-producción-no-go)).

<a id="purchases-expenses-scope-v1-01--closed-documental-2026-12-09"></a>

**PURCHASES-EXPENSES-SCOPE-V1-01 (CLOSED documental, 2026-12-09):** PURCHASES-SERVICE-LINES-POSTING-DEBT queda
**FUTURE**, fuera del alcance operativo V1, no implementada ni autorizada; la diferencia semántica del preview
backend del transporte distribuido queda como **DEBT independiente no bloqueante**. La prevención del descuadre
Inventario/Kardex permanece CLOSED. Los requisitos de D3 y ADR-054 §3, mantenidos a esa fecha, se
retiraron después ([D3](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#decisión-posterior-del-propietario-sobre-d3-2026-12-19)
y [ADR-054 §8](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19), 2026-12-19).
[Decisión](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).

<a id="gastos"></a>

### Gastos

- **Estado:** CLOSED para el alcance Compras/Gastos/CxP/Pagos; subcategorías por proveedor CLOSED (2026-11-26),
  EXPENSE-CATEGORIES-UX-01 CLOSED, EXPENSE-UI-02 aceptado; EXPENSE-BACKEND-01 y EXPENSE-UX-01 implementados.
- **Fuente:** [Gastos](docs/functional/expenses.md).
- **Aceptación:** Expenses-01/02 ([evidencia](#cierres-acreditados-y-límites)).
- **Limitaciones:** subcategorías sin E2E ni validación con API real; aprobación documental inexistente (ver
  [riesgos](#riesgos-y-limitaciones-vigentes)).

<a id="ventas-caja-y-devoluciones"></a>

### Ventas, caja y devoluciones

- **Estado:** Ventas V1 aprobadas; condición de pago, reembolso por defecto, presentación del costo, precisión
  operativa y prevención de devoluciones no admitidas (F1) CLOSED; cálculo fiscal ADR-053 **ACCEPTED — CIERRE
  TÉCNICO CONDICIONADO** (2026-12-07).
- **Fuente:** [Backend / Ventas](docs/architecture/backend.md), [CxC](docs/functional/receivables.md),
  [ADR-053](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md).
- **Aceptación:** Sales-04/05/06 y Caja-01/02/03 ([R3](#r3--caja-y-ventas-de-contado--closed-2026-10-28));
  validación operativa OV-04 a OV-12 en `erp_zh_dev` con conciliación integral PASS
  ([OV-10/OV-11](#adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07)).
- **Limitaciones:** D1 — riesgo residual aceptado del extremo de 80 líneas sin emisión; D2 — ICE específico
  excluido del alcance operativo; retransmisión corregida de históricos rechazados y NC que liquide descuento
  histórico de 6 decimales; facturas de Pedidos con condición de crédito congelada; el reembolso por defecto
  no tiene prueba manual en el ERP.
- **FUTURE:** D2 (ICE), RECEIVABLES-MULTI-COLLECTION-01 y F2 de devoluciones, sin desarrollo autorizado, en
  [ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core).
- **Producción:** D3 de ADR-053 **cerrada** por
  [decisión expresa del propietario (2026-12-19)](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#decisión-posterior-del-propietario-sobre-d3-2026-12-19):
  la diferencia entre el redondeo del total exacto y la suma de los componentes declarados es inherente al criterio
  monetario aprobado; no se declara certificación tributaria independiente. Motor fiscal, precisión, conversiones, liquidación
  y consistencia financiera permanecen CLOSED técnicamente, sin nueva auditoría ni modificación del motor.
  El rechazo fiscal insubsanable de devoluciones es
  [contingencia operativa no bloqueante](docs/agent/work-queue.md#contingencias-operativas-no-bloqueantes) (2026-12-19).

<a id="adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07"></a>

**ADR-053 — OV-10 y OV-11 (2026-12-07):** dos NC 04 autorizadas por el SRI de Pruebas, con XML almacenados,
verificadas en solo lectura sobre `erp_zh_dev`; conciliación integral PASS (26 asientos Posted, 0
obligaciones Pending/Failed). La cabecera `sales_receivables.status` de la CxC 012 permanecía «pending»
con saldo 0.49 en cuotas 0.25 + 0.24. El extracto conciliado en el ERP no acredita disponibilidad bancaria real.

<a id="pedidos-de-venta"></a>

### Pedidos de venta

- **Estado:** versión actual (pedido, facturación completa y trazabilidad) **CLOSED** (2026-11-28); ZH-SALES-ORDER-UI-01 implementado.
- **Fuente:** [Pedidos](docs/functional/sales-orders.md), [ADR-049](docs/decisions/ADR-049-sales-order-v1-architecture.md).
- **Limitaciones:** facturación completa (sin parcial); facturar exige turno de caja abierto; sin reservas,
  preparación ni entregas; condición de crédito congelada no se normaliza a Contado.
- **Pendientes:** siguiente versión en [ROADMAP](docs/roadmap.md), sin autorización.

<a id="facturación-electrónica-sri-ride-y-retenciones"></a>

### Facturación electrónica SRI, RIDE y retenciones

- **Estado:** ElectronicDocuments V1 implementado, aprobado y **FROZEN**
  ([infraestructura](docs/architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri)):
  XML 01/04/07, XSD, firma PKCS#12/XAdES-BES, SOAP, RIDE, persistencia, reintentos, recuperación y
  conciliación. RIDE-V1-RECONCILIATION-01 CLOSED técnico y funcional (2026-12-09). Retenciones 2/2 aprobadas.
- **Fuente:** [cumplimiento SRI vigente](docs/sri/sri-2.34-compliance-closure.md),
  [arquitectura SRI](docs/sri/electronic-compliance-architecture.md), [Backend — RIDE](docs/architecture/backend.md#ride).
- **Aceptación real en Pruebas:** facturas 01 autorizadas en `celcer`; dos NC 04 autorizadas verificadas el
  2026-12-07 ([OV-10/OV-11](#adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07));
  retención 07 `001-001-000000001` autorizada el 2026-11-04
  ([Retentions-02](#retentions-02--autorización-real-en-pruebas-2026-11-04)).
  ElectronicDocuments-04 a 07 aprobadas ([evidencia](#evidencia-de-aceptación-v1)); la retransmisión
  corregida se aprobó con SRI simulado y el reenvío corregido real es evidencia futura oportunista, no
  requisito V1.
- **Limitaciones:** Caso #32 y R16 ([riesgos](#riesgos-y-limitaciones-vigentes)); salud técnica SRI por
  proceso (reinicio o varias instancias → vistas independientes) y ConsultaComprobante no observada; R11
  `Signed` sin evidencia de recepción; hosts no oficiales bajo responsabilidad de configuración;
  COR-02: en los escenarios excepcionales de [Backend — RIDE](docs/architecture/backend.md#ride) los pagos se emiten sin
  plazo/unidadTiempo, sin defecto funcional demostrado en la operación ordinaria
  ([decisión 2026-12-19](docs/evidence/RIDE-V1-RECONCILIATION-01.md#decisión-posterior-del-propietario-sobre-cor-02-2026-12-19)).
- **Incidencia de Pruebas:** facturas 010-013 del 01/11; causa sin confirmar, sin defecto actual demostrado. Registro conservado, sin trabajo activo ni reenvios.
- **Producción:** RIDE, XML y proyección ordinaria de plazos permanecen CLOSED técnicamente. Por
  [decisión expresa del propietario (2026-12-19)](docs/sri/sri-2.34-compliance-closure.md#9-clasificación-de-los-asuntos-externos-2026-12-19),
  los asuntos externos del SRI **no bloquean el cierre técnico y funcional V1** y se conservan como condiciones previas a
  habilitar producción: R21/R22/R23, implementación terminada, con aceptación externa no acreditada y condicionada a las
  designaciones de cada empresa; resoluciones reales del piloto, configuración empresarial; R19/Anexo 26, implementación
  terminada, con registro del proveedor y exigibilidad como obligación administrativa de ZH Technologies; catálogo ATS,
  mantenimiento tributario y comprobación de vigencia, sin declarar conformidad de valores no verificados. Siguen vigentes las
  [limitaciones de §5](docs/sri/sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked).

<a id="finanzas"></a>

### Finanzas: cuentas por cobrar, cobros, cuentas por pagar, pagos y anticipos

- **Estado:** CxC, cobros y anulación documental de cobros CLOSED; CxP y pagos CLOSED para su alcance; anticipos de
  proveedores aprobados; **Anticipos de clientes V1 CLOSED** (2026-11-27); **devoluciones y anticipos de clientes
  (SALES-RETURN-CUSTOMER-ADVANCE-01) CLOSED** (2026-12-22).
- **Fuente:** [CxC](docs/functional/receivables.md), [Anticipos](docs/functional/customer-advances.md),
  [ADR-052](docs/decisions/ADR-052-customer-advances-v1-architecture.md), [ADR-035](docs/decisions/ADR-035-supplier-payment-unapplied-advance.md),
  [matriz QA CxC](docs/evidence/closeouts/receivables-collections-closeout.md).
- **Aceptación:** Finance-01 a 06 ([evidencia](#evidencia-de-aceptación-v1)); prueba operativa del propietario
  del ciclo bancario de Anticipos de clientes (2026-11-27); aceptación funcional del propietario de
  SALES-RETURN-CUSTOMER-ADVANCE-01 (2026-12-22).
- **Devoluciones y anticipos de clientes (SALES-RETURN-CUSTOMER-ADVANCE-01, B01–B06) — CLOSED (2026-12-22):**
  implementación completa (2026-12-20 a 2026-12-22). **Revisión:** B01–B06 con revisión técnica favorable dentro del
  alcance revisado (revisión técnica focalizada de B01–B04; B05 y ADR-060 revisados en su entrega). **CI:** #1369–#1373
  SUCCESS. **Aceptación funcional:** aprobada por el propietario el 2026-12-22. Alcance:
  - B01 — el crédito de devolución ajusta las cuotas existentes de la CxC sin recrearlas
    ([CxC](docs/functional/receivables.md#devolución-y-anulación)).
  - B02 — origen `SalesReturn` en el mismo libro, saldo financiero y utilizable separados y consumo solo con la nota de
    crédito electrónica autorizada ([Anticipos §1](docs/functional/customer-advances.md#1-modelo)).
  - B03 — la autorización acredita la CxC hasta su saldo vigente y crea el anticipo por el excedente, sin caja ni
    asignaciones del cliente, con el anticipo explícito en el hecho `Sales/SalesReturn`
    ([Ventas](docs/functional/sales.md#liquidación-automática-de-la-devolución)).
  - B04 — total = cobros reales + anticipos aplicados + deuda comercial; consumo en la transacción única de la
    confirmación y restitución al anular ([Ventas](docs/functional/sales.md#aplicación-de-anticipos-del-cliente-al-confirmar),
    [Anticipos §4.1](docs/functional/customer-advances.md#41-aplicación-directa-a-una-factura-de-venta)). Las ventas de
    un mismo punto de emisión se serializan durante la confirmación.
  - B05 — trazabilidad: origen, saldo financiero y utilizable diferenciados; la liquidación persistida de la devolución
    identifica el anticipo generado y la navegación documental respeta los permisos de cada documento
    ([Anticipos §11](docs/functional/customer-advances.md#11-pantallas), [Ventas](docs/functional/sales.md#liquidación-automática-de-la-devolución)).
  - B06 — [ADR-060](docs/decisions/ADR-060-sales-authorization-sequence-transaction.md) es el contrato vigente de
    secuenciales en la autorización de Ventas: captura dentro de la transacción, reversión íntegra antes del commit,
    número consumido después del commit y nunca liberado por una cancelación, SRI después del commit
    ([infraestructura congelada](docs/architecture/frozen-infrastructure.md#secuencias-documentales)).
- **Evidencia:** B01–B03 publicadas; B04 `0ab40e5` con correcciones `22e5f93`, CI #1369 SUCCESS; concurrencia y
  rollback del secuencial `bc9612a`, CI #1370 SUCCESS; escenarios de estrés `e844982`, CI #1371 SUCCESS (acredita el
  pipeline del commit: la suite de estrés es manual, fuera del CI ordinario con la constante `ERP_SALES_STRESS`, y ese
  resultado no acredita su ejecución); B05 `f2572a7`, revisión favorable, CI #1372 SUCCESS; ADR-060 `d4951d6`, revisión
  favorable, CI #1373 SUCCESS (verificado independientemente); B01–B04, revisión técnica focalizada favorable.
- **Requisitos operativos de empresas ya aprovisionadas:** agregar la línea Haber 2.1.01.002 a la regla
  `Sales/SalesReturn` ([Accounting §28](docs/functional/accounting.md#28-anticipos-de-clientes-customer-advances-v1-ca-f2))
  y la línea Debe 2.1.01.002 «Anticipo de clientes» a la regla `Sales/InvoiceIssued`, y configurar la forma de pago SRI
  de anticipos en Configuración → Empresa → Ventas antes de facturar electrónicamente con anticipos. Aceptación operativa
  en empresas reales no acreditada.
- **Limitaciones:** una CxC con cuotas desalineadas por datos heredados rechaza el crédito de devolución y los
  anticipos (no se reparan datos); las cuentas y reglas de empresas reales no se inspeccionaron; bases que
  aplicaron la baseline antes de incorporar los anticipos de clientes o su origen por devolución pueden carecer de sus
  tablas o columnas; el saldo de una devolución sin nota de crédito electrónica autorizada (incluida la de factura física)
  queda bloqueado; el formulario de cobro admite
  una sola factura; la devolución de cobros ordinarios sigue fuera.
- **FUTURE:** RECEIVABLES-MULTI-COLLECTION-01; fuera del alcance V1 ([ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core)).

<a id="contabilidad"></a>

### Contabilidad

- **Estado:** CLOSED: plan de cuentas (integridad, bloqueo entre módulos y UX), reglas y su bloqueo, asientos,
  reportes profesionales y cierre anual.
- **Fuente:** [Accounting](docs/functional/accounting.md).
- **Aceptación:** Accounting-01 a 08 ([evidencia](#evidencia-de-aceptación-v1)).
- **Limitaciones:** los backfills de caja y gastos no comparten el lock del plan de cuentas; el origen
  documental del asiento de saldos a favor sigue sin resolver.
- **Producción:** validar la exclusión de los backfills contables de caja y gastos frente a otra instancia
  operativa.

<a id="carga-inicial"></a>

### Carga inicial

- **Estado:** CLOSED; InitialLoad-01 a 07 aprobadas.
- **Fuente:** [Carga inicial](docs/functional/initial-load.md).
- **Aceptación:** [R1](#r1--arranque-carga-inicial-apertura-contable-y-usuario-limitado--closed-2026-10-28) e
  [InitialLoad-05](#aprobaciones-de-capacidades-v1-2026-11-04-a-2026-11-26).
- **Limitaciones:** el cierre irreversible de la carga y la liquidación total de saldos iniciales no se
  ejecutaron en la aceptación.

<a id="etiquetas"></a>

### Etiquetas (ZH Label Engine)

- **Estado:** motor, administración, diseñador, generación desde el formulario central (`/labels/print`) y desde Ítems
  implementados y técnicamente CLOSED; **motor, UX y UI aceptados funcionalmente por el propietario (2026-12-19)**.
  Ampliación posterior a la matriz V1: no altera el freeze ni autoriza producción.
- **Fuente:** [contrato](docs/architecture/label-engine.md), [ADR-059](docs/decisions/ADR-059-label-engine-architecture.md),
  [alcance](docs/specifications/label-engine-v1-design.md).
- **Validación física (L5):** **parcialmente aceptada**, no bloqueante para producción del ERP independiente. Impresión en
  Gainscha GA-2408T (203 DPI, 32 × 25 mm) y PDF en hoja visualmente conformes; medición y escaneo de la última
  impresión térmica confirmados por el propietario; impresión convencional diferida por falta de equipo
  ([evidencia](docs/architecture/label-engine.md#validación-física-l5)).
- **Limitaciones:** generación desde Compras e Inventario (L4) no iniciada y fuera del alcance autorizado; barcode de
  presentación sin tipo registrado en Ítems; una base ya migrada no recibe `label_context_defaults.is_active`.
- **LABELS-UX-01/02/03 — CLOSED documental (2026-12-22):** dictamen favorable de revisión estática
  independiente de ChatGPT del 2026-12-22, comunicado por el propietario. Aceptación funcional del motor,
  UX y UI del 2026-12-19 y aceptación visual de UX-03 del 2026-12-22 registradas; sus dos ajustes menores
  están satisfechos. Pendientes de revisión retirados. No se acredita aprobación de CI #1384.
- **Pendientes:** [cola §A](docs/agent/work-queue.md#a-aceptaciones-y-validaciones-funcionales).
- **LABELS-UX-03 — CLOSED (2026-12-22):** columnas 65/35 en `/labels/print`,
  revisión a todo el ancho y barra inferior persistente adaptable. Flujo operativo y PDF preservados.
  Ajustes finales: tablas compactas por producto y datos resueltos, configuración lateral reorganizada,
  revisión sin duplicación de configuración explícita coincidente. Aceptación visual expresa del propietario
  condicionada únicamente al ancho de N° y a variantes sin separador cuando no hay descripción;
  ambos ajustes menores satisfechos (ancho y no división de N°; formato de variante ya implementado y con regresión).
  Validación técnica: unitarias 24/24 PASS; responsive con varios productos a 1440/390 px 2/2 PASS;
  TypeScript, ESLint afectado, guardrail documental y `git diff --check` PASS.
  Se conserva la confirmación del propietario sobre `labels.generate` en `settings.system`, L5 térmica y las
  aceptaciones anteriores; impresión convencional diferida. Producción NO-GO.

<a id="dashboard-documentación-api-y-ci"></a>

### Dashboard, documentación API y CI

- **Estado:** Dashboard-01 aprobado; documentación API (API-DOC-V1) publicada, **no CLOSED**; distribución del CI
  backend y activación selectiva CLOSED (2026-12-11).
- **Fuente:** [Enforcement](docs/architecture/enforcement.md), [Backend CI](docs/testing/backend-tests.md).
- **Pendientes:** deuda técnica de API-DOC (F-04 a F-44 listados como deuda, más F-34) y API-DOC-F01-DATOS-HISTORICOS;
  evidencia de definición vigente de F-20/F-24/F-32 y de perfiles CI backend y mixto.
  CI-SELECTIVE-ARCHITECTURE-01 es deuda no bloqueante de eficiencia. Intermitencia OpenAPI: incidencia
  histórica sin causa ni defecto actual confirmado; falso positivo conservador del selector de seguridad sin corregir.
- **Redis (SEC-06):** la prueba de reinicio exige `PING` en el contenedor y desde el host por el puerto publicado, con
  límite y diagnóstico. El mecanismo del fallo intermitente que motivó ese control (`RedisConnectionException` tras
  reiniciar el contenedor) no se reprodujo y sigue **sin demostrar**.
- **Finalización concurrente de retenciones:** el resultado se guarda bajo el bloqueo de la retención
  ([contrato](docs/functional/retentions.md#límites-y-finalización)). La atribución de la intermitencia de `Test8_D`
  (`OriginFinalized`) a esa carrera es inferida.
- **Hallazgos funcionales residuales de API-DOC-V1 (clasificación del propietario, 2026-12-20):** no cierra la
  iniciativa. F-20, F-24 y F-32: **EVIDENCIA INSUFICIENTE**; solo constan sus identificadores, sin
  descripción vigente de obligación, comportamiento e impacto para investigar de forma focal. No se exige
  reconstruir información histórica eliminada ni se consideran corregidos o defectos activos demostrados.
  La deuda restante se conserva.

  | Hallazgo | Clasificación | Resolución |
  |---|---|---|
  | F-03 | KEEP | `ReverseCollection` es el permiso del flujo específico de reversión de cobros |
  | F-30 | CLOSED técnico (2026-12-22) | El historial de configuración consulta y devuelve la misma paginación efectiva (`page` mínimo 1, `pageSize` 1–200); el desplazamiento se calcula en `long` y una página fuera del total devuelve una colección vacía con `TotalCount` conservado. Revisión independiente aprobada; `ConfigurationChangeLogTransactionalIntegrityTests` 5/5 PASS (PostgreSQL real) y `GetConfigurationChangeLogQueryHandlerTests` 8/8 PASS. No acredita producción (NO-GO) |
  | F-31 | KEEP | El bloqueo persistente de la política de precisión al rechazar el cambio es intencional |
  | F-34 | DEBT no bloqueante | Inconsistencias de códigos HTTP en la carga inicial (`Confirm`, `Validate`, `Upload`); sin corrección autorizada |
  | F-41 | KEEP | La edición de una lista de precios es atómica: un rechazo descarta todos los cambios |
  | F-49 | KEEP | `ResolveItem` es una búsqueda: sin coincidencia responde 200 con `data` nulo |

**Activación selectiva del CI (DEUDA NO BLOQUEANTE):** todo cambio de `architecture-grandfather.json` exige el perfil completo; verificar su
reducción requiere historial en `ci-gate` y nueva detección (`changes` ya usa `fetch-depth: 0`), sin autorización
(CI-SELECTIVE-ARCHITECTURE-01).

<a id="integración-zh-platform"></a>

### Integración ZH Platform

ERP FIRST y Standalone independiente se mantienen; Platform no añade requisitos de producción V1.

| Fase | Estado | Fuente | Pendiente |
|---|---|---|---|
| F0 | CLOSED / APROBADO (2026-12-11); registro D01–D20 y contrato F0-D01–F0-D09 incorporados sin alterar su texto | [contrato F0](docs/platform/erp-platform-integration-architecture.md) | — |
| F1 | IMPLEMENTADA; catálogo funcional | [Contratos](docs/integration/contracts.md#catálogo-funcional--get-apiintegrationv1catalog-zh-platform-f1) | Limitación RBAC: nombres Contador/Facturador no expuestos, sin autorización de cambio |
| F2 | IMPLEMENTADA Y AUDITADA; identidad técnica de integración | [Seguridad](docs/security/security.md#identidad-técnica-de-integración-zh-platform-f2--implementado) | Revocación por variables exige reiniciar instancias; límite por identidad distribuido solo con Redis |
| F3 | CERRADA TÉCNICAMENTE; cumplimiento comercial local | [ADR-055](docs/decisions/ADR-055-commercial-entitlements-local-enforcement.md) | Revocación entre instancias depende de Redis |
| F4 (A y B) | IMPLEMENTADA; límites cuantitativos y aprovisionamiento | [ADR-056](docs/decisions/ADR-056-commercial-quantitative-limits.md), [ADR-057](docs/decisions/ADR-057-automated-tenant-provisioning.md) | Auditoría independiente y aceptación no acreditadas; códigos comerciales no declarados en OpenAPI |
| F5-A, F5-B1, F5-B2 | IMPLEMENTADAS; frontera financiera, identidad operativa y facturación integrada | [ADR-058](docs/decisions/ADR-058-financial-integration-security-boundary.md), [Seguridad](docs/security/security.md#frontera-financiera-zh-platform-f5-a) | Auditoría independiente y aceptación del propietario no acreditadas; cierre de la caja dedicada (decisión operativa); comprobación normativa del momento de emisión en servicios recurrentes (requisito previo a producción) |
| F5-C | IMPLEMENTADA; cobros integrados | [Seguridad](docs/security/security.md#cobros-integrados-zh-platform-f5-c) | Auditoría independiente y aceptación no acreditadas; limitaciones vigentes: reversas, anticipos, retenciones, conciliación bancaria y cuentas autorizadas por cliente técnico fuera del contrato |
| F6-A | IMPLEMENTADA; validación transversal sin cambios de código productivo (pruebas 4/4) | `PlatformManagedSaasLifecycleHttpTests` (api-01), `PlatformFinanceStandaloneTransversalHttpTests` (api-03) | Auditoría y aceptación no acreditadas; medición de rendimiento pendiente |
| F6-B | PENDING de Platform operativo | [contrato F0](docs/platform/erp-platform-integration-architecture.md) | Validación cruzada con Platform real; no es requisito de producción del ERP Standalone |

Bases ya migradas no reciben `identity_users.kind`, las columnas `max_*` ni las tablas de F3 (misma baseline);
toda instalación limpia o SQL aditivo exige autorización expresa.

<a id="spa"></a>

### Spa V1.1

Planificación documental completa y [ADR-051](docs/decisions/ADR-051-spa-v1.1-architecture.md) ACCEPTED
**No implementado; F0–F8 sin autorización.** Condiciones
COND-01..13, O-14, O-24/V-01 y validaciones técnicas, jurídicas y fiscales pendientes en su alcance
([cola §D](docs/agent/work-queue.md#d-ampliaciones-futuras-no-autorizadas)).

# Evidencia de aceptación V1

Registros que acreditan la matriz funcional 75/75. Cada uno conserva su alcance, fecha, aprobación y límites;
las marcas `[V1-APPROVED:*]` identifican la capacidad aprobada.

## Cierres acreditados y límites

| Ámbito | Estado y límites |
|---|---|
| Ítems (A1) | CLOSED |
| Costo negativo (A2) | CLOSED |
| Inventario (B1/B2) | CLOSED; [evidencia](#inventario-v1--cuadre-monetario-compraskardexcontabilidad--closed-2026-10-26) |
| First Run | Cerrado; [SSOT](docs/architecture/first-run.md) |
| Suites PostgreSQL de Inventario (QA-INVENTORY-INFRA-SUITES-01) | CLOSED; 39/39 PASS |
| Compras/Gastos/CxP/Pagos (2026-09-12) | CERRADO para ese alcance; [matriz QA](docs/evidence/closeouts/purchases-expenses-payables-closeout.md). No cierra ampliaciones posteriores ni Accounting global |
| CxC y cobros (2026-10-27) | **CLOSED** para su alcance; [SSOT](docs/functional/receivables.md) y [matriz QA](docs/evidence/closeouts/receivables-collections-closeout.md) |
| Distribución canónica de costos de Compras y precisión de prorrateo (2026-10-26) | CLOSED; `PurchaseCostDistribution` es la única autoridad ([SSOT](docs/functional/purchases.md)) |
| Entrada única de NC de compra (2026-10-27) | CLOSED; [Compras §§6–7](docs/functional/purchases.md#6-nota-de-crédito-del-proveedor--entrada-única) |
| Ventas A3–A8 (borrador atómico, ICE/IRBPNR en devoluciones, barcode de presentación, guardas de bodega, concurrencia y retry de autorización) (2026-10-27) | CLOSED; A5 gate independiente 10/10 PASS en PostgreSQL real; [Ventas](docs/functional/sales.md#búsqueda-por-barcode-de-presentación-a5) |
| Recuperación comercial A9 (2026-10-27) | **CLOSED**, solo alcance create-only de [Sales recovery](docs/architecture/backend.md#lotes-fairness-y-ownership) |
| Pricing, BP, ElectronicDocuments e infraestructuras FROZEN | Conservan sus cierres y límites; [infraestructuras](docs/architecture/frozen-infrastructure.md) |

No usar estos resultados como evidencia de que el árbol actual pasó una suite.

## R1 — Arranque: carga inicial, apertura contable y usuario limitado — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, con datos sintéticos,
aprobado expresamente por el propietario: **5/5 PASS** en #37 IL-1, #6 IL-2/IL-3, #7 IL-4, #8 IL-5/IL-6
con apertura contable, cobro y pago parcial, y #3 usuario con perfil limitado. Dos BUG REAL corregidos con
regresión RED → GREEN (aviso de catálogo de IL-1 y fecha de factura de CxC de saldo inicial).
Límites: no se ejecutó el cierre irreversible de la carga inicial ni la liquidación total de saldos iniciales.
[Evidencia](docs/evidence/r1-initial-load-e2e-01/README.md).

## R2 — Compras XML, retención, NC de proveedor, ajuste y transferencia — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, aprobado expresamente por el propietario:
**5/5 PASS** en #14 compra desde XML, #31 retención funcional con CxP neta 24.95, #16 NC de
proveedor con devolución parcial, #10 ajuste de egreso con anulación y #11 transferencia entre bodegas;
aislamiento entre empresas PASS. Límites: XML autorizado servido desde un mock local; la transmisión
electrónica de la retención no se acredita en este registro (la autorización real 07 consta en
[Retentions-02](#retentions-02--autorización-real-en-pruebas-2026-11-04)); H-2 y H-3 diferidos. [Evidencia](docs/evidence/r2-purchases-inventory-e2e-01/README.md).

## R3 — Caja y ventas de contado — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, aprobado expresamente por el propietario:
**6/6 PASS** (#17 venta de contado con vuelto, #19 devolución con reembolso en efectivo, #22
movimiento manual, #23 depósito bancario, #21 cierre con arqueo y #39 reporte conciliado); aislamiento entre
empresas PASS. Tres BUG REAL corregidos (turno por empresa, sobregiro de caja y total contado del arqueo).
Límites: sin transmisión SRI ni segundo usuario; anomalías históricas de los asientos 20 y 21 conservadas.
[Evidencia](docs/evidence/r3-cash-sales-e2e-01/README.md) ·
[Turnos de caja](docs/functional/cash-banks.md#turnos-de-caja-uno-por-empresa-y-sin-sobregiro).

## R4 — Contabilidad — CLOSED (2026-10-28)

Validación UI/API/PostgreSQL en `erp_zh_test`, empresa B: #26 manual y reverso, #27 Diario, Mayor, Balance y
Resultados conciliados, #28 fallo controlado y reproceso a Posted, #42 períodos 2027. El propietario aprueba
**4/4 PASS** y autoriza el cierre, limitado a esos cuatro escenarios; el cierre 2026 quedó bloqueado
correctamente por ejercicio no terminado. [Evidencia](docs/evidence/r4-accounting-e2e-01/README.md).

## Inventario V1 — cuadre monetario Compras/Kardex/Contabilidad — CLOSED (2026-10-26)

El importe de `TotalLineCost` se conserva entre Compras, Kardex y Contabilidad; la anulación revierte el
importe original y un registro anterior ambiguo se rechaza sin efectos parciales. Alcance: compras de Product
inventariable. Seis pruebas focales PASS.
[SSOT Inventario](docs/functional/inventory.md#4-valoración-promedio-ponderado).

## Caso #20 — CLOSED integral por aprobación del propietario (2026-11-03)

**CASO-20-CLOSE:** el propietario aprueba expresamente el cierre integral de la anulación documental de
cobros, con 11 escenarios API/PostgreSQL PASS (permisos, aislamiento, concurrencia, período cerrado, destinos
bancario y de caja, históricos sin trazabilidad) y 3 PASS de contabilización, más la aceptación funcional
manual del 2026-11-03. Límites: TestServer con JWT y contexto sintéticos; sin login real.

## Caso #32 — IMPLEMENTADO — V1 APROBADO (2026-11-04)

Recuperación y conciliación de respuestas inciertas del SRI. **ED-V1-CLOSE-04 — V1 aprobado por el
propietario `[V1-APPROVED:ElectronicDocuments-04]`**, con las decisiones D1 (sin reenvío ni cierre manual) y
D2 (retenciones anteriores a ADR-036 con evidencia sin consulta); D3 sin casos heredados en `erp_zh_dev`.
Evidencia: reconsulta real sin reenvío en `celcer` (SRI-INCIDENT-01), autorización HTTP 3/3 y PASS de
conciliación, auditoría y aislamiento. [Contrato](docs/architecture/backend.md#límites-y-finalización).

## SRI 2.34 R12 Fase B — corrección y retransmisión 01/04/07 — ACEPTADO V1 (2026-11-04)

Única salida de `Rejected` mediante comando
explícito del Monitor con permiso, motivo, idempotencia y evidencia versionada. **ED-V1-CLOSE-07 (2026-11-04)
— V1 aprobado por el propietario `[V1-APPROVED:ElectronicDocuments-07]`**, con SRI simulado: Application
71/71, PostgreSQL 15/15, HTTP 3/3. La simulación acredita solo corrección y retransmisión.

## SEGURIDAD — SEC-06: revocación de permisos con caché — CLOSED (2026-10-27)

Sello de versiones, invalidación en dos fases fail-closed y Redis de autorización `noeviction`, sin RDB/AOF y
primario sin réplicas. Gate independiente del propietario PASS; **SEC-06 CLOSED**.
Sin despliegue: el Redis productivo no fue verificado ([riesgos](#riesgos-y-limitaciones-vigentes)).

## SEC-A01 — límites de intentos de login — IMPLEMENTACIÓN V1 CLOSED / DESPLIEGUE: VERIFICACIONES PENDIENTES (2026-11-03)

Admisión previa al handler en `login` y `global-login` con reservas atómicas por cuenta e IP.
Identity guardrails PASS. Cierre de la implementación aprobado expresamente por el propietario.
Despliegue: PRODUCCIÓN NO-GO solo hasta completar las comprobaciones de configuración del servidor productivo
listadas en [Identidad](#identidad-seguridad-y-sesión).
[Contrato](docs/security/security.md#límites-de-intentos-de-login-sec-a01--implementación-v1-closed--verificaciones-de-despliegue-pendientes).

## Compras V1 aprobado y CLOSED (2026-11-03)

Compras V1 (Purchases-01 a 05) aprobado y CLOSED por el propietario. El cierre no cubre entregas posteriores, SRI ni
ampliaciones FUTURE; la deuda de Vitest de Compras (fallos deterministas en plazos XML y uno intermitente bajo
carga) no se declara PASS.

## Contabilidad y Retenciones

Accounting: continuidad, períodos, asientos manuales, reglas, reportes, ajustes, caja y cierre anual
implementados y documentados en [Accounting](docs/functional/accounting.md).
Retenciones: emisión, XML/RIDE, transmisión y anulación asistida implementados en el alcance de
[Backend](docs/architecture/backend.md).

## Retentions-02 — autorización real en Pruebas (2026-11-04)

**Retentions-02 APROBADA [V1-APPROVED:Retentions-02]** con evidencia real: retención 07 `001-001-000000001`,
compra origen `001-001-000006222`, SRI Pruebas, **AUTORIZADO** el 2026-11-04T13:56:35-05:00, XAdES descargado y
RIDE comprobados. La aprobación funcional no sustituye los controles de
seguridad, despliegue y operación.

## Aprobaciones de capacidades V1 (2026-11-04 a 2026-11-26)

Capacidades aceptadas en el alcance de la matriz V1.

| Capacidad | Evidencia principal |
|---|---|
| Perfil, branding y fiscal interno [V1-APPROVED:Companies-01] | HTTP: guardar y reabrir con nueva sesión conserva identidad, fiscal, idioma y branding; logos verificados al descargar. R21/R22 con resoluciones reales sigue como pendiente externo |
| Configuración organizacional [V1-APPROVED:Configuration-01] | Persistencia, catálogo de keys/scopes, auditoría con actor real, 422 sin alterar historial, 403/401 |
| Carga inicial [V1-APPROVED:InitialLoad-05] | 9 casos PostgreSQL de cierre (Enabled/Disabled, idempotencia, blockers sin rastro, rechazos posteriores) y 8 Application del guard |
| KPIs reales del ERP [V1-APPROVED:Dashboard-01] | KPIs calculados desde datos operativos reales |
| Sesión operativa y preferencias [V1-APPROVED:Session-02] | Cobertura existente de sesión y preferencias |
| Administración de acceso [V1-APPROVED:Security-01] | Alta de membership, sucursales, perfiles y autorización por HTTP con dos perfiles reales |
| Login, JWT y refresh [V1-APPROVED:Session-01] | Rotación y reuso de familia persistidos por HTTP |
| Menú con permisos [V1-APPROVED:Navigation-01] | `/me/menu` real por perfil, con exclusión del destino opuesto |
| Design System y tablas compactas [V1-APPROVED:Navigation-02] | Chromium 2/2 a 390/1440 px con fuentes e iconos reales |
| Interfaz español/inglés [V1-APPROVED:Navigation-03] | Pantalla Empresa (ocho pestañas) y Dashboard; i18n 21/21 y perfil 5/5 |
| Pausa total de emisión por empresa y reanudación explícita [V1-APPROVED:ElectronicDocuments-05] | SRI-TOGGLE-02/04/06/07/08 |
| Salud técnica SRI centralizada [V1-APPROVED:ElectronicDocuments-06] | Monitor por host y servicio; límites en la ficha SRI |
| Anticipo/remanente [V1-APPROVED:Finance-05] | Pago 320, aplicación 300 y `SupplierCredit` 20 con un asiento; anticipo 100 aplicado, reembolsado y revertido sin duplicados |
| Reembolso/reversa [V1-APPROVED:Finance-06] | Reembolso bancario parcial y reversa espejo con cuenta congelada |
| Plan y reglas [V1-APPROVED:Accounting-05] | CRUD persistido de plan y reglas por HTTP, bloqueo de cuentas referenciadas y aislamiento |
| Modo operativo [V1-APPROVED:Accounting-06] | Decisión explícita Enabled con vigencia; Disabled bloqueado por pendientes y retroactividad |
| Continuidad/lote [V1-APPROVED:Accounting-07] | Lote mixto Failed/Posted, deduplicación, concurrencia sin doble asiento |
| Cierre anual [V1-APPROVED:Accounting-08] | Ejercicio 2025 cerrado y publicado sin duplicar resultado |
| Ficha laboral, BusinessPartner y catálogos laborales [V1-APPROVED:Employees-01] | Aceptación visual y funcional del propietario |
| Ciclo laboral, baja, reincorporación e historial [V1-APPROVED:Employees-02] | PostgreSQL 29/29 |
| Asignaciones a sucursales y vigencia temporal [V1-APPROVED:Employees-03] | Reglas de vigencia e interfaz verificadas |
| Vinculación de usuarios y protección IAM [V1-APPROVED:Employees-04] | API de Empleados 100/100 |
| Directorio transversal y elegibilidad operativa [V1-APPROVED:Employees-05] | Contrato interno sin interfaz ni verificación con API real |
