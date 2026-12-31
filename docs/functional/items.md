# Ítems — SSOT funcional

Única fuente funcional del módulo Ítems. Describe solo el comportamiento implementado y cubierto por tests vigentes. Precio de venta: Motor de Pricing (CLOSED, ADR-021). Stock y costo: [inventory.md](./inventory.md). Rationale: [ADR-040](../decisions/ADR-040-item-company-scope-inventory-nature.md).

Código: `ERP.Domain/Modules/Items`, `ERP.Application/Modules/Items`, `ERP.Infrastructure/Persistence/{Configurations,Repositories}/Items`. API: `/api/v1/items`, `/api/v1/catalog`, `/api/v1/catalog/classifications`, `/api/v1/item-types`.

## 1. Alcance y aislamiento

- `Item` pertenece a Tenant + Company, sin BranchId; las sucursales comparten el catálogo de su empresa. La empresa sale del contexto autenticado, es inmutable y sin contexto válido las lecturas devuelven vacío.
- Hijos (variantes, barcodes, imágenes, conversiones, empaques, códigos de proveedor, impuestos especiales, sustitutos) heredan el alcance de su Item mediante el filtro global.
- Catálogos de clasificación (Brand, ItemCategoryNode, AttributeGroup, AttributeDefinition, ItemTypeDefinition): Tenant + Company, con el mismo filtro, sin BranchId. Una empresa no ve, modifica ni referencia los de otra: por la API responden como inexistentes y PostgreSQL rechaza la referencia mediante claves foráneas compuestas (producto → tipo, marca y categoría; categoría → padre; atributo → grupo; atributo de variante → variante y definición). El código es único por empresa (el de un atributo, por grupo) y puede repetirse en otra.
- Cada empresa nueva recibe sus propios tipos `Physical`, `Service`, `Digital`, `Kit` y `Bundle`, y la marca y la categoría protegidas `NO_APLICA` ([bootstrap](../../backend/src/ERP.Infrastructure/Seeding/README.md)).
- BarcodeTypeDefinition e ItemMarginStatusDefinition son catálogos globales.
- Pricing y sustitutos solo aceptan Items de la misma empresa.

## 2. Identidad y unicidad

