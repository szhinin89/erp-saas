# Carga inicial — SSOT funcional

## Propósito, alcance y fronteras

Fuente funcional única de la Carga inicial: importaciones soportadas, lotes, plantillas, carga,
validación, vista previa, confirmación, cancelación, saldos iniciales, fecha de apertura,
conciliación y cierre. Aplica la [jerarquía global](../../CLAUDE.md#jerarquía-documental) y la
[política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

Contabilidad conserva la autoridad sobre la contabilización por lote, el ASI de apertura, la
decisión por fecha y modo contable, la conciliación contable y las precondiciones de cierre
([Accounting §10](./accounting.md#importes-de-pagos-costos-y-apertura),
[§20](./accounting.md#20-costos-apertura-y-disabled-accounting-continuity-05) y
[§21](./accounting.md#21-cierre-y-completitud-accounting-continuity-06)). Reglas de ítems, inventario,
terceros y saldos: [Ítems](./items.md), [Inventario](./inventory.md),
[Clientes y proveedores](./business-partners.md), [CxC](./receivables.md) y [CxP](./payables.md).
Precisión y fechas: [data-standards.md](../architecture/data-standards.md).

## Modelo de dominio

| Agregado | Responsabilidad |
|---|---|
| `ImportBatch` | Lote de la empresa activa: tipo, estado, etiqueta, creación automática opcional de valores de catálogo, contadores e instantes de validación, confirmación y cancelación. |
| `ImportBatchFile` / `ImportBatchRow` / `ImportBatchIssue` | Archivo cargado, filas como agregado propio y observaciones por severidad. |
| `OpeningBalancePosting` / `OpeningJournalEntryPosting` | Contabilización por lote y ASI de apertura, regidos por Accounting. |
| `Company.OpeningBalanceDate` / cierre | Fecha de corte de la apertura; actor e instante del cierre definitivo. |

## Importaciones soportadas

Todas las importaciones parten de la plantilla Excel del tipo, validan con las mismas reglas que la
confirmación y confirman el lote completo en una única transacción, todo o nada. Clientes, proveedores
y saldos iniciales son además idempotentes y seguros ante concurrencia, reintento y cancelación. Estado de entrega: [STATUS](../../STATUS.md).

| Importación | Rutas / API | Contrato |
|---|---|---|
| Productos | `/initial-load/products`, `/api/v1/initial-load/*` | Crea ítems de naturaleza Product; tipo de ítem, unidad base, IVA de venta y compra y tipo de barcode por código de catálogo vigente, sin valores asumidos; categoría y marca por nombre, con creación automática opcional; hasta 3 barcodes; PVP obligatorio si Disponible POS = SI; proveedor y código de proveedor opcionales. El costo no se aplica y el stock se carga con la importación de Inventario. |
| Clientes | `/initial-load/customers`, `/api/v1/initial-load/*` | Reutiliza el tercero existente: asigna el rol Cliente o es idempotente, nunca duplica. Condición de pago obligatoria por empresa (`CompanyBpSalesSettings`). |
| Proveedores | `/initial-load/suppliers`, `/api/v1/initial-load/*` | Solo RUC (04) y Exterior (08); datos fiscales SI/NO explícitos, sin default. Reutiliza el tercero existente: asigna o reactiva el rol Proveedor, es idempotente y nunca duplica ni sobrescribe datos fiscales. Condición de pago obligatoria por empresa (`CompanyBpPurchaseSettings`). |
| Inventario | `/initial-load/initial-stock`, `/api/v1/initial-load/*` | Saldo inicial al corte, nunca compras ficticias: un documento de apertura por bodega con movimiento propio `InitialBalance` ("Saldo Inicial") y la fecha de corte como fecha efectiva. Solo ítem + bodega sin historia, sucursal activa y bodega por código; decimales invariantes sin redondeo. El documento no se anula desde Ajustes. |
| Cuentas por cobrar | `/initial-load/initial-receivables`, `/api/v1/initial-load/*` | Saldos pendientes al corte, nunca ventas históricas: `SalesReceivable` con origen `InitialBalance`, sin factura, con número, emisión, sucursal y lote propios y una cuota por el saldo. Exige cliente existente con rol Cliente; rechaza duplicados normalizados contra CxC de factura y de saldo inicial; emisión ≤ corte ≤ hoy; moneda obligatoria, solo USD; corte único e igual a `Company.OpeningBalanceDate`. El listado de CxC muestra el saldo inicial con número, cliente, sucursal y emisión propios. |
| Cuentas por pagar | `/initial-load/initial-payables`, `/api/v1/initial-load/*` | Saldos NETOS pendientes al corte, nunca compras, gastos, pagos ni retenciones históricas: `AccountsPayable` con origen `InitialBalance` (tipo SRI real del documento, número normalizado y lote propios, una cuota por el saldo, `OriginId` = fila del lote). Exige proveedor existente con rol Proveedor y tipo SRI activo y de deuda; rechaza duplicados normalizados contra CxP de cualquier origen; emisión ≤ corte ≤ hoy; solo USD; corte = `Company.OpeningBalanceDate`; sucursal activa. El saldo a favor de proveedor es aplicable a la CxP inicial; la CxP inicial confirmada protege la fecha de apertura; listado y detalle muestran "Saldo inicial". Sin retención. |

Creación automática de marcas y categorías (Productos): se reutiliza la entrada de la empresa activa con el mismo nombre,
sin distinguir mayúsculas; una activa prevalece sobre una homónima inactiva. Si solo existe inactiva, o la categoría no es
hoja de una rama activa, la fila se bloquea ya en la validación y nunca se crea un duplicado. Si no existe, se
crea al confirmar con el nombre original y un código derivado de él (letras, dígitos, `-` y `_`, en mayúsculas,
máximo 20); si otra entrada de la empresa o del mismo lote ya usa ese código, recibe el primer sufijo libre `-2`,
`-3`, … dentro del máximo. Un rechazo de la creación informa su motivo y revierte el lote.

La confirmación de Productos procesa páginas de 200 filas dentro de la misma transacción: marcas y categorías se
leen una vez por fase y las entidades ya guardadas se sueltan de memoria durante la página, sin commits
parciales. El log registra la duración de la validación, de cada página y del total.

Solo los tipos con procesador registrado están disponibles. `ImportType.Prices` existe en la
enumeración sin procesador: crear un lote de ese tipo se rechaza («Este tipo de importación aún no
está disponible»).

## Ciclo del lote

Estados: `Draft → Uploaded → Validating → Validated → Confirming → Completed | PartiallyCompleted`,
más `Failed` y `Cancelled`. Las filas con errores de negocio no fallan el lote: quedan en los
contadores de `Validated`. `Failed` solo se alcanza ante una excepción inesperada al validar o
confirmar, con motivo registrado, para que el lote no quede bloqueado.

1. **Plantilla:** `GET templates/{importType}` entrega la plantilla Excel del procesador.
2. **Crear y cargar:** el lote pertenece a la empresa activa; etiqueta hasta 200 caracteres. La carga
   admite un único archivo `.xlsx` no vacío de hasta 10 MB y pasa el lote a `Uploaded`.
3. **Validar:** desde `Uploaded` o `Validated` (revalidación); aplica las mismas reglas que la confirmación.
4. **Vista previa:** lectura paginada de filas y observaciones; nunca modifica la cabecera del lote.
5. **Confirmar:** solo desde `Validated`. Los seis tipos soportados confirman todo-o-nada en una
   única transacción, con bloqueo del lote y revalidación; el camino genérico por fila, que puede
   terminar en `PartiallyCompleted`, no lo usa ningún tipo soportado.
6. **Cancelar:** solo desde `Draft`, `Uploaded` o `Validated`, bajo el mismo bloqueo `FOR UPDATE` de
   validar y confirmar: una confirmación en curso o completada no se sobrescribe con `Cancelled`.
   Los lotes con alcance de sucursal (Inventario inicial) revalidan ese alcance.

El historial (`GET batches`) y el detalle conservan todos los lotes; no hay borrado.

## Fecha de apertura

`Company.OpeningBalanceDate` es el corte único de los saldos iniciales (`GET/PUT opening-balance-date`).
Se cambia bajo el mismo bloqueo de empresa que la publicación del ASI y queda definitiva cuando:
la Carga inicial está cerrada; el ASI de apertura está publicado; existen cargas confirmadas con fechas
distintas; o la empresa ya registra operaciones reales (sin ninguna carga confirmada tampoco puede
definirse). Con cargas confirmadas, la fecha debe coincidir con la de esas cargas. Su efecto contable
pertenece a [Accounting §20](./accounting.md#20-costos-apertura-y-disabled-accounting-continuity-05).

## Contabilización, conciliación y cierre

La apertura aplica la política operativa común de Accounting y conserva `OpeningBalancePosting`/ASI
como autoridad propia, sin migrarla a `AccountingPosting` (alcance confirmado por el propietario el
2026-11-04). La decisión
por fecha y modo, conciliación y precondiciones contables se especifican únicamente en
[Accounting §20](./accounting.md#20-costos-apertura-y-disabled-accounting-continuity-05).

La contabilización por lote (`POST batches/{id}/opening-posting`), la publicación y el reverso del ASI
(`POST opening-journal-entry`, `…/{postingId}/reverse`) y la conciliación de apertura
(`GET opening-reconciliation`) aplican exclusivamente las reglas de [Accounting](./accounting.md#importes-de-pagos-costos-y-apertura).

El cierre existente (`POST /api/v1/initial-load/close`, permisos `initialload.batches.confirm`
y `accounting.create`) persiste
actor e instante en Company, es definitivo e idempotente y conserva el historial.
Se ejecuta en una transacción propia con bloqueo de la empresa y de sus lotes de saldos y recalcula la
conciliación: cualquier bloqueo lo rechaza. Con apertura no sujeta solo exige las condiciones
operativas ([Accounting §20](./accounting.md#20-costos-apertura-y-disabled-accounting-continuity-05)).
`InitialLoadClosedGuard` rechaza con `INITIAL_LOAD_CLOSED` crear/subir/validar/confirmar
lotes de saldos de inventario/CxC/CxP, contabilizarlos y publicar/reversar el ASI;
la fecha de apertura queda bloqueada con el mismo mensaje. Los catálogos de
productos/clientes/proveedores siguen disponibles. No existe operación de reapertura.
Evidencia y aprobación: [STATUS](../../STATUS.md#aprobaciones-de-capacidades-v1-2026-11-04-a-2026-11-26).

## Permisos, implementación responsable y referencias API

Las rutas orientan; contratos Application/controllers y OpenAPI son la autoridad de payloads y
respuestas ([registro API](../integration/contracts.md)). Base: `/api/v1/initial-load`.

| API y permiso | Responsable |
|---|---|
| GET `batches`, `batches/{id}`, `batches/{id}/preview`, `templates/{importType}`, `opening-balance-date`: `initialload.batches.view` | [InitialLoadController](../../backend/src/ERP.API/Controllers/InitialLoad/InitialLoadController.cs), [casos de InitialLoad](../../backend/src/ERP.Application/Modules/InitialLoad/UseCases) |
| POST `batches`, `batches/{id}/upload`, `…/validate`, `…/cancel`: `initialload.batches.create` | [ImportBatch](../../backend/src/ERP.Domain/Modules/InitialLoad/Entities/ImportBatch.cs), [procesadores](../../backend/src/ERP.Application/Modules/InitialLoad/Processors) |
| POST `batches/{id}/confirm`, PUT `opening-balance-date`: `initialload.batches.confirm` | [ConfirmImportBatchHandler](../../backend/src/ERP.Application/Modules/InitialLoad/UseCases/ConfirmImportBatch/ConfirmImportBatchHandler.cs), [OpeningBalanceDateUseCases](../../backend/src/ERP.Application/Modules/InitialLoad/UseCases/OpeningBalanceDate/OpeningBalanceDateUseCases.cs) |
| POST `batches/{id}/opening-posting`, `opening-journal-entry`, `close`: `initialload.batches.confirm` + `accounting.create`; POST `opening-journal-entry/{postingId}/reverse`: `.confirm` + `accounting.delete`; GET `opening-reconciliation`: `.view` + `accounting.view` | [OpeningPosting](../../backend/src/ERP.Application/Modules/InitialLoad/OpeningPosting), [InitialLoadClosedGuard](../../backend/src/ERP.Application/Modules/InitialLoad/InitialLoadClosedGuard.cs) |

## Evidencias y limitaciones

Se conserva la [evidencia R1 de Carga inicial](../evidence/r1-initial-load-e2e-01/README.md). Cobertura
existente en [ERP.Application.Tests/InitialLoad](../../backend/src/ERP.Application.Tests/InitialLoad),
incluidos [InitialLoadClosedGuardTests](../../backend/src/ERP.Application.Tests/InitialLoad/InitialLoadClosedGuardTests.cs)
y [CustomerConfirmAllOrNothingTests](../../backend/src/ERP.Application.Tests/InitialLoad/CustomerConfirmAllOrNothingTests.cs).
Estado y limitaciones de aceptación: [STATUS](../../STATUS.md#carga-inicial). Cada evidencia conserva
su alcance y fecha.

No existen reapertura de la carga cerrada, importación de precios, reverso genérico de un lote
confirmado ni reconstrucción de compras, ventas, pagos o retenciones históricas.
