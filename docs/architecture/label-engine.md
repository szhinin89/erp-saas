# ZH Label Engine — contrato arquitectónico L0

Estado: motor, administración, diseñador y generación (formulario central e Ítems) implementados y técnicamente CLOSED; motor, UX y UI aceptados funcionalmente por el propietario el 2026-12-19. LABELS-UX-01/02/03 CLOSED documental el 2026-12-22: dictamen favorable de revisión estática independiente de ChatGPT de esa fecha, comunicado por el propietario, y aceptación visual de UX-03 del 2026-12-22 con sus ajustes menores satisfechos. No quedan pendientes de revisión UX; no se acredita aprobación de CI #1384. L5 térmica aceptada; impresión convencional diferida no bloqueante ([evidencia](#validación-física-l5)). L4 (integración desde Compras/Inventario) no iniciada y fuera del alcance autorizado. Las secciones «Implementación local» y LABELS describen el comportamiento vigente; las secciones 1–10 conservan el contrato de diseño. Decisión: [ADR-059](../decisions/ADR-059-label-engine-architecture.md). Alcance y aceptación: [especificación V1](../specifications/label-engine-v1-design.md). Las limitaciones conocidas se conservan; estas aprobaciones no alteran el freeze ERP V1 ni autorizan producción: NO-GO.

## Distribución de impresión LABELS-UX-03

Implementada y CLOSED documental; revisión estática independiente favorable de ChatGPT del 2026-12-22.
Aceptación visual del propietario del 2026-12-22 condicionada al ancho de N° y variantes
sin separador cuando no hay descripción; ambos ajustes satisfechos. `/labels/print` organiza productos y presentaciones
a la izquierda (65 %) y configuración a la derecha (35 %) en escritorio; en móvil apila las secciones.
La revisión preparada ocupa todo el ancho con resumen compacto. La barra inferior persistente reutiliza
`pg-actions-bar`, `pg-actions-buttons` y botones ZH para Preparar, Generar PDF, Descargar e Imprimir.
Se conservan los controles por producto, validaciones, invalidación de preparación y el mismo PDF para
vista previa, descarga e impresión. No cambia el contrato de permisos, API, composición ni renderizado.
Diseñador y administración sin cambios; las aceptaciones anteriores permanecen vigentes.
La selección usa columnas N°, Producto, Variante, Presentación, Copias y Acciones; las filas alternan
fondos ZH y se adaptan con etiquetas por campo en espacios reducidos. Plantilla, papel y lista de precios
ocupan filas completas; perfil y DPI comparten fila. La revisión muestra solo datos del servidor en columnas
N°, Producto, Presentación, Código de barras, Precio USD y Copias. Omite configuración explícita coincidente;
conserva la efectiva cuando difiere o procede de predeterminados, junto con totales, fecha y advertencias.

## Implementación local L1

L1 no incluye UI ni cambios de dominios comerciales.

- API administrativa `api/v1/labels`, protegida por `labels.manage`: listado de `templates`,
  consulta de `templates/{id}/versions`, Guardar (POST `templates` y PUT `templates/{id}`) y
  `templates/{id}/changes` (`Activate`, `Deactivate`); contrato vigente en
  [diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a). Las mutaciones exigen `rowVersion`.
