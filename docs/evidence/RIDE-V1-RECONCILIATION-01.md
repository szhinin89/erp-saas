# RIDE-V1-RECONCILIATION-01 — evidencia de implementación

## Cierre del alcance aprobado

2026-12-09. **CLOSED técnico y funcional**, por orden expresa del propietario.
Implementación: `73888a57296a7a8842ae919a6b6bfe99160433cb`.
Correcciones: inventario CI `0b7a7247dfd02d6053474621fe86c3aaa3238634`, aserciones visuales
`5636dee4539a9ba17fac76db5fe0dde8cb69e7b6`, DI `641df8f1532d566f9a3fad62c1c6f09eb74b1163`.
Evidencia confirmada en la orden: **CI #1287 SUCCESS**, [run 48389927664](https://github.com/szhinin89/erp-saas/actions/runs/48389927664),
verificado directamente por ChatGPT en GitHub; **21 jobs aprobados, cero fallidos, Azure omitido**.
Gate previo del propietario **29/29 PASS**; correcciones posteriores **4/4 y 2/2 PASS**;
staged guardrails **PASS**. Aprobación visual del propietario acreditada; identidad vigente
`commercial-layout-5`; retenciones e históricos protegidos.

La implementación se retira de la cola activa. **COR-02 tributario permanece como requisito
obligatorio previo al GO de producción**; XSD y autorización de conservación no acreditan
conformidad tributaria. **Producción ERP V1 permanece NO-GO**.
Este cierre supera las menciones anteriores a revisión, aprobación visual, commit, CI y cierre
pendientes. Los apartados siguientes son registros históricos, no tareas activas ni instrucciones
para repetir pruebas. En esta actuación solo se concilia documentación, sin staging, commit, push,
merge, despliegue ni nuevas pruebas funcionales.

## Gate final — READY FOR COMMIT

2026-12-09. Revisión independiente aprobada. Gate final del propietario: **29/29 PASS**, 0 fallos,
0 omitidas. Sin nuevas pruebas funcionales ni cambios de código productivo. Staging limitado a los
57 archivos revisados (44 modificados, 13 nuevos) sobre `main@263bcc49e14aa1f83feccc62c8ce1e78f8a12cb2`;
golden históricos intactos y artefactos de `output/` fuera del commit. Identidad vigente
`commercial-layout-5`. COR-02 tributario sigue siendo requisito previo al GO de producción.
Commit, push, merge y despliegue pendientes de la autorización final del propietario.

## Consolidación final — CONSOLIDATED / PENDING FINAL GATE

2026-12-09. El propietario aprobó visualmente factura y NC de COR-03, con los tres ajustes finales.
Consolidación sin cambios estéticos ni de código productivo desde la aprobación. COR-01, COR-02,
XML, motor fiscal y funcionalidades comerciales/financieras no se modifican.

**Identidad y golden.** La identidad `commercial-layout-5` y su baseline los introdujo esta misma
intervención, sin commit: la baseline previa se generó antes de COR-03, nunca se aprobó y no existe
ningún PDF almacenado con `fingerprint-2-*`. Por eso se consolida en esa identidad, sin abrir otra
versión paralela. Los 6 golden de `GoldenFiles/commercial-layout-5/` se reemplazan por los candidatos
exportados con `RIDE_GOLDEN_CANDIDATES` desde el render aprobado, después de revisarlos visualmente.
Los 6 golden históricos de la raíz de `GoldenFiles/` (`declared-totals-4`) quedan byte a byte
iguales a HEAD. Copia local de la baseline anterior no aprobada, candidatos, comparativa y hashes
en `output/pdf/ride-cor03/consolidacion/`.

| Validación | Resultado |
|---|---|
| `RideGoldenFileTests` contra la baseline previa a COR-03 | 6/6 FAIL esperado (cambio visual aprobado) |
| `RideGoldenFileTests` tras consolidar, dos ejecuciones | 6/6 PASS en ambas (render determinista) |
| Variantes `RideReconciliationTests` (presentaciones, contado, cuotas mixtas, sin logo, 70 líneas, NC parcial, logo vertical) | 7/7 PASS; inspección visual completa |
| Multipágina | 7 páginas; encabezado de tabla repetido en las 6 con detalle; resumen y pagos al final |
| Retenciones | `RenderRetentionAsync` idéntico a HEAD; secciones `Retention*` y `QrFooterSection` sin cambios; los helpers compartidos usan la rama anterior por defecto |