- SKU: obligatorio, ≤ 50 caracteres, `[A-Za-z0-9-_.]`; se normaliza a mayúsculas; editable (el Id es la identidad relacional). Único por empresa: el handler responde `SKU_DUPLICATE` y lo garantiza el índice `uq_items_tenant_company_sku`. El SKU de variante también es único por empresa (`(TenantId, CompanyId, SKU)` en variantes).
- Nombre (`shortName`, «Nombre comercial»): obligatorio, ≤ 300 caracteres (`ItemCode.ShortNameMaxLength`), igual en creación, actualización, creación rápida, alta desde Compras e importación, que rechaza el exceso sin truncar. Descripción ≤ 300 (la importación copia en ella el nombre); observaciones ≤ 500.
- La descripción de línea es «SKU — nombre» en Compras y Transferencias y «SKU — descripción» en Ventas y Pedidos; si supera 300 caracteres (límite SRI de `descripcion`) se usa solo el nombre o la descripción completos, sin truncar. Al facturar un pedido ya guardado con una composición mayor se aplica el mismo criterio, sin reescribir el pedido; una descripción propia de más de 300 se rechaza. El SKU se conserva en su campo y viaja en `codigoPrincipal`, que el esquema del SRI limita a 25 caracteres. Las etiquetas ajustan el texto al espacio del elemento.
- Barcode: ≥ 1 al crear, exactamente uno principal, sin repetidos en la solicitud, tipo existente y activo en el catálogo. Único por empresa entre variantes y empaques (trigger `a1_item_barcode_unique`).
- Desde Resolver productos pendientes de Compras, sin barcode comercial de unidad se crea un `Internal` principal `INT-` + GUID; nunca deriva del proveedor ni modifica SKU. El EAN real se añade con `AddBarcodeCommand` al mismo Item/variante, conservando relaciones e historial. Generación y reintentos: [Compras](./purchases.md#ausencia-de-barcode-en-productos-pendientes).
- Código de proveedor: único por Tenant + Company + Supplier + Code; ≤ 100 caracteres; a lo sumo uno principal; puede asociarse a un nivel de empaque activo del mismo Item.
- El mismo SKU, barcode, variante o código de proveedor puede repetirse en otra empresa.
- Diagnóstico de conflictos (solo lectura): `POST /api/v1/items/code-conflicts` (`items.view`, Tenant + Company autenticados; el proveedor del body solo filtra dentro de la empresa) devuelve, por SKU/SKU de variante/barcode/código de proveedor, el Item propietario (Id + nombre) o el duplicado entre líneas del lote sin guardar. `ExcludeId` evita el falso duplicado del propio registro al editar. Usa las mismas claves de unicidad; no las reemplaza: la persistencia sigue siendo la autoridad (incluida la concurrencia). Frontend: `ItemCodeConflicts` (adaptador) sobre `ZHCodeConflicts`, con «Ver ítem» → `/products/items?view={id}` en otra pestaña. Integrado en alta/edición de Ítems, editor compartido, barcodes, variantes, presentaciones, Resolver productos pendientes e importador inicial.

## 3. Naturaleza operativa (`ItemNature`)

- Valores: `Product` y `Service`. Se fija al crear; `UpdateItem` no la modifica.
- `Product` participa en Inventory (`ParticipatesInInventory`). `Service` no usa bodega ni genera stock, Kardex ni costo; su `StockControlEnabled` se fuerza a OFF.
- `ItemTypeDefinition` es solo clasificación (catálogo editable por empresa, existente y activo al crear); no determina comportamiento.

## 4. Configuración

- Obligatorios al crear: tipo de ítem, unidad base (≤ 10, mayúsculas), categoría, marca, IVA de venta e IVA de compra. El IVA se valida contra el catálogo SRI vigente al día de la empresa. ICE e IRBPNR opcionales: cada código debe existir activo en su catálogo SRI y habilitar cálculo operativo (porcentual con porcentaje o específico con valor unitario); si no, se rechaza.
- Categoría: debe existir, estar activa, ser hoja (sin hijos activos) y no pertenecer a una rama deshabilitada. La profundidad máxima del árbol se resuelve por empresa (`ResolveMaxCategoryDepthAsync`).
- Marca: debe existir y estar activa al crear; al editar basta con que exista en la empresa (un producto conserva su marca inactiva).
- Venta (`ItemSaleConfig`): vendible, descuento máximo 0–100, disponibilidad Web/POS/Mobile, e-commerce, favorito.
- Stock (`ItemStockConfig`): `StockControlEnabled`, decimales en cantidad/venta, stock mínimo/máximo ≥ 0 con mínimo ≤ máximo.
- `BaseSalePrice` ≥ 0 o null; es el precio base SSOT que consume Pricing. Cambiarlo genera `ItemPriceChangedEvent` solo si el valor cambia. La confirmación de una compra puede actualizarlo ([purchases.md § 4](./purchases.md#4-confirmación)).
- Impuestos especiales (ICE/IRBPNR): fuente única `ItemSpecialTaxConfiguration` (ADR-032), a lo sumo una fila por categoría tributaria SRI. Crear y editar el ítem (formulario, editor rápido, alta desde Compras) fija el conjunto completo: cambiar la tarifa reutiliza la fila, quitar el impuesto la desactiva (nunca se borra). `ItemTaxConfig` contiene solo IVA de venta y de compra (la columna heredada `excise_tax_code` se eliminó de la baseline). Solo se aceptan tarifas operables en venta (los catálogos informan `saleOperationalError` y los selectores marcan y deshabilitan las no operables); una tarifa ya guardada que no cambia se conserva y se muestra aunque sea histórica o no operable; las ICE específicas sin base física por producto se rechazan ([architecture.md § ICE](../architecture/architecture.md#ice-definición-oficial-y-corrección-de-referencias)). La venta aplica la configuración solo si la empresa es responsable del impuesto ([frozen-infrastructure.md § CompanySpecialTaxResponsibility](../architecture/frozen-infrastructure.md#excepción-acotada--companyspecialtaxresponsibility-adr-032)).

## 5. Variantes, empaques y conversiones

- Al crear un Item se crea su variante por defecto con el SKU del Item. Variantes adicionales: SKU (override ≤ 80 o derivado de los atributos de eje) y combinación de atributos únicos entre activas.
- Empaques: un Product exige exactamente una presentación base; un Service admite como máximo una. La presentación base tiene cantidad base 1. Las presentaciones son únicas por ítem + UOM + cantidad base (índice `uq_item_packaging_uom_base_quantity`, sin filtro por estado: una inactiva conserva su combinación): la misma UOM admite factores distintos (Unidad x1, Caja x6, Caja x12, Caja x24) y una cantidad numéricamente igual (12 y 12.000) es la misma presentación; la validación lo rechaza antes de persistir, también en el alta de productos desde la recepción de Compras. El nivel es único por ítem (`uq_item_packaging_level`) e inmutable para una presentación existente: el contrato no reordena presentaciones; una nueva usa un nivel que ninguna presentación persistida ocupa (el frontend asigna el siguiente libre) y el detalle las devuelve ordenadas por nivel (OV-OBS-03). La cantidad base (factor de conversión) de una presentación nueva o modificada admite hasta `conversionFactorDecimals` de la política: se rechaza, nunca se redondea; una ya guardada conserva su valor (ADR-053 §21).
- Precios por presentación (`/items/{id}/presentation-prices`): precio neto de la presentación completa, general o de una lista activa a la que el ítem está asignado; precedencia en [ADR-021](../decisions/ADR-021-pricing-engine-ssot.md). La presentación base no admite precio independiente: usa `BaseSalePrice` y las reglas de sus listas. Cero es válido; un negativo, un exceso de decimales de la política o de capacidad se rechaza. Hay un único registro por presentación y lista: si está inactivo se reactiva, no se crea otro (409). Modificar o cambiar el estado exige la `rowVersion` leída.
- Ciclo de vida: retirar el ítem de una lista desactiva, en la misma transacción, su regla y los precios de sus presentaciones en ella; reasignarlo no los reactiva. Una presentación con precios configurados, activos o no, no se elimina ni cambia su cantidad base, UOM o condición de base; nombre, código de barras y peso sí. Precios, asignaciones y presentaciones de un mismo ítem se serializan bloqueando su fila.
- Crear un Product (`CreateItemCommand`: Ítems, Carga inicial IL-1 y Resolver productos pendientes) registra en la misma operación su presentación base «Unidad» (nivel 1, cantidad 1, UOM base del Item, predeterminada de compra y venta, sin código de barras). Un Service se crea sin presentaciones. Los Products creados antes de esta regla no se migran: su presentación base se crea desde Ítems → Principal → Presentaciones y empaques («Crear presentación base X1»).
- Alta con configuración comercial (`POST /items`, `commercialConfiguration` opcional): crea además presentaciones, asignaciones a listas y precios independientes en una sola transacción; cualquier error revierte todo, incluido el ítem. Cada presentación lleva una `key` temporal, válida solo en la solicitud, que sus precios referencian. La marcada como base configura la presentación automática (nivel 1), no crea otra; si no se envía, la automática se conserva y cede los predeterminados de compra o venta que marque otra. Aplican las reglas anteriores y los permisos de las operaciones individuales.
- Formulario (Principal → «Presentaciones y empaques»): una sola tabla, con una fila por presentación y cinco grupos (Presentación, Conversión, Identificación, Configuración y Comercial), reúne sus datos y su precio general («Precio de venta sin IVA») con su modalidad: Base (precio del ítem), Propio (precio independiente activo) o Automático (proporcional resuelto por el motor). Editar una presentación —o «Ver precios» en consulta— amplía esa misma fila con el costo, la utilidad y el margen del precio general y el precio en cada lista asignada; al editar, la fila pasa a ser editable y la modalidad se elige con dos botones, Automático o Precio propio. Los datos de la presentación y los precios se guardan por separado, y cada botón de guardar aparece solo con cambios pendientes. Todos los valores los calcula el servidor: el precio general de todas las filas, con una única consulta agrupada (`general-presentation-prices`, o su `-preview` con el borrador del alta) que se repite al cambiar el precio base, las presentaciones o sus precios; la rentabilidad y los precios por lista, con la simulación, solo para la presentación abierta. Una pérdida se muestra y no impide guardar.
- Rentabilidad: la utilidad es el precio menos el costo promedio, también con precio cero, en cuyo caso el margen no está definido (null, «—»). Sin existencias no hay costo (null): se indica «Sin costo disponible» y no se informa rentabilidad.
- Servicio: sin presentaciones; «Listas de precios» muestra el precio efectivo en cada lista asignada y la regla que lo determina.
- Carga: los datos del ítem no dependen de las consultas comerciales; el fallo de una de ellas se informa en su sección con «Reintentar». Si falla la lectura del propio ítem no se presenta el formulario, solo el error y su reintento.
- Guardado: los mismos editores sirven a la creación y a la edición. En creación todo es un borrador del formulario que viaja en el único `POST` y se conserva si este falla; sin configurar nada, el campo se omite, y un Service solo envía listas. En edición, presentaciones, listas y cada precio se guardan por separado, no como una transacción; ante un conflicto (409) se recarga lo guardado y se conserva lo escrito. Una presentación nueva se guarda antes de asignarle un precio propio. Volver a automático desactiva el precio; fijar otro reutiliza el mismo registro (valor y después reactivación) y, si solo falla lo segundo, se informa. Una presentación, un precio o unas listas con cambios sin confirmar impiden guardar el ítem. Las listas del ítem se asignan únicamente en «Listas de precios».
- No se puede quitar un empaque usado por códigos de proveedor ni por documentos confirmados, ni cambiar la cantidad base de uno usado en documentos confirmados (se crea uno nuevo).
- Conversiones de UOM: origen, destino y factor > 0. Sustitutos: un Item no es sustituto de sí mismo.

## 6. Ciclo de vida

- Deshabilitar o habilitar (`IsActive`), nunca borrar físico. Variantes, barcodes y códigos de proveedor también se desactivan. Desvincular un matching incorrecto desactiva el código aprendido no principal ([purchases.md § 3](./purchases.md#3-recepción-electrónica-y-conciliación-de-ítems)).
- La auditoría de Item (`ItemAudit`) se registra desde los eventos de dominio de creación, actualización, habilitación y precio.

### Imágenes: estado y recuperación de registros

- API: `PATCH /api/v1/items/{id}/images/{imageId}/enable`, autenticado y protegido por
  `items.edit`, con contexto Company validado. Solo acepta imágenes del Item visible
  en el tenant y empresa autenticados; no recibe tenant/company ni metadatos en el body.
- Recuperar una imagen inactiva conserva su ID, StorageObjectId, VariantId, AltText,
  IsEcommerce, SortOrder y auditoría de creación; establece IsActive=true e IsMain=false.
  No modifica la principal vigente y permite cero principales activas. Si ya está activa,
  devuelve éxito con su estado actual sin guardar ni actualizar auditoría de imagen o Item.
- Respuesta: envelope oficial `ApiResponse<ItemImageDto>` (`OK`); validación de IDs por
  FluentValidation (`VALIDATION_ERROR`, 422), recurso no visible/inexistente (`NOT_FOUND`,
  404), autenticación/permisos y errores técnicos según el contrato central de
  [errores](../integration/error-handling.md). La pertenencia se verifica dentro del Item bloqueado.
- Reactivar, desactivar y reemplazar abren una transacción propia con `IUnitOfWork`;
  adquieren `FOR UPDATE` sobre la fila del Item con tenant/company antes de cargar sus
  imágenes y mantienen el lock hasta commit/rollback. Se rechaza entrar con Item/imágenes
  ya rastreados o una transacción previa; no se añaden reintentos automáticos. Distintos
  Items no comparten el bloqueo. Un error posterior al guardado también revierte la operación.
- El reemplazo conserva su semántica de eliminar registros anteriores y crear otros;
  no es una recuperación. Una operación posterior de reemplazo puede retirar una imagen
  recién recuperada. No hay ETag ni índice único de principal activa en esta etapa.
- La recuperación es del registro y su vínculo: no verifica la existencia física del
  objeto de StorageObjectId. No incluye upload, galería ni designación de principal.
- Frontend (`ImagesSection` en la pestaña Imágenes del formulario): filtro Activas
  predeterminado, Inactivas o Todas; estado visible y orden por SortOrder e Id.
  Activar se ofrece solo para imágenes inactivas con `items.edit` y fuera de solo lectura.
  No pide confirmación y usa el endpoint enable mediante el service canónico de Ítems.
  Comparte la exclusión de cambios de estado en curso para evitar peticiones duplicadas;
  mantiene la fila y bloquea acciones/filtro durante la petición y el refresco.
- Después de activar se consulta el detalle completo del servidor; la UI no cambia IsMain
  ni los metadatos de forma optimista. El registro recuperado es secundario y la principal
  vigente se conserva. Si falla la activación, se presenta el error oficial sin retirar la
  fila; si falla el refresco después de guardar, se informa que la activación se guardó y
  se conserva la última vista disponible, sin presentarla como estado actualizado.
- Desactivar conserva su confirmación; el texto es/en explica la recuperación desde
  Inactivas como secundaria y, para una principal, que no se elegirá sustituta automática.
  No se garantiza disponibilidad física del archivo. Estado de validación y gates:
  [STATUS](../../STATUS.md).

## 7. Pendiente (no operativo)

- `TracksLot` / `TracksSeries` se configuran, pero ningún flujo registra lotes ni series; la carga inicial los rechaza. Ver [inventory.md § 8](./inventory.md#8-pendiente-no-operativo).
- Naturaleza `Digital`: no existe en el código.

## 8. Evidencia

Terminología de formularios: `SKU`, `Nombre comercial` (`shortName`), `Descripción completa`
(`description`), `Tipo` (`itemTypeId`, clasificación), `Naturaleza operativa` (`nature`),
`Unidad base de inventario` (`defaultUomCode`), `Marca`, `Categoría`, `Tarifa IVA venta`,
`Tarifa IVA compra`, `Código de barras`, `Tipo de código de barras`, `Código proveedor`,
`Observaciones`. Las etiquetas compartidas consumen las claves `items.*` de i18n; el marcador
de obligatoriedad pertenece a `ZHField`, no al texto de la etiqueta. Unidad de presentación y
equivalencia en unidad base describen el empaque, no la unidad base del Item. Los encabezados
Excel de carga inicial se conservan como contrato de lectura; su interfaz explica la equivalencia
con estos nombres. Nombre de importación alimenta nombre comercial y descripción completa.

Distribución del formulario (`ItemFormTabs`; cada dato se edita en una única pestaña):

| Pestaña | Contenido |
|---|---|
| Principal | Identificación y clasificación, impuestos, códigos de barras, precio/costo/rentabilidad con descuento máximo, presentaciones y empaques con sus precios, listas de precios, códigos de proveedor |
| Inventario | Control de disponibilidad, lotes, series y decimales, límites de stock, conversiones y trazabilidad |
| Imágenes | Registros de imagen |
| Avanzado | Disponibilidad para venta y canales, observaciones, variantes y sustitutos |

Variantes e imágenes se gestionan después de crear el ítem; las presentaciones y sus precios, también al
crearlo (§ 5). En edición tienen guardado propio, que refresca el detalle sin descartar los campos del formulario
pendientes de guardar, y cambiar de pestaña conserva los borradores abiertos. Con un código de barras, una
presentación, un precio o unas listas en captura, el ítem no se guarda hasta confirmarlos o cancelarlos.

La precarga de selectores asíncronos recupera el valor persistido (incluido el tipo inmutable)
sin sobrescribir campos ya editados. Evidencia y límites de validación:
[alineación de formularios](../evidence/items-forms-alignment-01/README.md).

Reabrir un ítem muestra su `BaseSalePrice` persistido; la llegada simultánea de la tarifa IVA no
lo recalcula ni lo borra. El precio final con impuestos que muestra el formulario (y la derivación del precio sin
impuestos desde un precio final) lo calcula el servidor con el motor fiscal de la factura
(`POST /api/v1/items/sale-price-quote`, ADR-053 §18); un precio final no representable con la precisión de precios
se informa y nunca se ajusta (antes se buscan con el motor los precios vecinos que sí lo reproducen). La venta
aplica ICE/IRBPNR desde `Item.SpecialTaxConfigurations`, la misma configuración que se edita en Impuestos; la
cotización usa la configuración en edición (IVA, ICE e IRBPNR del formulario) y `PricingTab` explica cuando un
impuesto configurado no se aplica porque la empresa no es responsable de él en ventas (ADR-053 §18). Todo mensaje de validación de los esquemas `items.validation.*` tiene
traducción. E2E visual Product/Service (crear, guardar, reabrir, editar, conservar) 48/48 PASS:
[E2E visual](../evidence/items-e2e-visual-01/README.md).

Domain/Application (filtro Items/Inventory/Purchases, 2026-10-19): 354/354 y 551/551 PASS. PostgreSQL: `ItemCompanyScopeA1Tests` 16/16 PASS. Cobertura adicional: `ItemNatureA1Tests`, `CreateItemCommandValidatorTests`, `UpdateItemCommandHandlerTests`, `ReplaceItemPackagingLevelsTests`, `ItemVariantBarcodeTests`, `ItemSupplierCodeTests`, `RequiredItemVatTests`, `ItemTaxConfigTests`.