- `paper-formats`: GET/POST, PUT por identidad y POST `{id}/active`.
  `defaults/{context}`: GET/PUT para `Central`, `Items`, `Purchases`, `Inventory`, y POST
  `defaults/{context}/clear` ([predeterminado opcional](#predeterminado-opcional-labels-ui-01-a)).
  El alta del default usa `rowVersion=null`; su reemplazo exige el token leído.
  El perfil integrado contiene nombre y 203/300 DPI. El GET informa `isValid=false`
  si plantilla/formato ya no son utilizables; conserva las referencias y no reasigna.
- `labels.generate` queda registrado separadamente en Kernel, sin endpoint de
  generación en L1. No se anticipan pantallas ni navegación de L3.
- Cinco tablas propias: plantillas, versiones, formatos, defaults y auditoría de
  configuración mediante `IAuditService`/`AuditRecordBase`. Cambios y auditoría se
  guardan en la misma transacción EF. JSONB cerrado y versionado; familias de fuente
  validadas contra el [catálogo tipográfico](#contrato-tipográfico), sin descarga de fuentes.
- Filtros globales `EnterpriseQueryFilterConfigurator`, predicados explícitos
  tenant/company, referencias compuestas entre registros Labels, nombres normalizados
  con el algoritmo de catálogos, unicidades y concurrencia PostgreSQL `xmin`.
  La baseline única se amplía para instalaciones nuevas, conservando su SQL previo;
  no se aplican cambios a bases operativas.

Verificaciones L0 aplicables a L1: convenciones EF/repositorio y filtros contrastadas
con Employees; permisos Kernel, CQRS, errores oficiales y auditoría reutilizados.
Precio por presentación, proveedores comerciales, salida binaria/metadatos, EAN,
licencia y runtime Linux del renderer continúan como condiciones de sus fases
consumidoras; L1 no los implementa ni acredita. No se declara cierre de L0 ni aceptación final.

## Implementación local L2-A

Composición en memoria, sin PDF, endpoint, proveedores comerciales ni persistencia.
`LabelComposer` (Application) recibe datos ya resueltos y devuelve un modelo gráfico en
milímetros; un rechazo impide el trabajo completo con `DomainRuleViolationException` e
identifica la fila. Los límites de filas, copias y elementos se comprueban antes de expandir.

- Datos: ausencia = null. Precio y barcode ausentes son error solo si la plantilla los usa;
  el precio final debe caber en `FiscalPrecision.TaxAmount` y nunca se redondea. Un campo
  descriptivo vacío, un texto truncado o un logotipo ausente generan aviso.
- Texto: medido según el [contrato tipográfico](#contrato-tipográfico). `Truncate` deja una línea con puntos
  suspensivos y aviso; `Reject` y `Wrap` rechazan lo que exceda la caja, sin reducir la letra.
- Barcode: `ZXingLabelBarcodeEncoder`, independiente de `Code128BarcodeGenerator`, obtiene de
  ZXing solo los módulos. EAN exige longitud exacta y dígito verificador; Code128/Internal
  admiten ASCII imprimible, porque ZXing codifica caracteres como «ñ» como funciones FNC.
- Geometría del símbolo: mayor módulo entero en puntos que quepa en la caja. Zonas de silencio
  en módulos (izquierda/derecha): EAN13 11/7, EAN8 7/7, Code 128 10/10. Módulo entre 0,264 mm
  (EAN) o 0,19 mm (Code 128) y 0,66 mm.
- Altura mínima, solo de barras y sin el texto legible: en EAN, proporcional al módulo efectivo
  (EAN13 22,85 mm y EAN8 18,23 mm × módulo / 0,330 mm); en Code 128/Internal, el mayor entre
  5 mm y el 15 % del ancho de barras. Se elige el mayor módulo que cumpla ancho y altura; si
  ninguno cumple, se rechaza. No acredita conformidad GS1 integral ni lectura física.

  | Símbolo mínimo (ancho con silencios × alto de barras) | 203 DPI | 300 DPI |
  |---|---|---|
  | EAN13 | 42,42 × 26,00 mm | 38,27 × 23,46 mm |
  | EAN8 | 30,41 × 20,74 mm | 27,44 × 18,71 mm |

- El texto legible opcional ocupa la parte inferior de la caja, a 8 pt con la fuente predeterminada
  del [contrato tipográfico](#contrato-tipográfico).
- Caja mínima del elemento (LABELS-UX-02): `ILabelBarcodeEncoder.Minimum` devuelve el símbolo del
  menor módulo entero del mismo recorrido que `Encode` (ancho con silencios y alto de barras);
  `LabelComposer.BarcodeRequirement` añade el texto legible (alto de línea y ancho del valor, que
  también debe caber) y redondea hacia arriba a `LabelGeometry.MillimeterDecimals`. `Compose`
  rechaza con esa misma regla antes de codificar, con las medidas requeridas y disponibles: una
  caja es compatible si y solo si iguala o supera ambas medidas. Diseñador y generación no
  pueden discrepar porque no existe otro cálculo.

### Contrato tipográfico

Catálogo, medición y dibujo comparten un único criterio (`LabelTypeface`, Infrastructure),
validado una vez por proceso; instalar fuentes requiere reiniciar el servidor.

- Solo se publican familias instaladas cuyos estilos normal y negrita resuelven a la misma
  familia y tienen glifo y contorno vectorial para ASCII imprimible, alfabeto español,
  signos de uso común, «…» y `$ € £ ¥ ¢`. Se excluyen fuentes de mapa de bits o color.
  Si la familia carece de variante negrita, se usa su variante más próxima, sin simularla.
- Predeterminada: la primera disponible de una lista fija de preferencia; si no hay ninguna,
  la primera compatible en orden ordinal. Sin familias compatibles, error explícito.
- Una familia no publicada se rechaza, nunca se sustituye. También se rechaza un carácter sin
  glifo o sin contorno; solo espacios y caracteres de formato con glifo pueden carecer de tinta.

## Implementación local L2-B

Renderizador PDF. Sin proveedores comerciales, endpoints, frontend,
impresión directa ni persistencia.

`ILabelPdfRenderer` (Application) consume `LabelComposition`; `QuestPdfLabelRenderer`
(Infrastructure) se registra en DI. Usa QuestPDF 2025.4.0 existente, sin alterar
licencia, fuentes globales ni RIDE. Cada página recibe las dimensiones de la
composición y su dibujo ordenado; las posiciones ya incluyen márgenes y separaciones.
La conversión mm → pt (72/25.4) se concentra en el adaptador.

Texto y texto legible del barcode se pintan como contornos vectoriales Skia con
la misma familia, peso, glifos y métricas lineales sin hinting de L2-A. Medición y
contornos usan una referencia fija de 1.000 pt y el mismo factor tamaño solicitado / 1.000
para avances, ascenso, alto de línea y geometría; se preservan las líneas base físicas.
No se recomponen ni truncan; los contornos conservan apariencia, pero no ofrecen
selección ni extracción de texto en el PDF. Las barras son rectángulos vectoriales
desde los módulos y zonas de silencio de `LabelBarcodeSymbol`, sin bitmap ni
interpolación. Logos autorizados se validan antes de decodificar y se incluyen
proporcionalmente; líneas y bordes interiores conservan su geometría.

Límites del adaptador: PDF de hasta 20.000.000 bytes, presupuesto monotónico de
30 segundos y cancelación cooperativa entre páginas, primitivas, líneas de texto,
barras y antes de entregar. Se acotan también página gráfica y logo codificado/
decodificado a 20 MB (imagen decodificada: hasta 5 millones de píxeles).
No existe tarea que continúe después del retorno.

Limitaciones comprobadas del stack existente:

- `GeneratePdf` 2025.4.0 no acepta `CancellationToken`; su semáforo interno y las
  operaciones nativas no son interrumpibles desde el adaptador. Un presupuesto
  vencido o cancelación impide entregar el PDF, pero no garantiza retorno en 30 s.
  La versión almacena internamente el PDF antes de copiarlo al stream: el límite
  de salida no constituye un techo de memoria nativa. No se acredita límite duro
  de tiempo/memoria para llamadas nativas.
- En Windows, `MediaBox` se redondea hacia arriba a cuartos de punto (desviación
  menor de 0,089 mm por eje); las coordenadas vectoriales permanecen sin escalar.
  Las pruebas verifican dimensiones reales con ese margen técnico. No se cambia
  la geometría de L1/L2-A para compensarlo.
- Las pruebas rasterizan los bytes PDF a 203/300 DPI mediante Windows.Data.Pdf
  del sistema, compensando los DIPs de pantalla y comprobando el tamaño de imagen.
  En Linux requieren `pdftoppm`: Backend CI instala `poppler-utils` solo en Linux y
  `infrastructure-01` si falta el ejecutable, y comprueba su versión antes de las pruebas.
  Es una dependencia exclusiva de pruebas CI, sin incorporación al runtime ni a NuGet.
- El cierre técnico no acredita licencia comercial ni validación física.

Inventario y evidencia: [Backend CI — Labels L2-B](../testing/backend-tests.md#labels-l2-b--renderizador-pdf).

## Implementación local L3-A

Administración en `modules/labels`, ruta `/settings/labels`, menú oficial bajo
Configuración y permiso `labels.manage` tanto en navegación como en pantalla.
`labels.generate` no concede administración. Reutiliza `ErpPageTemplate`,
tablas, modales, campos, botones y confirmaciones oficiales ZH, `apiEnvelope`,
RHF/Zod y el registro oficial de cambios sin guardar. Organización de pantallas:
[experiencia de usuario](#experiencia-de-usuario-labels-ux-01).

Tres secciones: plantillas/versiones, formatos de papel y defaults para los cuatro
contextos existentes. Listados con `skip`/`take`; mutaciones con los tokens leídos
de plantilla, versión, papel o default. HTTP 409 exige recarga explícita, sin
reintentar escrituras. Solo HTTP 404 del default se interpreta como ausencia.
Las opciones del default recorren la paginación y ofrecen plantillas activas
publicadas y formatos activos; el backend es la autoridad de compatibilidad (la comprobación dimensional
previa de la interfaz se describe en [LABELS-UI-01-A](#administración-de-etiquetas-labels-ui-01-a)).

Una plantilla nueva parte en el diseñador de una definición V1 vacía de 10 × 10 mm, sin
contenido ficticio y sin persistir nada; Guardar exige al menos un elemento. La administración
de versiones y el ciclo de guardado vigentes se describen en el
[diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a); no hay editor JSON visible.

La geometría física usa entradas ZH de texto decimal exacto, independientes de
`PrecisionKind` comercial; RHF/Zod rechaza más de dos decimales sin redondear.
Filas y columnas usan `ZhNumberInput`. No se modifica la política de precisión
ni se replica el motor de encaje geométrico. El backend valida la geometría final.
El cambio de `companySessionVersion` desmonta el estado administrativo; las
lecturas se cancelan y las respuestas de componentes desmontados se descartan.

El registro oficial de endpoints frontend admite el prefijo exacto `/api/labels`,
correspondiente al controller existente, sin alterar sus contratos ni permisos.

## Implementación local L3-B

Diseñador estructurado bajo Configuración → Sistema → Etiquetas → Plantillas; apertura,
edición y guardado según el [diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a).
Versiones publicadas inmutables. Documento V1 tipado y validado
con RHF/Zod: dimensiones, cinco tipos de elementos, propiedades admitidas, UUID
estable, selección, eliminación y orden de pintura por arreglo. No drag-and-drop,
JSON editable, canvas ni motor gráfico frontend; la representación proporcional de
[LABELS-UX-01](#experiencia-de-usuario-labels-ux-01) es orientativa y no compone ni mide. Las medidas físicas conservan
el contrato de milímetros sin redondeo; no modifican la precisión comercial.

`GET /api/v1/labels/fonts` devuelve el catálogo `ILabelFontCatalog.Families` en
orden ordinal, con envelope oficial. `POST /api/v1/labels/designer/preview` admite
solo `definitionJson`, DPI 203/300, `sampleBarcodeType` y `sampleBarcodeValue` (LABELS-UX-02). Ambos requieren `labels.manage` y empresa
operativa mediante los mecanismos existentes. El caso de uso compone una única
etiqueta/fila/copia con papel sintético del tamaño exacto, sin márgenes ni huecos.
Reutiliza compositor y renderer aprobados, con cancelación y límites existentes.
Máximo dos previews activos por tenant/empresa/usuario, sin cola y sin retener
particiones inactivas. Es un límite local al proceso, no un control distribuido.

Los datos ficticios son constantes del servidor: producto, SKU, marca,
presentación, cantidad base 1, precio de muestra 12,50 y código de barras válido del
tipo de ejemplo (`LabelDesignerSamples`: EAN13 predeterminado, EAN8 o Code128; en Code128, el código
de ejemplo indicado en el diseñador). No se
consultan productos, precios, inventario ni documentos reales. No se dispone de
logo de muestra: cada Logo conserva el aviso MissingLogo y su espacio vacío.
El preview no guarda, publica ni genera auditoría de configuración.

El éxito usa el mecanismo de archivos existente: PDF binario `application/pdf`,
`Cache-Control: no-store`, sin envelope ni base64. La cabecera `X-Label-Notices`
contiene un arreglo JSON de `{code, elementId, selectionId}`, con códigos
EmptyField/TruncatedText/MissingLogo; se expone para el frontend mediante CORS en
esa respuesta. Los errores conservan el envelope JSON oficial. El frontend usa
el cliente HTTP oficial, muestra el PDF del servidor y conserva Blob/URL solo
en memoria. Cambios de definición, DPI o sesión/empresa cancelan solicitudes,
descartan respuestas obsoletas y revocan la URL previa. Sin flujo comercial de
descarga, generación operativa ni impresión.

Tras guardar se leen las versiones y se adoptan los tokens nuevos; un conflicto o una lectura
fallida después de guardar exige recarga explícita. Los errores conservan el
documento local; el descarte requiere confirmación oficial. El preview nunca guarda;
el bloqueo local protege mutaciones y confirmaciones sin estado global nuevo.

## Implementación local L3-C.1

Resolución de datos comerciales reales para los contextos Central e Ítems, sin
endpoint, formulario, navegación ni PDF operativo. `ILabelCommercialDataProvider`
(Application/Labels) recibe contexto, definición validada, selecciones y lista de
precios opcional, y devuelve `LabelRow`/`LabelProductData` y logotipo para el
compositor. Solo resuelve los campos que la plantilla usa.

- Orden previo a cualquier lectura: contexto autenticado con tenant, empresa y
  usuario; contexto Central/Ítems; 1–200 filas, copias ≥ 1, ≤ 1.000 en total,
  identificadores no vacíos y `SelectionId` único; definición contra el catálogo
  tipográfico. Permisos mediante `IRuntimePermissionAuthorizer`: `labels.generate`
  e `items.view`, más `pricing.view` solo si la plantilla usa `price.final`.
- Ítems: `IItemCommercialIdentityReader` (pública, implementación interna) usa una
  sola consulta nueva `IItemRepository.GetByIdsWithCommercialIdentityAsync`: batch,
  sin tracking, split query de variantes/barcodes, presentaciones e impuestos
  especiales, con el alcance tenant/empresa del repositorio. Rechaza producto
  inexistente o de otra empresa (mismo mensaje), inactivo, variante o presentación
  ajena o inactiva. Variante null = predeterminada activa; presentación null =
  unidad base. Nombre = nombre comercial (`ShortName`); SKU = SKU de variante; la
  marca sistema `NO_APLICA` es ausencia. Barcode de unidad: el principal activo de la
  variante o su único activo; varios sin principal se rechazan como ambiguos. Valor y
  tipo exactos del registro, sin normalizar. Si la plantilla usa barcode, el proveedor
  lo valida con `ILabelBarcodeEncoder.Validate`, la misma decisión de tipo y contenido
  que `Encode` (QR, Other, EAN inválido o caracteres no admitidos por Code 128 se
  rechazan); la geometría sigue en el compositor.
- Una presentación no base nunca usa el barcode de la unidad. Ítems guarda su código
  sin tipo de catálogo y la simbología no se infiere: una plantilla con barcode se
  rechaza para esa presentación. Imprimirlo exige que Ítems registre el tipo
  (cambio de modelo fuera de esta fase).
- Precio: `ISalesPresentationPriceReader` (Sales, implementación interna) orquesta
  `IPricingResolver`, `SalesLinePackagingResolver`,
  `SalesLineCommercialRules.PresentationUnitPrice`, `SalesUnitTaxConfig`,
  `SalesFiscalScale` y `SalesUnitPriceQuoter`. El cotizador recibe ahora el factor
  de la presentación (opcional, 1 por defecto, sin cambio para sus consumidores) y
  construye la misma línea que la factura: IRBPNR/ICE específicos se calculan sobre
  las unidades base de la caja. Lista predeterminada: `ResolveManyAsync` agrupado.
  Lista explícita: `IPricingResolver.ResolveManyForPriceListAsync`, extensión aditiva
  con la decisión exacta de `ResolveAsync(item, lista)` (lista inexistente, inactiva o
  no vigente cae al PVP con la moneda de la lista; asignación y regla activas; ítem
  sin precio base ausente) y consultas constantes, reutilizando los núcleos de Pricing. Producto no vendible, sin IVA de venta o sin precio base:
  error; cero es un precio válido. Catálogo SRI memorizado solo dentro de la
  lectura; sin caché global. Moneda = código ISO del precio resuelto (`USD `): el
  ERP no tiene catálogo oficial de símbolos.
- Errores de fila: todos los afectados en un único rechazo 422 con su número de fila;
  ninguna fila se excluye. Precio/barcode ausentes solo si la plantilla los usa;
  descriptivos ausentes quedan en null para el aviso del compositor.
- Logotipo: `LabelCompanyLogoSource` (Infrastructure) con `ICompanyBrandingResolver`
  e `IFileStorage`; lectura acotada a 20.000.000 bytes y dimensiones por cabecera
  Skia. Sin logo configurado o almacenado = null (aviso MissingLogo del compositor).
- Sin escrituras, tablas, migraciones ni dependencias nuevas. Cancelación propagada.

## Implementación local L3-C.2-A

API operativa `api/v1/labels/printing` (`LabelPrintingController`), política
`labels.generate`, separada del controller administrativo y de `labels.manage`. Sin
frontend, navegación Kernel ni integración desde Ítems. Solo contextos Central e Items;
Compras/Inventario responden 422.

- Consultas: GET `templates` (plantillas activas con versión publicada vigente: identidad,
  número y dimensiones, sin definición ni borradores/históricas), GET `paper-formats`
  (activos) con `skip`/`take` 1–200, y GET `defaults/{context}` (referencias, perfil,
  versión vigente si es válido e `isValid`; sin tokens; 404 sin default). Lecturas sin tracking.
- Configuración (`LabelPrintConfiguration`): por componente (plantilla con versión opcional,
  formato, perfil con nombre y DPI juntos) se aplica selección explícita válida → default
  válido del contexto → selección requerida (422). Una explícita inválida (inexistente,
  ajena, inactiva, borrador, versión histórica o de otra plantilla) se rechaza sin
  sustituirla. La compatibilidad física papel/versión se valida siempre. Tenant, empresa y
  usuario salen del contexto autenticado; la lista de precios opcional pasa al proveedor.
- Caso de uso compartido `LabelPrintPreparer`: autoriza `labels.generate` antes de leer,
  resuelve configuración, invoca `ILabelCommercialDataProvider` (que vuelve a exigir
  `labels.generate`, `items.view` y `pricing.view` si hay precio) y `LabelComposer`. POST
  `prepare` devuelve con envelope la configuración efectiva y su origen, filas en el orden
  y cantidades solicitados con los datos comerciales usados, etiquetas, páginas, avisos,
  momento de resolución UTC y huella. No genera PDF ni persiste nada.
- Huella (`LabelPrintFingerprint`): SHA-256 hexadecimal sobre representación canónica
  versionada (`zh.labels.print-preparation/v1`), con nombre, longitud y valor por campo,
  marca propia para null, decimales invariantes sin ceros de escala. Cubre tenant, empresa,
  usuario, contexto, referencias solicitadas, plantilla/versión/número/definición
  publicada, geometría del papel, perfil, lista de precios, filas (identidad, referencias,
  copias, datos resueltos) y hash y dimensiones del logo. Excluye instantes, nombres de
  configuración y tokens. Detecta cambios; no es credencial.
- POST `generate` recibe `{fingerprint, request}`, vuelve a autorizar, resolver y componer;
  si la huella difiere responde 409 `LABEL_PREPARATION_STALE` (envelope) sin PDF. Si
  coincide, `ILabelPdfRenderer.Render` sobre la composición recién validada: PDF binario,
  `Cache-Control: no-store`, headers `X-Label-Count`, `X-Label-Pages`,
  `X-Label-Resolved-At` (UTC ISO 8601) y `X-Label-Notice-Count`, expuestos por CORS; el
  detalle de avisos solo viaja en prepare. Sin base64, almacenamiento, URLs ni historial.
- Recursos: `LabelJobSlots` (antes limitador del preview) es el singleton único para preview
  del diseñador, prepare y generate: dos trabajos activos por tenant/empresa/usuario,
  liberación garantizada ante error o cancelación. Presupuesto de 30 s por trabajo con
  cancelación cooperativa vinculada a consultas, compositor y renderer; al vencer se lanza
  `TimeoutException` y nada se entrega. Se conservan los límites de filas, copias,
  elementos, PDF y geometría existentes. Sin escrituras ni consultas por fila.
- `labels.generate` se declara en la capacidad `settings.system` mediante
  `OperationPermissionsCsv`, igual que `labels.manage`, para su clasificación comercial.

## Implementación local L3-C.2-B

Pantalla operativa única `/labels/print` (`LabelPrintPage`), registrada en Kernel bajo
Configuración › Sistema con permiso `labels.generate` y la capacidad `settings.system` ya
clasificada; el contenedor Sistema también se muestra con ese permiso. No concede
`/settings/labels` ni `labels.manage`. Consume solo `api/v1/labels/printing`; sin cambios de
endpoints, motores, composición, renderer ni dependencias. La apertura desde Ítems se describe en
[L3-C.3](#implementación-local-l3-c3); sin Compras ni Inventario.

- Selección con el picker oficial de Ítems (`itemPickerFacade`, requiere `items.view`):
  filas individuales y «Agregar presentaciones» (una fila por presentación activa restante del
  mismo ítem/variante). Variante y presentación vacías = default del servidor. Copias enteras
  positivas; máximo 200 filas y 1.000 copias totales. Sin cálculos comerciales: precio,
  barcode y cantidades se muestran tal como los resuelve prepare.
- Configuración: plantillas publicadas y formatos activos paginados (`take` 200 hasta página
  corta). Valor vacío = default válido de Central (se omite en la solicitud); nunca se elige la
  primera opción. Default ausente (404) o inválido se informa y exige plantilla, formato y
  perfil explícitos. Perfil y DPI se envían juntos. Lista de precios opcional solo con
  `pricing.view` (`priceListLookupFacade`).
- Flujo (`useLabelPrint`): toda modificación de selección o configuración invalida preparación
  y PDF y aborta la solicitud en curso; respuestas tardías u obsoletas se ignoran (incluido
  cambio de empresa). Prepare y generate no se duplican. Generate envía exactamente la solicitud
  preparada y su huella; 409 `LABEL_PREPARATION_STALE` descarta preparación y PDF, informa y
  exige nueva preparación explícita. Cambio de empresa, sesión o permisos conocidos remonta la
  pantalla.
- PDF: un único Blob y una URL temporal (revocada al reemplazar, invalidar o desmontar) para
  preview, descarga e impresión (diálogo del sistema; instrucciones de escala 100 % y sin ajuste
  de página). Sin localStorage, base64 ni regeneración para descargar o imprimir.

## Implementación local L3-C.3

LABELS-L3-C.3: integración desde Ítems.

Acción «Generar etiquetas» en el listado de `ItemsPage` mediante una columna de selección
opcional de `ItemListTable` (solo ítems activos, máximo 200), visible con `items.view` y
`labels.generate`. Reutiliza `/labels/print` y el mismo formulario; sin pantalla nueva ni
cambios backend, Kernel, endpoints, motores o renderer.

- Fachada pública `labelPrintNavigationFacade.ts` (`useOpenLabelPrint`,
  `readLabelPrintSelection`): solo referencias (ítem y, si existen, variante/presentación
  explícitas), sin precios, datos comerciales ni permisos. La selección se guarda en memoria
  como ticket ligado a tenant, empresa, usuario y versión de sesión; el estado de navegación
  lleva solo su identificador opaco. Abrir una nueva selección invalida los tickets anteriores;
  el vigente puede leerse de nuevo. Selección vacía, mayor a 200 o con identificadores
  inválidos se rechaza. Otra empresa o sesión, o un ticket desconocido (p. ej. tras recargar),
  se descarta con aviso y la pantalla abre como acceso directo Central.
- `/labels/print`: acceso directo = contexto Central sin filas; desde Ítems = contexto Items,
  filas precargadas con una copia y referencias explícitas conservadas. Consulta el default
  del contexto (`defaults/{context}`) y mantiene ese contexto en prepare y generate. Nombres y
  presentaciones se leen del detalle oficial de Ítems. No prepara, genera ni imprime
  automáticamente; límites, validaciones, invalidación, huella y ciclo de vida del PDF sin
  cambios.

## Experiencia de usuario LABELS-UX-01

Reorganización exclusivamente frontend de las pantallas existentes, sin cambios de endpoints,
contratos, permisos, base de datos, motores ni renderer. Aceptada por el
propietario el 2026-12-19. CLOSED documental con revisión estática independiente favorable de ChatGPT del 2026-12-22.

- **Administración** (`/settings/labels`): una sola navegación (`ZHTabBar`) entre Plantillas,
  Formatos de papel y Configuración predeterminada; sin pestañas internas Lista/Nuevo. Formato y
  predeterminado se editan en `ZHModal` con el registro oficial de cambios sin guardar; las
  plantillas, en el [diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a); acciones
  secundarias como `ZHIconButton`.
- **Listado de plantillas**: cabecera compacta en una fila con el título «Plantillas», la ayuda
  contextual oficial («Cómo diseñar y guardar») y las acciones Actualizar y Nueva plantilla.
- **Diseñador**: siete secciones con `ZHFormSection`: 1 Diseño de etiqueta (cabecera con nombre editable,
  versión, estado y Guardar/Cerrar o Cancelar); en la columna izquierda, 2 Tamaño de la etiqueta y 3 Contenido
  (añadir los cinco tipos y lista de capas: orden de pintura, subir/bajar, eliminar, marca de error);
  en la central, 4 Vista del diseño (representación proporcional orientativa: cajas HTML posicionadas
  en porcentaje, selección por clic), 6 Configuración de prueba y 7 Vista previa PDF del servidor,
  explícitamente definitiva; en la derecha, 5 Propiedades del elemento seleccionado (posición y
  tamaño, contenido, tipografía, alineación y ajuste, trazo y compatibilidad del código). Las secciones
  6 y 7 forman una zona tenue con borde discontinuo y la marca «No se guarda en la plantilla»:
  parámetros transitorios frente a las propiedades que sí se guardan. En móvil el orden es 1 → 7. Elementos nuevos con geometría válida apilada dentro de la etiqueta; sin espacio
  compatible se informa cómo corregirlo. Errores Zod por campo y elemento, validados en vivo.
- **Formatos de papel**: rollo u hoja con `ZHToggleTile`; rollo fija una fila, una columna y
  separaciones cero (campos deshabilitados); esquema orientativo de página, márgenes y celdas.
  Zod refleja `LabelGeometry.ValidatePaper` (cuadrícula del rollo, celda mínima de 10 mm por eje)
  con el error junto al campo; el backend sigue siendo autoridad.
- **Predeterminados**: resumen de los cuatro contextos con explicación, referencias (también las
  inactivas, nombradas), perfil · DPI y estado (Configurado / Inválido / Sin configuración predeterminada). Sin
  plantillas publicadas o formatos activos se informa, se enlaza a la sección y no se guarda.
- **Generación operativa** (`/labels/print`): 1 Productos y copias, 2 Configuración (con default
  válido se resume y la configuración explícita queda plegada, se abre ante un error), 3 Preparación
  y revisión, 4 PDF, descarga e impresión (solo tras preparar). Contratos de solicitud, huella,
  invalidación y ciclo de vida del PDF sin cambios.
- Ayuda contextual mediante `HELP_KEYS`/`helpRegistry` (`labels.*`) con textos i18n es/en.
  Geometría calculada aplicada por `ref` (`useDynamicGeometry`), sin `style` en JSX; CSS de
  composición en `modules/labels/labels.css` (prefijo `lbl-`). Sin dependencias nuevas.
- Observaciones de aceptación visual: tablas de predeterminados, selección y revisión agrupadas por
  significado (ZH-DS-TABLE-DENSITY-01), sin desplazamiento horizontal a 390 px; la vista aproximada
  muestra los mismos datos ficticios que la vista previa del servidor (texto plano, sin componer);
  los formatos indican etiquetas por hoja y tamaño máximo por etiqueta (márgenes y espacios
  descontados, truncado a centésimas, nunca al alza); en rollo los cuatro controles de distribución
  se sustituyen por una explicación y conservan sus valores; terminología para usuarios no técnicos
  vía i18n y ayuda oficial; medidas visibles con punto decimal ([estándar](data-standards.md)).
- Evidencia: pruebas Vitest de Labels y `e2e/labels-ux.spec.ts` (páginas y CSS reales con API
  simulada, 1440 px y 390 px, sin desborde horizontal). Estas pruebas no acreditan por sí mismas aceptación
  UX ni física; la del propietario consta en [Validación física L5](#validación-física-l5).

## Experiencia de usuario LABELS-UX-02

Diseño asistido del código de barras con la regla única del motor
([caja mínima](#implementación-local-l2-a)); aceptado por el
propietario el 2026-12-19; CLOSED documental con revisión estática independiente favorable de ChatGPT del 2026-12-22. Sin cambios de persistencia, permisos ni dominios
comerciales.

- `POST /api/v1/labels/designer/barcode-check` (`labels.manage`, empresa operativa, envelope oficial):
  `definitionJson`, DPI 203/300, `sampleBarcodeType` (EAN13 predeterminado, EAN8, Code128) y
  `sampleBarcodeValue` opcional. Devuelve
  la muestra, las cajas mínimas con y sin texto legible y, por elemento Barcode en orden: caja
  actual (`available`), mínima (`required`), `compatible` y `adjustment`. El ajuste usa el tamaño
  mínimo desde la posición actual, desplazando solo el propio elemento lo necesario para quedar dentro
  de la etiqueta, y se valida con `LabelTemplateDefinition.Parse` (límites y reserva de espacio); nunca
  mueve otros elementos. Sin ajuste, `adjustmentBlocker` es `LabelTooSmall` u `Overlap`. Sin PDF ni
  escrituras; no ocupa `LabelJobSlots`.
- Compatibilidad tipográfica: la misma solicitud devuelve `texts`, un resultado por elemento Text obtenido
  por `LabelComposer.FitText` con `LabelTextLayout` y las métricas del servidor sobre el valor de muestra:
  `Fits`, `Truncated` (permitido, solo con «Cortar con «…» y avisar»), `Overflow`, `Unsupported` (carácter
  sin glifo) o `Empty`. Informa la caja actual, el ancho y alto del texto completo (en Wrap, el ancho actual),
  las líneas y el alto de línea, medidos componiendo el mismo texto sin límite de caja. No reduce la letra
  ni modifica otros elementos; el precio sigue sin admitir truncado. Es la regla del preview y de la
  generación, que conserva la validación de los datos reales.
- Orientación en el diseñador: el código de barras distingue etiqueta más pequeña que el ejemplo
  (`LabelTooSmall`, con enlace a «Configuración de prueba» y aclaración de que el ejemplo no cambia el
  código real), elemento insuficiente (ajuste al mínimo) y superposición (`Overlap`). Cada texto muestra
  su estado en propiedades («Ajuste del texto»), en la lista (Revisar / Se recorta con «…») y en la vista
  (marca de error o de truncamiento); la corrección depende del caso: más alto si una línea no cabe,
  más espacio, letra menor o un tratamiento permitido. El aviso de elementos por corregir permite
  seleccionar cada uno y bloquea la vista previa PDF hasta corregirlos.
- Identificación de rechazos (`LabelIssueScope`): el preview del diseñador nombra el elemento como
  la interfaz («Código de barras 2»: tipo y posición en la lista), nunca «Fila 1»; la generación
  operativa conserva «Fila N» y, en el rechazo de tamaño del código, el producto afectado.
- Código de ejemplo: EAN13 y EAN8 usan siempre su ejemplo válido fijo; Code128 admite un valor propio
  (`sampleBarcodeValue`, 1 a 100 caracteres) para representar códigos numéricos o alfanuméricos reales
  sin la incompatibilidad artificial de un ejemplo fijo largo. `LabelDesignerSamples.Barcode` lo valida con
  `ILabelBarcodeEncoder.Validate` en verificación y preview (mismo mensaje «Código de ejemplo no
  válido: …»); otro tipo con valor propio se rechaza. Tipo y código son estado transitorio del
  diseñador en memoria: no se guardan en la plantilla, la base de datos ni los datos comerciales ni
  alteran Ítems. Representación, verificación y preview usan el mismo tipo y valor; la compatibilidad
  corresponde al ejemplo y la generación operativa valida el código real de cada producto.
- Frontend: «Resolución de la impresora» (203 DPI — Resolución estándar, 300 DPI — Alta resolución)
  con ayuda oficial que pide la resolución real de la impresora; junto a ella, tipo y código de ejemplo
  (editable solo en Code 128), disponibles antes de añadir el primer código. Al seleccionar un código:
  código de ejemplo, dimensiones actuales y mínimas del servidor, estado, alcance de la compatibilidad
  y «Ajustar al tamaño mínimo». Un código
  nuevo se coloca con la caja mínima del servidor; sin espacio se informa con las medidas reales y no
  se añade. La verificación se repite tras 300 ms sin cambios de definición, resolución, tipo, código
  de ejemplo o texto legible; cada cambio cancela la solicitud pendiente y descarta su respuesta. Un documento inválido
  queda «Sin verificar»; un código de ejemplo vacío también y bloquea la vista previa. Un código incompatible se marca (trama y borde discontinuo) en la vista
  aproximada y en la lista, y la vista previa PDF se bloquea hasta corregirlo; el servidor vuelve a
  validar. No hay cálculo geométrico del código en TypeScript; las medidas estáticas
  aproximadas se eliminaron.
- Evidencia tipográfica (motor real, Arial): etiqueta 32 × 25 con nombre de 28 × 3 mm a 8 pt no cabe en
  ninguno de los tres tratamientos (una línea mide 3,25 mm) y el PDF lo rechaza igual; con 3,3 mm de alto o
  7 pt cabe. Compatible, desbordamiento a lo ancho, truncamiento permitido, salto de línea con y sin alto,
  precio compatible e incompatible: verificación y preview PDF coinciden.
- Evidencia: `LabelBarcodeCompositionTests` (codificador, medidor y compositor reales): para
  20 × 20, 30 × 20, 45 × 30 con elemento 42 × 26 y 60 × 40, a 203/300 DPI, EAN13/EAN8/Code128, con
  y sin texto, la compatibilidad informada coincide con `Compose` y el mínimo es exacto al centésimo;
  ajuste con y sin espacio. `LabelsHttpTests` (PostgreSQL real): verificación y preview coinciden
  y el preview nombra el elemento. Code 128 de ejemplo (motor real): 4 dígitos en 20 × 20; 6 y 8
  dígitos en 30 × 20 y 32 × 25, a 203 y 300 DPI, compatibles y con PDF; alfanumérico que excede
  30 × 20 incompatible igual que el PDF; ejemplos inválidos rechazados. Un mínimo de 203 DPI puede
  quedar estrecho a 300 DPI (módulo de 3 puntos, 0,254 mm): el diseñador lo informa y el ajuste lo
  corrige. Vitest y `e2e/labels-ux.spec.ts` (API simulada: solo UX).

## Administración de etiquetas LABELS-UI-01-A

Organización de la administración (`/settings/labels`, `labels.manage`) sobre las tres pestañas existentes;
aceptada por el propietario el 2026-12-19. Sin cambios de persistencia ni
migraciones (salvo el [predeterminado opcional](#predeterminado-opcional-labels-ui-01-a)), permisos, motores PDF/código/tipografía, precios ni pantalla operativa.

- **Contrato administrativo**: `LabelTemplateDto` añade `publishedSize` y `draftSize` (`LabelSizeDto`, null si
  no existe la versión); `LabelVersionDto` añade `widthMm`/`heightMm`. Se proyectan desde
  `LabelTemplateVersion` con `ILabelRepository.CurrentVersionSizes`: una consulta por lote para la página o
  la plantilla devuelta por un comando, nunca una por plantilla. No se usan endpoints de `labels.generate`.
- **Plantillas**: listado, historial y edición según el [diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a).
- **Formatos de papel**: grupos Identificación, Tipo, Dimensiones, Márgenes (con su finalidad, distinta del
  espacio interno del diseño), Distribución (oculta en rollo, que conserva una etiqueta por página) y
  Resultado. Papel físico y espacio por etiqueta se muestran por separado y se recalculan con cada cambio.
  Plantillas activas publicadas compatibles e incompatibles con su tamaño y el exceso por eje. Guardar no
  exige plantillas compatibles y nunca se ajustan valores automáticamente.
- **Geometría única**: `paperLabelSpace` y `labelFit` (`labelSchemas.ts`) sobre `paperMaxLabel` en centésimas
  exactas: la misma desigualdad que `LabelGeometry.ValidateFit`. Es compatibilidad dimensional; contenido,
  resolución e impresión física se verifican en el diseñador y al generar.
- **Predeterminados**: finalidad de la preferencia (opcional; la impresión admite configuración explícita
  válida), Central e Ítems operativos, Compras e Inventario «Reservado» (configuraciones y contratos
  conservados). Opciones con tamaño de plantilla y espacio del formato; veredicto antes de guardar con
  exceso por eje y acciones «Elegir otro formato», «Revisar márgenes» y «Revisar el diseño». Una combinación
  conocida como incompatible no se envía; el servidor conserva la validación definitiva. Perfil y DPI se
  explican como salida PDF, no como selección de impresora física.
- **Errores y continuidad**: con un modal abierto los errores se muestran dentro de él (campo junto al
  control, general en el aviso); 409 ofrece «Recargar datos» sin reintentar; los valores se conservan. Tras
  guardar una plantilla, un formato o una preferencia se ofrecen acciones opcionales (formatos, predeterminados,
  plantillas, impresión si hay `labels.generate`), sin navegación ni guardado automáticos; la navegación
  respeta la protección de cambios sin guardar.
- Evidencia: `LabelsHttpTests` (PostgreSQL real) para tamaños de lista, comando e historial; Vitest
  (`LabelsSettingsCompatibility.test.tsx`: rollo 32 × 25 con y sin márgenes de 1 mm, A4 con distribución,
  márgenes y separaciones, recálculo inmediato, borrador pendiente, consulta, 422 y 409 en modal,
  contextos, siguiente paso, cambio de empresa) y `e2e/labels-ux.spec.ts` a 1440/390 px (API simulada).

### Presentación y ayuda general (LABELS-UI-01)

Solo presentación, conforme a [DS-HELP-01](../frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01);
sin cambios de API, permisos, rutas, schemas, ciclo de vida ni motores. Aceptado por el propietario el 2026-12-19.

- **Ayuda general** (`LABELS_*_OVERVIEW`, `LABELS_TEMPLATES_HISTORY`, `LABELS_PAPER_FORM`, `LABELS_DEFAULT_FORM`):
  una por pestaña activa en el encabezado, diseñador (junto a su propio encabezado), modales de historial, formato y
  predeterminado, e impresión. Sustituye títulos repetidos e introducciones; las ayudas de campo y sección se conservan.
- **Listados**: barra de acciones a la derecha y tabla común `lbl-table` con columna de acciones en las tres pestañas;
  hasta 768 px cada fila es un bloque. Estados, motivos de bloqueo, avisos y compatibilidad siguen visibles.
- Evidencia: `LabelsHelp.test.tsx` y `e2e/labels-ux.spec.ts` a 1440/390 px (API simulada).

### Predeterminado opcional (LABELS-UI-01-A)

El predeterminado de cada contexto es una preferencia opcional, nunca una restricción de impresión.
Aceptado por el propietario el 2026-12-19.

- **Quitar**: POST `defaults/{context}/clear` (`labels.manage`) con el `rowVersion` leído. Baja lógica
  (`LabelContextDefault.IsActive=false`, columna `is_active` en la baseline única), sin borrado físico ni cambios
  en plantillas o formatos; auditoría `Default`/`Clear` en la misma transacción. Sin default activo: 404; token
  obsoleto: 409; otra empresa: 404. Tras quitarlo, GET administrativo y operativo responden 404 y la impresión
  exige selección explícita.
- **Volver a asignar**: PUT con `rowVersion=null` reactiva la misma fila, protegido por su token persistido;
  enviar el token del default retirado responde 409.
- **Interfaz**: la ayuda general de la pestaña explica que configurar es opcional y no restringe las plantillas disponibles; estado
  «Sin configuración predeterminada»; «Quitar» con confirmación solo en contextos configurados (también
  inválidos); 409 ofrece «Recargar datos». En `/labels/print` la ausencia se informa como aviso informativo y se
  eligen manualmente plantilla activa publicada, formato activo y perfil; con default válido se precarga y
  «Cambiar configuración» lo sustituye solo para esa impresión. Compatibilidad física validada por el servidor.
- Evidencia: `LabelDefaultsTests` (dominio), `LabelsHttpTests.Defaults` (PostgreSQL real), contrato OpenAPI de
  15 operaciones, `LabelsSettingsPage.test.tsx`, `LabelPrintPage.test.tsx` y `labelsService.test.ts`.

### Diseñador único de plantillas (LABELS-UI-01-A)

Un único diseñador (`LabelDesigner`) para crear, consultar y modificar plantillas; el versionado es interno.
Aceptado por el propietario el 2026-12-19. Sin migraciones, permisos nuevos ni cambios de
motores PDF, códigos de barras, tipografía, precios o contabilidad.

- **Listado**: nombre, dimensiones (publicación vigente; sin ella, la del borrador) y disponibilidad para
  imprimir; acciones Nuevo, Ver, Historial y Activar/Desactivar. Un borrador previo con cambios se indica
  («Borrador vN pendiente»). En móvil cada fila es un bloque (nombre; dimensiones y estado; acciones), sin
  columnas comprimidas ni acciones cortadas; el historial sigue la misma disposición.
- **Nuevo / Ver**: el mismo diseñador editable, con el nombre como campo de la cabecera. Nuevo parte de la
  definición vacía de 10 × 10 mm; Ver lee las versiones (sin escrituras) y abre la publicación vigente.
  Abrir, consultar o modificar controles nunca escribe ni crea borradores.
- **Guardar**: deshabilitado sin cambios, sin nombre, con errores de la definición o sin elementos, con el
  motivo junto a la acción. Una sola solicitud: POST `templates` (`name`, `definitionJson`) crea la plantilla
  y publica la versión 1; PUT `templates/{id}` (`rowVersion`, `name`, `definitionJson` y, si existe un
  borrador previo, `draftId`/`draftRowVersion`) aplica el nombre y, si la definición difiere semánticamente de
  la publicada vigente, publica una versión nueva. Sin cambios no escribe. Todo ocurre en una transacción
  (`LabelSupport.SaveStaged` con `IUnitOfWork.ExecuteInTransactionAsync` para el alta, que inserta la plantilla
  antes de publicar por la referencia mutua plantilla↔versión; `SaveChanges` único para la edición) junto
  con la auditoría; ante cualquier fallo se conserva la versión vigente y nada queda publicado a medias.
  Las versiones anteriores se conservan; el estado activo/inactivo no cambia. Una plantilla inactiva se
  consulta en solo lectura y el servidor rechaza publicarla (422). El nombre duplicado (409
  `UNIQUE_VIOLATION`) se marca en el campo, sin recarga; un token obsoleto (409) exige recarga explícita.
- **Cerrar / Cancelar**: Cerrar sale sin cambios pendientes; con cambios la acción es Cancelar y descarta
  tras la confirmación oficial, sin escrituras. Los valores se conservan si Guardar falla.
- **Borradores previos**: el dominio admite un borrador por plantilla. Si su contenido difiere de la
  publicada, el diseñador lo identifica y ofrece «Recuperar borrador vN» (carga su definición sin pérdida).
  Guardar consume el borrador (lo actualiza y publica, con su token); sin recuperarlo, reemplazarlo exige
  confirmación. El servidor rechaza (409) un guardado que no identifique el borrador vigente.
- **Historial**: versiones con tamaño y estado (vigente, anterior, borrador pendiente). «Consultar» reutiliza el
  diseñador en solo lectura (configuración de prueba y vista previa disponibles); al cerrar vuelve al
  historial. «Usar como base» abre el diseñador como plantilla nueva con esa definición, sin persistir hasta
  Guardar.
- **Validación diferenciada**: errores de la definición (bloquean Guardar, aviso con acceso a cada elemento y
  error junto al campo); incompatibilidad del código o texto con el ejemplo de prueba (aviso «Con el ejemplo»,
  no bloquea Guardar ni marca la plantilla como dañada; bloquea solo la vista previa PDF); compatibilidad
  dimensional con formatos (Formatos de papel y predeterminados); validación definitiva de los datos reales al
  preparar la impresión.
- **API**: `templates/{id}/changes` admite solo `Activate`/`Deactivate`; `UpdateDraft`, `CreateDraft`,
  `Publish`, `Rename` y `Duplicate` se retiraron (GREENFIELD). Los métodos de dominio de borrador y publicación
  se conservan como implementación interna de Guardar.
- Evidencia: `LabelsHttpTests` (parcial `.Saving`, PostgreSQL real: alta publicada, consulta y guardado sin
  cambios sin escrituras, renombrado sin versión, versión nueva con historial intacto, 409 por token y por
  nombre, 422 sin publicación ni renombrado parcial, borrador previo con y sin token, inactiva, permisos y
  aislamiento entre empresas), `LabelsPostgreSqlTests` (alta y publicación en una transacción; fallo sin
  restos), `OpenApiContractTests` (14 operaciones administrativas), Vitest (`LabelDesigner.saving.test.tsx`,
  `LabelsSettingsPage.test.tsx`, `LabelsSettingsCompatibility.test.tsx`) y `e2e/labels-ux.spec.ts` a 1440/390 px.

## Validación física L5

Estado: **parcialmente aceptada** por el propietario el 2026-12-19, junto con la aceptación funcional del motor, UX y
UI. No bloquea la producción del ERP independiente. Resultados informados por el propietario:

| Prueba | Configuración | Resultado |
|---|---|---|
| Impresión térmica | Gainscha GA-2408T, 203 DPI; plantilla de 32 × 25 mm, versión v7; controlador con formato personalizado «ERP ZH 32x25» y escala 100 %; producto PILSENER LATA TERMO 473CC, Code128 `12345`, PVP USD 2.80 | Visualmente conforme |
| PDF en hoja | 12 etiquetas distribuidas 5+5+2 | Visualmente conforme |
| Medición y escaneo de la última impresión térmica | — | Confirmados por el propietario; L5 térmica aceptada |
| Impresora convencional | — | Diferida por falta de equipo |

La confirmación térmica del propietario acredita el equipo y formato indicados, sin extenderse a otros modelos,
resoluciones o formatos. L5 convencional permanece diferida: los puntos abiertos siguen exigidos por la
[especificación V1](../specifications/label-engine-v1-design.md). L4 permanece fuera del alcance autorizado.

## 1. Frontera y dependencias

Vertical `Labels` según [patrón Accounting](architecture.md#patrón-de-referencia-módulo-accounting). Domain contiene únicamente reglas propias de plantillas y configuración; Application orquesta casos de uso y contratos; Infrastructure implementa EF, composición gráfica dependiente de bibliotecas y salida; API autentica y entrega; frontend consume la fachada pública del módulo. No ERP.Shared, microservicio, base separada ni dependencia de Platform. Aplicar ADR-001/002/004/013 y [Backend](backend.md).

```mermaid
flowchart LR
  UI[Consumidores ERP] --> F[Formulario compartido Labels]
  F --> A[API / casos de uso Labels]
  C[Configuración Labels] --> A
  A --> P[Proveedores autorizados]
  P --> O[Contratos de Ítems / Compras / Inventario / Pricing]
  A --> T[Plantillas y formatos]
  A --> L[Composición declarativa]
  L --> R[Renderizador PDF]
  R --> F
```

Los módulos consumidores no importan repositorios ni implementaciones de Labels; comunicación mediante contratos/fachadas, MediatR u orquestación permitida. Labels no accede a tablas de otros dominios ni invoca sus endpoints HTTP internamente. No realizar impresión dentro de transacciones comerciales, no emitir eventos de negocio ni generar asientos, movimientos o documentos fiscales. Un error de impresión no revierte una operación confirmada.

## 2. Modelo propio y persistencia

Todos los registros editables tienen scope Company con TenantId y CompanyId obtenidos del contexto autenticado. Aplicar [arquitectura](architecture.md), [persistencia](../database/database.md), [seguridad](../security/security.md) y auditoría vigente. IDs opacos, referencias verificadas por empresa, filtros globales y restricciones de BD; ninguna referencia entre empresas. No duplicar maestros comerciales.

| Concepto | Campos lógicos mínimos y restricciones |
|---|---|
| LabelTemplate | Id, nombre, estado activo/inactivo, familia de datos `Product`, versión publicada actual nullable, datos de auditoría y concurrencia. Nombre no vacío y único por empresa según normalización canónica. |
| LabelTemplateVersion | TemplateId, número de versión positivo único por plantilla, schemaVersion, estado Draft/Published, ancho/alto de etiqueta, definición declarativa, datos de auditoría. Máximo un borrador por plantilla. Publicada inmutable. |
| LabelPaperFormat | Id, nombre, estado, ancho/alto de página, márgenes, filas/columnas, separación horizontal/vertical. Concurrencia optimista. |
| LabelPrintProfile | Parámetros lógicos PDF: resolución objetivo y nombre; no almacena impresora, dirección IP, driver o credenciales. Puede ser configuración estructurada sin entidad separada si no tiene ciclo de vida propio. |
| Defaults por contexto | Una asignación por empresa y contexto registrado: plantilla, formato y perfil compatible. No crear scopes adicionales. |

Los conceptos no obligan a cinco tablas. Para L1 se propone persistir plantilla, versión, formato y asignación de defaults; perfil PDF como parte de la asignación/configuración validada mientras no necesite administración independiente. Definición declarativa como documento JSON estructurado versionado, no EAV. Persistir referencias relacionales fuera del JSON cuando requieran integridad referencial. Usar el patrón vigente de concurrencia optimista EF; publicar mediante transacción propia y protección de unicidad de borrador/número, sin locks de negocio. No borrar físicamente versiones publicadas. Desactivar plantilla o formato no borra versiones ni reasigna defaults silenciosamente; un default inválido se informa y exige selección válida. Sin migración de datos de Ítems ni cambio de baseline hasta autorización de implementación y aplicación del procedimiento de migraciones.

Ciclo: Guardar valida y publica en una transacción una versión inmutable y vigente; cada modificación guardada publica una versión nueva y conserva las anteriores ([diseñador único](#diseñador-único-de-plantillas-labels-ui-01-a)). Usar una versión como base crea, al guardar, una identidad independiente. Desactivar bloquea nuevas generaciones; no invalida artefactos ya entregados. Las versiones anteriores quedan disponibles para consulta administrativa, no para impresión operativa en V1. El preview de diseño puede usar borrador y datos ficticios; la impresión operativa exige versión publicada vigente. Publicación y modificación concurrente deben rechazar versión obsoleta, sin pérdida de datos. No hay historial de trabajos ni snapshots comerciales.

## 3. Configuración y defaults

Configuración específica de Labels bajo Configuración del ERP; reutilizar [configuración organizacional](../functional/company-configuration.md#configuración-organizacional) donde aplique. La asignación de referencias plantilla/formato se mantiene en Labels para preservar integridad relacional; no replicar un resolver jerárquico ni introducir claves dinámicas de OrgSettings. Branding se obtiene del contrato existente `ICompanyBrandingResolver` y recursos de empresa autorizados; no duplicar logotipo. Si se necesita una preferencia escalar de negocio en OrgSettings, emplear catálogo de definiciones, resolver tipado y escritura oficial; nunca acceso directo al repositorio desde Labels.

Orden V1: elección explícita válida del usuario → default válido del contexto empresa → selección requerida. Sin fallback implícito a otra empresa o sucursal ni primer registro arbitrario. Contextos registrados: formulario central, Ítems, Compras, Inventario; familia Product común. Un cambio en defaults no modifica plantillas ni trabajos abiertos. Recursos iniciales opcionales de solo lectura se copian a borrador de empresa; no catálogo global editable.

## 4. Plantilla declarativa

Schema V1 cerrado, con `schemaVersion=1`, dimensiones decimales en mm, lista ordenada de elementos con identificador estable único, tipo, x/y, ancho/alto y propiedades tipadas. Origen arriba izquierda; x/y no negativos, ancho/alto positivos; caja completa dentro de etiqueta. Orden de lista = orden de pintura. Sin rotación arbitraria de elementos en V1; orientación física mediante dimensiones. Coordenadas y tamaños con máximo dos decimales de mm; rechazar exceso, no redondear silenciosamente. Fuente de tamaño en puntos, familia permitida instalada en runtime, alineación izquierda/centro/derecha y negrita. No fuentes remotas.

| Tipo | Propiedades adicionales |
|---|---|
| Text | Texto fijo limitado o clave de campo autorizada; alineación, tamaño, negrita, política de desbordamiento. |
| Barcode | Clave de campo barcode, representación de texto legible opcional; simbología resuelta desde datos registrados, no desde texto arbitrario. |
| Logo | Recurso de branding de empresa, ajuste proporcional dentro de caja; si ausente, aviso y espacio vacío. |
| Line | Grosor positivo, orientación horizontal/vertical. |
| Rectangle | Grosor de borde positivo, sin contenido ejecutable. |

Claves Product propuestas: `product.name`, `product.sku`, `product.brand`, `presentation.name`, `presentation.baseQuantity`, `price.final`, `barcode.value`. Los nombres son un catálogo cerrado en código, no rutas de propiedades. Precio y barcode faltantes son errores si la plantilla los requiere. Otros campos descriptivos opcionales vacíos generan aviso. Texto descriptivo: wrap o truncamiento explícito con aviso; precio/barcode nunca truncados. Validar solapamiento de cajas que oculten símbolos o precio; admitir superposición decorativa que no comprometa legibilidad. Rechazar propiedades desconocidas, HTML/CSS, SQL, scripts, reflexión, expresiones, URL y binarios arbitrarios. Validación al guardar, publicar y generar; preview de borrador no es publicación.

## 5. Proveedores de datos y contrato de consumo

Caso de uso único de preparación/generación. Entrada lógica: contexto registrado, selección (IDs de ítem/variante/presentación o documento y líneas de origen), copias enteras por fila, versión publicada, formato, perfil y selección de lista de precios si procede. El cliente no aporta tenant/company ni valores de barcode/precio como autoridad. El backend verifica permisos, pertenencia, estado y compatibilidad antes de resolver datos en lote. Las filas devuelven identidad de selección, campos tipados, avisos y errores. El motor recibe exclusivamente modelo de datos resuelto, sin entidades EF. Un proveedor nuevo añade contrato/registro y claves permitidas, no cambia composición ni PDF.

| Contexto | Resolución |
|---|---|
| Central / Ítems | IDs de producto activo, variante y presentación activas compatibles, consultas oficiales de Ítems. |
| Compras | Documento confirmado visible y líneas persistidas; validar sucursal. Resolver producto/presentación contra maestro vigente; cantidad sugerida solo si entero inequívoco; sin redondeo propio. Servicios y líneas inválidas requieren exclusión explícita. |
| Inventario | Productos seleccionados dentro del contexto autorizado; no derivar copias automáticamente de stock ni modificarlo. |

El proveedor de Compras/Inventario reutiliza la proyección Product para no duplicar nombre, barcode o precio. Mantener diferenciadas selección de origen y tipo de dato de plantilla. Si una fila falla, impedir PDF completo hasta corregir o excluir explícitamente. Mantener orden solicitado y cantidad exacta, sin deduplicar filas silenciosamente. Permitir cancelar y volver a seleccionar.

### Precio

Fuente [ADR-021](../decisions/ADR-021-pricing-engine-ssot.md), [ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md) y [precisión](data-standards.md). Resolver lista explícita permitida o default oficial; no inventar cliente ni promociones. Utilizar `IPricingResolver` mediante contrato permitido y `SalesLineCommercialRules.PresentationUnitPrice` como autoridad de precio sin impuestos por presentación (ADR-053 §21). La cotización fiscal existente `QuoteSaleUnitPriceQuery` corresponde a una unidad base sin descuento; no demuestra por sí sola la cotización final de una caja, particularmente con impuestos específicos. Resolver el total final de la presentación con la configuración fiscal y las reglas de línea oficiales, sin multiplicar el PVP final de unidad por el factor. El código consultado confirma que `SalesUnitPriceQuoter` es `internal static` en Sales y que los casos de uso de cotización/búsqueda lo consumen: no importarlo desde Labels ni convertirlo en API pública improvisada. Antes de L1/L2 definir y verificar una consulta/adaptador de lectura en el dominio propietario que reutilice cálculo existente para datos persistidos y presentación; no reutilizar directamente el endpoint de cotización de edición como autoridad de valores del cliente. Si no existe contrato exacto, extender únicamente la superficie de lectura con autorización; no duplicar fórmulas ni modificar el motor fiscal. Verificar contexto comercial, impuesto incluido, moneda y representación oficial. Falta de cotización válida = error cuando se solicita precio; precio cero válido no equivale a dato ausente. No aplicar multiplicación de empaque, impuestos ni redondeo en Labels. Sin guardar precio en plantilla.

### Barcode

[Ítems](../functional/items.md) es autoridad de identidad y catálogo. Seed `BarcodeTypeDefinitionConfiguration.cs` consultado: EAN13, EAN8, QR, Code128, Internal, Other. V1 admite EAN13/EAN8 con longitud, dígitos y checksum válidos; Code128/Internal compatibles con Code 128. QR/Other no soportados V1; UPC no es tipo independiente en el seed. No inferir tipo por longitud, normalizar, sustituir, truncar ni completar valor; mantener ceros iniciales. Verificar el barcode de variante o empaque exacto, nunca sustituir código de unidad para caja. Si falta barcode válido de presentación, ofrecer plantilla sin símbolo o corregir el dato en Ítems por su flujo oficial. Internal largo requiere dimensión suficiente; no acortar GUID.

## 6. Geometría, composición y PDF

Modelo gráfico independiente de tecnología: cajas físicas, texto resuelto, imagen autorizada y símbolos con dimensiones. Calcular capacidad por página con la desigualdad: márgenes + columnas × ancho de etiqueta + (columnas−1) × separación ≤ ancho de página; equivalente para filas/alto. Rollo V1: una etiqueta por página, tamaño de página incluye márgenes declarados. Hoja: llenar filas de izquierda a derecha, arriba a abajo; última página parcial; sin etiquetas ficticias. Prohibir escalado automático, recorte y cambio de orientación implícito. Convertir mm a puntos PDF mediante 72/25.4 solo en renderer; redondeo técnico no cambia datos de negocio. Validar dimensiones del PDF generado.

Símbolos: módulo entero en resolución objetivo (203/300 DPI como perfiles iniciales propuestos), zona de silencio y altura suficientes según simbología y biblioteca. No estirar bitmap para encajar. Si no cabe, error accionable. Verificar geometría, decodificación digital del PDF rasterizado y lectura física; la primera no sustituye la segunda. Sin afirmación de cumplimiento GS1 avanzado.

Stack ya autorizado: QuestPDF, ZXing.Net, SkiaSharp ([stack](stack.md), [desarrollo](../development/development.md)). Se ha localizado `ERP.Infrastructure/Codes/Barcodes/Code128BarcodeGenerator.cs` y su contrato en `ERP.Application.Codes.Barcodes`; su implementación actual acepta exclusivamente Code128, genera PNG con ZXing/SkiaSharp y margen fijo de 5. `BarcodeSymbology` solo contiene Code128. Reutilizar para Code128/Internal si acredita geometría; EAN13/EAN8 requieren implementaciones aditivas específicas conforme al patrón de extensión del generador (sin alterar el generador Code128 consumido por RIDE). QuestPDF se usa en RIDE; crear renderer Labels independiente, no modificar renderer ni diseños fiscales congelados. Verificar API, licencia aplicable, fuentes/runtime Linux y salida de prueba antes de confirmar adaptador. Si el generador existente no sirve para EAN o geometría requerida, extensión aislada y autorizada dentro del stack; no dependencia nueva sin procedimiento oficial. No crear ZPL/TSPL ni adaptadores vacíos.

## 7. API y ciclo de artefacto

Superficie propuesta (rutas/DTO definitivos sujetos a convenciones y verificación del código): consultas de plantillas/formatos/defaults, comandos de borrador/publicación/desactivación/duplicación/configuración, preparación de selección y generación PDF. Usar CQRS, FluentValidation, Result, políticas Kernel y contrato de errores [Backend](backend.md), [API](../integration/contracts.md). No segundo envelope; éxito binario según patrón oficial de archivos, errores JSON oficiales. No HTTP interno ni exposición de datos de otros dominios.

Generación sin persistencia durable V1: backend resuelve, compone y devuelve un PDF autorizado; frontend conserva Blob en memoria asociado a la solicitud actual, muestra ese mismo Blob y usa esos mismos bytes para descargar/imprimir. Metadatos mínimos (recuento, avisos, momento de resolución) se exponen por contrato de respuesta acordado con el mecanismo de archivos existente; no duplicar payload base64 ni inventar protocolo antes de verificarlo. Preparación anterior es informativa; generación vuelve a autorizar y validar; si cambió información material desde preparación, exigir revisión explícita, sin imprimir automáticamente. Tras cambiar selección/configuración, empresa, sesión o permisos conocidos, invalidar Blob, cancelar solicitudes y revocar URL temporal. No URLs públicas, caché compartida ni persistencia en localStorage. `Cache-Control: no-store` para PDF. Reimpresión nueva consulta datos actuales; no prometer reproducción histórica ni confirmar impresión física por diálogo.

## 8. Frontend y navegación

Vertical `frontend/src/modules/labels`, fachada pública específica de apertura (candidata `labelPrintNavigationFacade.ts`, conforme a [naming](naming.md)) y tipos; configuración y formulario central usan los mismos hooks/servicios. Consumidores pasan referencias y contexto, no lógica de etiquetas. Componentes oficiales ZH, formularios, mensajes, i18n, accesibilidad y wrappers de página conforme a [Frontend](../frontend/frontend.md). Configuración de plantillas/formatos/defaults en Configuración; operación central y acciones desde Ítems/Compras/Inventario; ubicación y permisos definitivos mediante Kernel y [mapa de menú](../navigation/menu-map.md). Sin menú duplicado por consumidor. Estados: selección, preparación, edición de cantidades, generación, preview listo, error/cancelado. Deshabilitar imprimir sin PDF vigente; doble clic no inicia múltiples generaciones; abortar/ignorar respuestas obsoletas. Preview del diseñador con datos ficticios, preview operativo del PDF real; impresión por diálogo, instrucciones de escala 100 % y desactivar ajuste de página.

## 9. Seguridad y límites

Aplicar [seguridad](../security/security.md) y registro Kernel: permisos distintos para administrar y generar, más lectura del origen y acceso a precios cuando aplique. Verificar contexto de empresa y sucursal al resolver cada fila; acceso a configuración no concede lectura comercial. No exponer costo, datos privados ni identificadores de otras empresas en errores. No acceso a red local, archivos arbitrarios, URL remotas o comandos raw; logos solo desde almacenamiento autorizado. Auditoría de modificaciones de configuración mediante infraestructura existente, sin crear Process Audit ni historial de impresiones. No enviar documentos a Platform.

Límites iniciales de diseño, sujetos a prueba representativa antes de aceptación: 200 filas, 1.000 copias totales, 50 elementos por plantilla, 20 MB de PDF, 30 s de generación, dimensiones físicas entre 10 y 500 mm por eje de etiqueta y página hasta 500 mm por eje, máximo 500 caracteres por texto fijo, máximo dos generaciones simultáneas por usuario/empresa. Aplicar también límites globales de API y recursos; usar el más restrictivo. Validar antes de expandir copias; cancelación propagada, memoria acotada, consultas batched sin N+1, no colas nuevas. Si límites son incompatibles con necesidades reales, ajustar con evidencia y actualizar este contrato antes de implementar/aceptar; no elevar sin control. No registrar contenido completo de PDF ni datos sensibles en logs.

## 10. Extensión y condiciones de implementación

Futuro: nuevos proveedores, símbolos, renderizadores y preferencias por los puntos de extensión anteriores, no entidades preventivas. Mantener contratos globales y freeze; no alterar F0–F6, SRI, Accounting, Pricing o inventario. El alcance y las pruebas pertenecen a la [especificación](../specifications/label-engine-v1-design.md).

Pendientes técnicos antes de autorizar código: verificar firmas exactas de consultas de Ítems/Compras/Inventario y contrato de precio de presentación, permisos y ruta de navegación, mecanismo binario y metadatos, diseño de extensión EAN y geometría de generador, licencia/runtime QuestPDF, convenciones EF y guardrails de la vertical. Son verificaciones acotadas, no autorización para modificar Core. No declarar L0 cerrado técnicamente mientras esos puntos sigan abiertos. No publicar una SSOT funcional de Labels hasta que exista comportamiento implementado y validado.