Las descripciones largas se ajustan en dos líneas, con la presentación debajo; los plazos
de crédito se muestran en días y el total coincide con el XML en todas las variantes.
No se repiten las 53 pruebas focales ni las 8 lecturas Code128/QR: el código que cubren no ha
cambiado desde su última ejecución PASS. Inventario final: 57 archivos (44 modificados y 13 nuevos),
el mismo que en la entrega previa; los golden cambian de contenido, no de cantidad.
COR-02 tributario sigue siendo requisito obligatorio antes del GO de producción.
Gate final y revisión independiente: ver [Gate final](#gate-final--ready-for-commit).

## COR-03 — gate visual del propietario

**Revisión posterior: composición favorable; aprobación definitiva pendiente.** Por instrucción
del propietario se conserva el diseño general, colores, tipografía, bordes, detalle y totales.
Los únicos ajustes productivos de esta revisión están en `HeaderSection`, `AdditionalInfoSection`
y la condición de composición de esa sección en `QuestPdfRideRenderer` (solo factura/NC).
Logo: área de 54 → 78 pt, conservando `FitArea`; en el PDF real su ancho visible pasa de
106.95 a 162.75 pt, misma proporción. Sin logo, caja del emisor con altura natural y padding
tributario vertical 12 → 6 pt; inicio del bloque cliente 12 pt más arriba. Sin información
adicional se omiten título, borde y espacio de la sección; las retenciones conservan su rama.

Nuevas vistas previas: `output/pdf/ride-cor03/ajustes/factura.pdf` y
`output/pdf/ride-cor03/ajustes/nota-credito.pdf`. Mismo XML, branding, cifras y una página por
documento; verificación por extracción e inspección visual completa. El PDF anterior se conserva.
Decodificación real de Code128 y QR desde regiones de los PDFs finales rasterizadas a 300 y
600 dpi, sin reescalar los recortes: **8/8 PASS**, contenido exacto de la clave de acceso de
49 dígitos. Se reutiliza ZXing/SkiaSharp ya existente, sin dependencias productivas nuevas.
Evidencia legible por máquina: `output/pdf/ride-cor03/ajustes/codes-manifest.results.json`
y `geometry.json`. Esto acredita lectura digital de estos renders, no una prueba física con
impresora o dispositivo. Sin cambio de los generadores, QR, barras ni su tamaño aprobado.
Prueba existente de sección vacía reforzada para verificar ausencia del título.
Tras estos ajustes se reejecutó el comando focal del gate técnico: **53/53 PASS**, cero omitidas.
Comparativa resultado anterior → ajustes: `output/pdf/ride-cor03/ajustes/comparativa-resultado-ajustes.pdf`;
mismo XML, una página por documento e igualdad del multiconjunto de valores decimales
(`ajustes/verification.json`). Paquete de diffs y estado Git en `output/pdf/ride-cor03/entrega/`.
El gate visual definitivo, golden files y consolidación siguen pendientes, sin commit ni push.

2026-12-09. **RIDE-OBS-03 — VISUAL ACCEPTANCE PENDING**. La revisión anterior fue
rechazada visualmente; sus pruebas automatizadas no acreditan aceptación. Candidato visual
preparado por orden expresa, sin consolidar plantilla ni actualizar golden files.

Referencia obligatoria inspeccionada completa: `C:/Users/Sebas/Downloads/RIDE_referencia_visual_aprobada.pdf`
(factura y NC). Se trata como referencia visual; sus datos, logo y avisos ilustrativos no se
convierten en instrucciones ni contenido tributario del ERP. Se reproduce la composición con
los campos reales del layout y el branding disponible, conservando todas las filas de totales.

**Entrega local:** `output/pdf/ride-cor03/resultado/factura.pdf`,
`output/pdf/ride-cor03/resultado/nota-credito.pdf` y
`output/pdf/ride-cor03/comparativa-anterior-propuesta-resultado.pdf`.
La comparativa contiene dos láminas vectoriales, una por documento, con tres columnas:
render anterior al COR-03, primera iteración de propuesta y resultado preliminar ajustado.
Cada columna usa exactamente el mismo XML y branding; la columna intermedia conserva una
iteración anterior de la propuesta, antes del ajuste final de bordes, espacios y tipografía.
El resultado completo de cada documento cabe en una página y no se presenta como aprobado.

Se reutilizan XML `authorized.xml` locales existentes, sin consultas de BD ni cambios de storage:
factura 001-001-000000017 de Zhinin Fernando y NC 001-001-000000004 de Sebastian Zhinin.
La factura utiliza su logo SUMAK almacenado; la NC no tiene un logo local asociado que se
pueda acreditar y se representa sin inventarlo ni utilizar la marca de otra empresa.
La fecha de autorización no consta en estos XML puros: se conserva «no disponible»;
no se reconstruye desde el nombre del archivo ni desde la clave de acceso. No se completan
denominaciones de pago ausentes del layout de esta exportación directa.

**Validación del agente:** build y render QuestPDF; **53/53 PASS**, cero omitidas, en las
pruebas existentes del renderer/secciones y las siete variantes visuales de conciliación.
No se repiten suites de pagos, XML, finanzas, proyecciones o PostgreSQL no afectadas.
Las seis variantes cortas caben en una página; la de 70 líneas pagina en siete.
Factura/NC reales: una página cada una; inspección visual de ambas páginas completas.
Extracción PDF confirma igualdad del multiconjunto de todos los valores decimales entre
anterior y resultado. XML de entrada idéntico entre etapas; hashes y comprobación en
`output/pdf/ride-cor03/verification.json`. El método completo de render de retención y la
resolución de storage coinciden literalmente con la copia inicial. Los cambios en helpers
compartidos conservan la rama visual anterior para retenciones.

Herramienta temporal de revisión PDF fuera de dependencias del proyecto; sin PackageReference
nuevos. Snapshot de las secciones iniciales y exportador de revisión en `tmp/ride-cor03/`.
El exportador crea los dos layouts desde los parsers existentes y los entrega a ambos renders;
el render anterior se compila únicamente como herramienta temporal de comparativa, no se agrega
otra implementación al producto. No escribe sobre PDFs históricos.

**Gate del propietario:** abrir los tres PDFs entregados y confirmar **APROBADO** o indicar
los ajustes visuales necesarios en factura/NC. Es el gate solicitado expresamente por el
propietario, además del flujo de revisión de `enforcement.md`; un PASS automatizado no lo sustituye.
Solo después se podrá consolidar la revisión visual, versionar su identidad y actualizar
las baselines aprobadas. No se declara cumplida RIDE-OBS-03 ni CLOSED.

Comando focal del gate técnico, desde la raíz, si el propietario lo ejecuta:

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests --no-restore --filter 'FullyQualifiedName~RideReconciliationTests.Xml_and_ride_preserve_declared_values_and_render|FullyQualifiedName~QuestPdfRideRendererTests|FullyQualifiedName~RideRenderingSectionsTests|FullyQualifiedName~RetentionRideRenderingSectionsTests|FullyQualifiedName~QuestPdfRideRendererRetentionTests' --logger 'console;verbosity=minimal'
node tools/architecture/run-all.mjs --only documentation
git diff --check
```

Sin staging, commit, push, merge ni despliegue. COR-01/COR-02 y funcionalidades principales
no se modifican en COR-03. Los registros siguientes conservan su evidencia anterior;
sus menciones a diseño/golden no equivalen a aceptación visual de esta corrección.

Fecha: 2026-12-09. **CORRECTED / PENDING INDEPENDENT REVIEW**.
Resultado posterior a la revisión: [COR-01/COR-02](#corrección-cor-01-y-cor-02).
Informe temporal de entrega; el contrato funcional está únicamente en
[Backend — RIDE](../architecture/backend.md#ride).

## A. Base y estado

Rama `main`; HEAD base `263bcc49e14aa1f83feccc62c8ce1e78f8a12cb2`, coincidente con la orden.
Árbol inicial limpio. Sin staging, commit, push, merge, despliegue ni emisión SRI.
Cambios disponibles para revisión independiente. Ninguna observación se declara CLOSED.

## B–E. Cambios y componentes reutilizados

| Capa | Archivos / intervención |
|---|---|
| Domain / RIDE | `RideLine` conserva detalles de línea; `RideModel` transporta nombres de pago resueltos fuera del renderer |
| Application / Sales | `SalesElectronicDocumentProjection`, providers de factura/NC; nuevo `SalesElectronicPaymentProjection` |
| Application / ElectronicDocuments | `ElectronicDocumentData`, builders 01/04; nuevo helper común de restricciones XSD por línea |
| Application / RIDE | parsers 01/04, layout existente, `RidePipeline`, documentación de la estrategia de nombres |
| Infrastructure / RIDE | renderer QuestPDF existente, `HeaderSection`, `LinesSection`, `PaymentsSection`; comentario de naming |
| Pruebas | proyecciones comerciales/pagos, fixtures del pipeline, almacenamiento/caché, regresión y evidencia visual; baseline visual versionada |
| Documentación | STATUS, WORK_QUEUE, Backend, infraestructura FROZEN, addenda ADR-023/025 y este informe |

OBS-01: snapshots de línea a `detallesAdicionales`, sin modificar descripción ni valores fiscales.
Los códigos reales (`UNIT`, `CAJA`, `KG`, etc.) permanecen sin traducciones inventadas.
Los tests cubren unidad, factores 6/12, fracción, descripción personalizada y presentación heredada
por devolución parcial; los parsers aceptan XML anteriores sin completar datos ausentes.
La proyección no tiene dependencia de Ítems: un cambio posterior del maestro no participa.

OBS-02: cuotas originales de crédito sustituyen sus marcadores; pagos inmediatos conservados;
igualdad exacta; ante ambigüedad conserva códigos/importes previos sin inventar plazos (COR-02). Reutiliza `SalesSettlementPolicy`, cronograma del documento,
resolución SRI/fallback y builder/parser/sección de pagos. Nombres del catálogo oficial existente
se resuelven en Application; renderer recibe datos neutros. No se consulta cartera actual.

OBS-03: logo proporcional más alto e integrado con emisor, sin placeholder rojo; descripción más
ancha y detalles secundarios; números alineados; filas completas y encabezados repetidos.
Se suprimen columnas vacías no modeladas e información adicional vacía; códigos auxiliares históricos
se conservan y hacen visible su columna cuando existen. Retenciones conserva sus
secciones propias y se verifica con las suites existentes.

OBS-04: el mismo layout expresa si pagos aplica al tipo; NC omite sección y espacio. Una factura
aplicable sin datos conserva el diagnóstico existente. No se agregan pagos al XML de NC.

Protección histórica: renderer `commercial-layout-5`, especificación `1.1.0`, misma metadata y
estrategia de storage. Identidad física `fingerprint-2-{SHA256}` del fingerprint completo con empresa.
Prueba PostgreSQL conserva fila, ruta, hash y bytes anteriores y verifica nueva fila/caché.
Prueba de storage real separa renderer, empresa y tenant sin sobrescribir el archivo legacy.

Excepción FROZEN: exclusivamente DTO/proyección y datos adicionales/plazos en builders existentes,
más presentación/versionado RIDE expresamente autorizados. Justificación y compatibilidad en
[ADR-023](../decisions/ADR-023-electronic-documents-v1-closure.md),
[ADR-025](../decisions/ADR-025-ride-design-freeze.md) e
[infraestructura](../architecture/frozen-infrastructure.md#ride-v1-reconciliation-01).

## F. Protección del núcleo

El diff no cambia `SriTaxCalculator`, entidades financieras de Sales, autorizaciones comerciales,
Inventario, Kardex, Caja, CxC, Contabilidad, Compras/Gastos, XAdES, SOAP, secuencias, estados,
reintentos, recuperación, retransmisión, XSD, bootstrap ni migraciones. No se accedió a credenciales.
Tests de proyección y correspondencia conservan cantidad, precio, descuento, impuestos y total
de las fuentes originales; el RIDE no calcula conversiones ni importes fiscales.

## G. Pruebas ejecutadas

Comandos completos y salidas en `output/pdf/ride-reconciliation/validation/` (artefactos locales).

| Gate focal | Resultado |
|---|---|
| Application: RIDE, builders 01/04, providers Sales, proyecciones comerciales/pagos | 183/183 PASS |
| Domain: RIDE | 36/36 PASS |
| Infrastructure: render, retenciones, storage, naming, reconciliación y golden versionados | 75/75 PASS |
| PostgreSQL real: caché y concurrencia | 5/5 PASS |
| PostgreSQL real: histórico anterior + nueva versión/caché, prueba ampliada | 1/1 PASS |
| Architecture.Tests: RIDE y ElectronicDocuments | 55/55 PASS |
| `npm.cmd run architecture:check` | PASS, 199 tests y 0 nuevas violaciones |
| `check-architecture-guardrails.ps1 -SkipFrontendChunk` | PASS |

Se observaron fallos iniciales de fixtures al introducir el catálogo y cambiar la identidad física;
se adaptaron los dobles, la expectativa de versión y la ruta usada para provocar un fallo real de storage.
La implementación inicial cambió un fixture de Crédito sin cronograma a un método inmediato;
COR-02 restituye la prueba original de crédito y corrige la barrera descubierta. COR-01 adapta
únicamente el guard RIDE a plazo no negativo ya admitido por Ventas/XSD.
La comparación contra los seis golden anteriores falla por los cambios visuales aprobados: se conservan
esos archivos y se agrega la baseline `GoldenFiles/commercial-layout-5`, con comparación binaria estricta
tras normalizar fechas. Tras la aprobación visual de COR-03, esta baseline se regeneró
(ver [Consolidación final](#consolidación-final--consolidated--pending-final-gate)).
No se omite ni desactiva ninguna aserción de golden.

## H. Contraste normativo y XSD

Fuente oficial consultada: [Ficha técnica SRI 2.34, julio 2026](https://www.sri.gob.ec/o/sri-portlet-biblioteca-alfresco-internet/descargar/f8d9bb36-5632-4f96-b463-b9265b55338c/FICHA%20TE%CC%81CNICA%20COMPROBANTES%20ELECTRO%CC%81NICOS%20ESQUEMA%20OFFLINE%20Versio%CC%81n%202.34.pdf),
Anexo 2 (RIDE, pp. 60–61), Anexo 3 (XML 1.1.0, desde p. 66), ejemplos de datos adicionales de línea
y de plazo/unidadTiempo, y tabla 24 (formas de pago). El RIDE refleja el XML y conserva identificación,
clave, barras, autorización y totales. Se conservan los importes declarados y no se inventan subsidios.

Se usan sin modificar los XSD embebidos `factura_V1.1.0.xsd` y `NotaCredito_V1.1.0.xsd`.
Los tests validan orden de datos adicionales antes de impuestos, cardinalidad 3 y longitudes 300;
los XML visuales 01/04 validan contra los esquemas, incluidos pagos con plazos de factura.
NC no declara pagos. No se duplica presentación mediante `unidadMedida`.
La prueba de correspondencia compara descripciones, presentación, subtotal de cada línea y total
entre DTO, XML y modelo RIDE. La validación XSD no se presenta como autorización tributaria ni SRI real.

## I–J. Evidencia visual e histórica

Directorio local: `output/pdf/ride-reconciliation/`.

| Caso | PDF y XML del mismo nombre |
|---|---|
| Unidad, dos cajas y fracción | `01-presentaciones.pdf` |
| Contado | `02-contado.pdf` |
| Mixto con dos cuotas | `03-mixto-cuotas.pdf` |
| Sin logo | `04-sin-logo.pdf` |
| Extenso, 70 líneas | `05-multipagina.pdf` |
| NC parcial | `06-nota-credito-parcial.pdf` |
| Logo vertical | `07-logo-vertical.pdf` |

`before/` y `after/` comparan los seis fixtures existentes con los mismos datos.
Los golden originales permanecen en sus rutas y sin cambios. PNG por página y
`pdf-inspection.json` permiten revisar la paginación y el texto. Datos sintéticos, sin clientes reales.
La inspección detectó una fila partida entre páginas; `ShowEntire` en las celdas corrige el corte,
y se verificó de nuevo la página siguiente. Revisión independiente y aprobación visual pendientes.

## K. Límites y pendientes reales

- Asignación no inequívoca, cronograma ausente/no utilizable o método no encontrado: salida previa
  conservada por autorización expresa, con códigos/importes intactos y sin plazos ficticios (COR-02).
  Pendiente tributario obligatorio antes de producción; XSD no acredita conformidad tributaria.
- Plazo cero original soportado por COR-01; se conservan los rechazos de plazos negativos y descuadre de pagos.
- No existe nombre histórico de presentación/unidad en los snapshots: se muestran códigos y factor originales.
- Denominación de pago: catálogo actual de solo lectura; código no encontrado conserva su código sin inferir nombre.
- Branding neutral preexistente: cambiar solo el logo no invalida automáticamente la caché; regeneración explícita.
- No se demuestra aceptación SRI real ni se autoriza producción. No se ejecutaron suites generales ajenas al alcance.

## L–M. Diff y gate del propietario

`git diff --check`, `git diff --stat`, `git status --short` y diff completo (incluidos nuevos archivos)
actualizados se entregan en `output/pdf/ride-reconciliation/corrections/review/`.
La carpeta `output/pdf/ride-reconciliation/review/` conserva la captura de la entrega anterior.
No hubo cambios concurrentes observados.

En PowerShell del propietario, desde la raíz:

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~COR01|FullyQualifiedName~COR02|FullyQualifiedName~SalesElectronicPaymentProjectionTests|FullyQualifiedName~InvoiceRideXmlParserTests|FullyQualifiedName~GetDataAsync_sin_mapeo_propio_cae_al_default_de_empresa"
```

Gate focal actualizado a las correcciones; comunicar PASS/FAIL después de revisar PDFs y diff.
El gate del agente no sustituye ese resultado ni la revisión independiente. Staging/commit corresponden
al propietario; no se realizaron ni se solicita cierre de las observaciones.

## Corrección COR-01 y COR-02

Estado: **CORRECTED / PENDING INDEPENDENT REVIEW**. Clasificación: COR-01 y COR-02 son
BUG REAL de la intervención inicial; KEEP para diseño, renderer, almacenamiento y golden.
Misma rama y HEAD base; no se descartan cambios de la entrega previa.

**COR-01 — causa y solución.** La proyección y RidePaymentInfo exigían plazo positivo, aunque
SalesInvoice.ReplacePaymentSchedule admite el mismo día y el XSD de factura establece
`plazo/minInclusive=0`. Se cambian exclusivamente las comparaciones a negativo/anterior.
No se agregan días, ni se modifican cronogramas, condiciones, precios, importes o efectos financieros.
Prueba RED: tres fallos reproducidos antes del fix (proyección, guard RIDE y cadena completa).
Prueba GREEN: proveedor real → InvoiceXmlBuilder → XSD oficial → InvoiceRideXmlParser → modelo,
layout y QuestPDF existentes. Cero y 15 días conservan sus vencimientos; negativo se rechaza en
dominio/proyección, XSD y parser. Evidencia nueva: `corrections/plazo-0.xml`, `.pdf`, `.page-1.png`
y el caso positivo `plazo-15`; no reemplazan ningún PDF/golden anterior.

**COR-02 — evidencia anterior y decisión.** Se extrajo y ejecutó el proveedor real del commit
`263bcc49e`, renombrado solo dentro de un harness temporal excluido del repositorio. Tres casos
emiten códigos/importes originales sin plazo y validan XSD: códigos de crédito distintos,
cronograma ausente y método no encontrado al emitir un documento ya autorizado. El handler comercial
de producción es idéntico al del commit base; dos pruebas nuevas demuestran autorización electrónica
con dos métodos de crédito/códigos distintos, con y sin cronograma original. No se llamó al SRI.
La ausencia de cronograma tenía además un fallback financiero preexistente de Ventas, que no se toca.

La ficha 2.34 exige plazo/unidadTiempo cuando corresponda; ni los datos originales ni el ERP asignan
cada cuota a un método de pago. XSD por sí solo no demuestra conformidad tributaria. El propietario
autorizó expresamente «exclusivamente como medida de compatibilidad con el comportamiento anterior»:
preservar esa salida si enriquecerla exige inventar datos, y registrar el pendiente antes del GO.
Se retiran las barreras nuevas de enriquecimiento. No se prorratea entre métodos, no se usa la última
fecha como plazo supuesto y no se reconstruye el cronograma desde catálogos ni cartera.

| Escenario | Base 263bcc49e | Intervención inicial | Corrección |
|---|---|---|---|
| Contado | Pago original sin plazo | Permitido | Igual, sin plazo ficticio |
| Crédito inequívoco, cuotas positivas | Pagos originales sin plazo | Cuotas con plazo | Cuotas reales conservadas |
| Cuota el día de emisión | Emite sin plazo | Rechazo nuevo | Plazo 0 real; sin alterar vencimiento |
| Dos códigos de crédito distintos | Emite filas originales | Rechazo nuevo | Mismas filas/códigos/importes, sin plazo inventado |
| Crédito sin cronograma | Emite filas originales | Rechazo nuevo | Mismas filas/códigos/importes, sin reconstrucción |
| Método no encontrado al emitir | Fallback SRI existente | Rechazo nuevo con cuotas | Mismo fallback y filas originales |
| Cronograma no utilizable: suma, escala o números duplicados | Proveedor no lo utilizaba | Rechazo nuevo | Pagos originales; no se proyectan cuotas defectuosas |
| Pagos no cuadran con total | Dominio no autoriza | Rechazo | Rechazo conservado; no es un escenario antes válido |
| Vencimiento anterior a emisión | Dominio no admite cronograma | Rechazo | Rechazo conservado; no es un escenario antes válido |

Pruebas de equivalencia: en los tres casos COR-02 los nodos XML `pagos` del proveedor base y
corregido son **idénticos**, incluido orden, códigos, importes y ausencia de campos de plazo.
Las diferencias de presentación ajenas a `pagos` se conservan por OBS-01.

**Validación focal, sin repetir suites completas:** 27/27 pruebas Application de correcciones,
proyección, parser afectado y fallback SRI original restaurado; 2/2 adicionales de los guards de
cronograma no utilizable; 3/3 del proveedor base; 3/3 comparaciones exactas de pagos.
Las 2 pruebas de autorización comercial están incluidas en las 27. Las salidas y filtros exactos
se entregan en `output/pdf/ride-reconciliation/corrections/validation/`. Los resultados históricos
de la entrega inicial permanecen arriba; no se presentan como nuevas ejecuciones.
Guardrails aplicables: Node/ratchet y PowerShell; resultados finales en la misma carpeta.
El primer `npm.cmd run architecture:check` tuvo 198/199 pruebas PASS y un fallo de enlace
documental mientras se escribía la sección destino. Con el documento completo, pasó esa prueba
focal (1/1) y pasó el escaneo/ratchet completo (0 nuevas violaciones); no se repitieron las otras
198 pruebas ni suites funcionales ajenas a la corrección. PowerShell y gate documental PASS.

**Higiene y límites.** Se añade únicamente la exclusión exacta
`/output/pdf/ride-reconciliation/` a .gitignore para conservar evidencia local sin incorporarla
con staging habitual. No hay archivos de esa ruta tracked ni staged. Ningún archivo de evidencia
o golden anterior se borra o sobrescribe; se verifican sus SHA-256 contra la captura previa.
No cambian renderer, diseño ni golden: no corresponde regenerar sus suites o aprobar nuevas imágenes.
No se repite PostgreSQL: no se cambian persistencia, locks, transacciones, scope ni invariantes de storage.

**Pendiente tributario antes de producción:** resolver formalmente la declaración de plazos en los
casos conservados sin plazo; la autorización de compatibilidad no acredita conformidad tributaria.
Registrado en [WORK_QUEUE §C](../agent/WORK_QUEUE.md#c-requisitos-previos-a-producción-producción-no-go).
Revisión independiente y gate PASS/FAIL del propietario pendientes; sin CLOSED ni producción GO.

**Diff de esta corrección:** archivos exactos y cambios incrementales frente a la entrega anterior
en `corrections/review/changed-files.json` y `corrections-only.diff`. `updated-full.diff` contiene
todo el cambio acumulado frente a HEAD, incluidos archivos nuevos de código, documentación y golden;
excluye únicamente los artefactos locales ignorados. Se entregan también las salidas reales de
`git diff --check`, `git diff --stat` y `git status --short`, sin staging ni commit.

Archivos intervenidos exclusivamente en esta corrección (rutas bajo la raíz):

| Grupo | Archivos |
|---|---|
| Producción | `backend/src/ERP.Application/Modules/Sales/Services/SalesElectronicPaymentProjection.cs`; `backend/src/ERP.Domain/Modules/Ride/ValueObjects/RidePaymentInfo.cs` |
| Pruebas | `backend/src/ERP.Application.Tests/Sales/AuthorizeSalesInvoiceHandlerTests.cs`; `SalesElectronicPaymentProjectionTests.cs`; `SalesInvoiceElectronicDocumentDataProviderTests.cs`; nuevo `SalesInvoiceElectronicDocumentDataProviderTests.Corrections.cs` (todos en el mismo directorio) |
| Higiene | `.gitignore`, únicamente la ruta de evidencia local RIDE |
| Documentación | `STATUS.md`; `docs/agent/WORK_QUEUE.md`; `docs/architecture/backend.md`; `docs/architecture/frozen-infrastructure.md`; addenda ADR-023 y ADR-025; este informe |
