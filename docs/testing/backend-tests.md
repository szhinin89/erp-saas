# Backend CI: distribución y resultados

## Labels LABELS-UI-01-A — tamaños administrativos

- `LabelsHttpTests` (PostgreSQL real, clase ya asignada): `publishedSize`/`draftSize` en alta, lista y Guardar
  (versión 50 × 30 y nueva versión 32 × 25) y `widthMm`/`heightMm` por versión sin alterar la definición anterior.
- Diseñador único (Guardar atómico): `LabelsHttpTests` parcial `.Saving` (misma clase, sin cambio de manifiesto):
  alta publicada, consulta y guardado sin cambios sin escrituras, renombrado sin versión, versión nueva con
  historial intacto, 409 por token y por nombre, 422 sin publicación ni renombrado parcial, borrador previo con y
  sin token, plantilla inactiva, permisos y aislamiento entre empresas. `LabelsPostgreSqlTests` (clase ya asignada):
  alta y publicación en una transacción y fallo sin restos. `OpenApiContractTests`: 15 operaciones administrativas.
- Predeterminado opcional: `LabelsHttpTests` parcial `.Defaults` (misma clase, sin cambio de manifiesto): quitar con
  403 para `labels.generate`, 404 en otra empresa, 409 con token obsoleto, 422 con token cero; después GET
  administrativo/operativo 404, prepare sin selección 422 y con selección explícita PASS; reasignación con token
  retirado 409 y como alta PASS. `LabelDefaultsTests` (dominio): `Clear` conserva la fila y `Assign` la reactiva.
  Resultados 2026-12-18: `LabelsHttpTests` + OpenAPI Labels 29 PASS, `LabelsPostgreSqlTests` 7 PASS, baseline vs
  modelo EF PASS, `LabelDefaultsTests` 5 PASS.
  Resultados 2026-12-18: `ERP.API.Tests` filtro Labels 28 PASS (incluye OpenAPI), `ERP.Infrastructure.Tests`
  filtro Labels 121 PASS, `ERP.Application.Tests` filtro Labels 64 PASS, `ERP.Domain.Tests` filtro Labels 21 PASS.

## Labels LABELS-UX-02 — código de barras del diseñador

- `LabelBarcodeCompositionTests` (parcial `.Designer`, clase ya asignada en
  `backend-test-groups.json`): 74 PASS en la clase. Matriz 20 × 20, 30 × 20, 45 × 30 con elemento
  42 × 26 y 60 × 40 × 203/300 DPI × EAN13/EAN8/Code128 × texto legible: compatibilidad informada =
  resultado de `Compose`; mínimo exacto al centésimo; ajuste con espacio, `LabelTooSmall` y `Overlap`;
  mensajes por elemento (diseñador) y por fila y producto (generación).
- `LabelsHttpTests.Designer` (PostgreSQL real): verificación y preview coinciden para EAN13/EAN8/Code128,
  PDF con el mínimo informado, tipo no admitido 422 y permiso `labels.manage`. Código de ejemplo de
  Code 128 (`sampleBarcodeValue`) a 203/300 DPI; valor inválido, vacío o en EAN13 → 422 (14 PASS).
- Código de ejemplo editable (`LabelBarcodeCompositionTests`, 83 PASS en la clase): Code 128 de 4 dígitos en
  20 × 20 y de 6/8 dígitos en 30 × 20 y 32 × 25 compatibles a 203/300 DPI con PDF real, mínimo exacto;
  alfanumérico que excede el espacio incompatible igual que el PDF; ajuste sin invadir otros elementos;
  ejemplos inválidos rechazados por el codificador oficial en verificación y preview.
- Compatibilidad tipográfica (`LabelBarcodeCompositionTests` parcial `.Text`, misma clase ya asignada; 97 PASS en
  la clase): caso del propietario 32 × 25 con nombre de 28 × 3 mm a 8 pt en Truncate/Wrap/Reject, compatible,
  desbordamiento, truncamiento, salto de línea, precio compatible e incompatible; verificación = preview PDF real
  y la medida requerida informada compone. `LabelsHttpTests.Designer`: el mismo caso por HTTP (`texts`, 422
  con «Texto 1» y PDF al alto de línea informado).
- `OpenApiContractTests`: 13 operaciones administrativas de Labels; inventario 598 operaciones
  (594 documentadas), 588 respuestas 2xx con envelope.

## Labels L3-C.2-A — API operativa

Técnicamente CLOSED en `9e0246d0a`, CI #1344 SUCCESS. Sin repetir suites
aprobadas de composición, renderizado, proveedor comercial ni Pricing.

- `LabelPrintingTests` (Application, grupo completo `application`): 18 casos PASS.
  Configuración explícita, default válido, inválido o de otro contexto, explícita inválida
  sin sustitución; plantilla inactiva, borrador, histórica o ajena; contextos no
  operativos; validación de perfil y huella; orden, `SelectionId`, copias y páginas;
  prepare/generate consistentes; 409 ante cambio de copias, perfil, precio, logo, papel o
  versión publicada; revalidación de `labels.generate` sin lecturas; rechazo comercial
  completo; huella determinista e invariante a cultura y escala decimal, sensible a cada
  valor material; límite compartido con el preview y liberación ante error; cancelación,
  presupuesto vencido y descarte del PDF cancelado tras renderizar.
- `LabelsHttpTests` (PostgreSQL real, clase parcial ya asignada a `api-03`): 5 casos
  nuevos PASS (15 en la clase). Acceso operativo sin `labels.manage` y rechazo sin
  `labels.generate`; solo plantillas publicadas activas y formatos activos; aislamiento
  de empresa; permisos comerciales condicionales; PDF real con headers, `no-store` y
  CORS; 409 `LABEL_PREPARATION_STALE` ante cambio de copias, precio y papel; errores JSON
  y ausencia de escrituras en Labels, auditoría e Ítems.
- `OpenApiContractTests` completa: 124 PASS (20,75 min). Inventario 597 operaciones,
  593 documentadas, 587 con envelope y 10 sin envelope; OrgConfig conserva sus cuatro excepciones.
- Afectadas PASS: `ApiErrorContractTests`, `ResultStatusMappingTests`,
  `CommercialEntitlementsHttpTests`, `CompaniesApiSurfaceSnapshotTests` (snapshot con el
  tag `LabelPrinting`), `ApiResponseContractSnapshotTests`, `InternalCapabilitiesHttpTests`
  (410 en total); `LabelDesignerTests`, Kernel/Labels de Domain (91), catálogo de
  integración y comercial de Application; `ERP.Architecture.Tests` 173;
  `architecture:check` y `check-architecture-guardrails.ps1` PASS.

Sin clases nuevas fuera de proyectos ya cubiertos: no cambia `tools/ci/backend-test-groups.json`.

## Labels L3-C.1 — proveedor comercial

Técnicamente CLOSED en `c539adc211`, CI #1343 SUCCESS; no se repiten suites aprobadas de
composición, renderizado, Pricing ni fiscalidad.

- `LabelCommercialDataTests` (Application, grupo completo `application`): 19 casos PASS.
  Unidad base y presentación, orden e identidad, variante/presentación ajenas o
  inactivas, producto inactivo o ajeno, barcode exacto con ceros iniciales, sin
  sustitución ni inferencia para presentaciones, ambigüedad y marca `NO_APLICA`;
  precio cero frente a ausente, presentación ADR-053 con IRBPNR específico igual a la
  línea oficial de factura, paridad con `QuoteSaleUnitPriceHandler` con ICE e IRBPNR
  específicos, responsabilidad tributaria, lista predeterminada y explícita agrupadas,
  catálogo SRI una vez por código, plantilla sin precio/barcode,
  permisos previos a toda lectura, límites, contexto y cancelación.
- `LabelCommercialIdentityPostgreSqlTests` (Infrastructure, PostgreSQL real): 2 casos
  PASS. Aislamiento tenant/empresa, valores exactos, mismo número de consultas para
  1 y 12 productos, solo `SELECT` y sin entidades seguidas.
- `LabelCompanyLogoSourceTests` (Infrastructure): 3 casos PASS.
- `PricingExplicitListBatchPostgreSqlTests` (Infrastructure, PostgreSQL real): 4 casos
  PASS. Paridad ítem a ítem con `ResolveAsync(item, lista)` para listas activa, vencida,
  futura, inactiva, sin asignaciones, inexistente y de otra empresa; regla de ítem,
  regla general, asignación inactiva, precio cero y ausente; aislamiento tenant/empresa
  y mismo número de consultas para 1 y 6 productos, solo `SELECT`.
- `LabelCommercialBarcodeValidationTests` (Infrastructure, codificador real): 12 casos
  PASS. Rechazo de QR, Other, EAN con dígito o longitud inválidos y caracteres no
  admitidos; aceptación exacta de EAN13 con ceros iniciales, EAN8, Code128 e Internal;
  sin validación cuando la plantilla no usa barcode.
- Afectadas: `SearchItemsForInvoiceContextualPricingTests` 10 PASS (consumidor del
  cotizador), `LabelComposerTests`, `PricingBatchResolutionParityTests` y
  `PricingOperationalPrecisionTests` PASS, `LabelBarcodeCompositionTests` PASS,
  `ERP.Architecture.Tests` 173 PASS, un caso de `LabelsHttpTests` que arranca el host
  con los registros DI nuevos PASS.

Las clases Infrastructure de Labels se asignan al grupo de `LabelsPostgreSqlTests` y la
de Pricing al de `PriceListCustomerRepositoryIntegrationTests` en
`tools/ci/backend-test-groups.json`.

## Labels L3-B — diseñador administrativo

Base aprobada por el propietario: `5842e0f9e`, CI #1340 SUCCESS, run `50119090767`,
24 jobs aprobados; L3-A técnicamente CLOSED. L3-B técnicamente CLOSED en `c539adc211`,
CI #1343 SUCCESS; no se repiten suites aprobadas del compositor, PDF, RIDE o fiscalidad.

- `LabelDesignerTests` (Application): 7 casos PASS para catálogo del runtime,
  geometría de una única copia, MissingLogo, esquema/DPI, contexto/cancelación y
  particiones de concurrencia con liberación de slots. Más 18 casos afectados de
  `IntegrationCatalogTests`: PASS.
- `LabelsHttpTests` conserva su clase y asignación `api-03` existente; el nuevo
  archivo parcial Designer agrega 8 casos, sin crear otra entrada de manifiesto.
  Sus 10 casos nuevos/afectados y el caso del catálogo HTTP de integración pasan
  sobre PostgreSQL real: permisos, contexto, PDF/no-store, dimensiones con la
  tolerancia física ya aprobada en L2-B, texto/barcode de muestra a 203/300 DPI,
  validaciones, avisos y ausencia de escrituras de plantillas/auditoría.
- Kernel conserva 98 entradas, 32 categorías y 66 pantallas: no hay permisos,
  menús ni capacidades nuevos. El catálogo Application y HTTP mantiene contrato
  1.0, determinismo y trazabilidad con los dos endpoints Labels nuevos.

La clase Application se incluye por el grupo completo `application`; la clase
HTTP ya está inventariada. No se altera la distribución de CI ni se añaden
excepciones. Contrato implementado: [Labels L3-B](../architecture/label-engine.md#implementación-local-l3-b).

## Labels L2-B — renderizador PDF

Autorizado el 2026-12-16. L2-A y L2-B aprobadas técnicamente sobre `aef95f3ae`,
CI #1338 SUCCESS ([run 50049868721](https://github.com/szhinin89/erp-saas/actions/runs/50049868721)),
según confirmación del propietario en LABELS-L3-A. Sin repetir pruebas aprobadas.
Inventario aditivo: 16 casos en
`LabelPdfRenderingTests.cs`, parte de la clase parcial existente
`LabelBarcodeCompositionTests`, ya asignada a `infrastructure-01`.
El manifiesto conserva la asignación existente. Para corregir CI #1335 (`df68dc2e5`),
Backend CI instala condicionalmente `poppler-utils` antes de las pruebas únicamente
en Linux e `infrastructure-01`, si falta `pdftoppm`; comprueba después su versión.
La dependencia es exclusiva de pruebas CI, sin cambios de runtime, Docker productivo ni NuGet.
La medición proporcional conserva la tolerancia de 0,01 mm y cubre peso normal/negrita,
tamaños enteros/fraccionarios, avances, ascenso y alto de línea. Medición y contornos
comparten métricas normalizadas a 1.000 pt según el [contrato Labels](../architecture/label-engine.md#implementación-local-l2-b).

| Cobertura nueva | Casos |
|---|---:|
| MediaBox A4/personalizado/rollo, posiciones, márgenes, separaciones, copias y última hoja parcial | 3 |
| PDF rasterizado y decodificado: EAN13/EAN8/Code128/Internal × 203/300 DPI | 8 |
| Texto acentuado y precio comparados con glifos Skia, logo, figuras y orden de pintura | 1 |
| Composición inválida y cancelación previa | 1 |
| Presupuesto de 30 s con reloj controlado y cancelación durante generación | 1 |
| Stream acotado: 20 MB exactos y rechazo del byte adicional | 1 |
| 1.000 páginas/copias, logo corrupto y límite de memoria del logo | 1 |

Windows/.NET SDK 10.0.404: 16/16 PASS; muestra de 1.000 copias en menos de 30 s.
Evidencia local no versionada: `.local/labels-l2b-results/labels-l2b.trx` y
`.local/labels-l2b-final-tests.log`. Las pruebas de stream/reloj no acreditan
interrupción ni límite de memoria nativos. Precisión física y limitaciones:
[contrato Labels](../architecture/label-engine.md#implementación-local-l2-b).

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter 'FullyQualifiedName~LabelBarcodeCompositionTests.Pdf_|FullyQualifiedName~Decodifica_el_PDF_real'
node tools/architecture/run-all.mjs
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
git diff --check
```

Guardrails afectados: layering Application/Infrastructure, precisión, stack
allowlist, cobertura CI por clase y referencias documentales. `run-all.mjs`:
PASS, cero infracciones nuevas; `check-architecture-guardrails.ps1
-SkipFrontendChunk`: PASS con Windows PowerShell. No se ejecutaron suites generales
ni pruebas de persistencia fuera del impacto.

El cierre técnico mediante CI #1338 SUCCESS sustituye el pendiente de CI de L2
registrado anteriormente. El helper requiere `pdftoppm` en Linux y falla sin
rasterizador real; la instalación condicional de CI descrita arriba permanece.
No se añaden conteos ni resultados locales nuevos. Licencia aplicable, validación
física y autorización de producción no se declaran satisfechas.

## Distribución vigente

Vigente desde `161128d3f` (CI-BACKEND-API-OPTIMIZATION-01), validado con CI #1303 SUCCESS. Las reglas
(agrupación, cobertura fail-closed, precarga y diagnóstico de bloqueos) se mantienen en
[Enforcement — Suite backend agrupada](../architecture/enforcement.md#suite-backend-agrupada); este
documento recoge la matriz, los conteos de referencia, la evidencia y los comandos.

`ci.yml` llama una sola vez a `backend-ci.yml`. El manifiesto
[`backend-test-groups.json`](../../tools/ci/backend-test-groups.json) es la fuente de la matriz:
**16 grupos**, como máximo **8 jobs simultáneos**, **25 minutos por job** y `fail-fast: false`.

| Grupo | Runner | Selección | Casos descubiertos (referencia) | PASS en CI #1303 |
|---|---|---|---:|---:|
| domain | Ubuntu | ERP.Domain.Tests completo | Sin filtro | PASS |
| application | Ubuntu | ERP.Application.Tests completo | Sin filtro | PASS |
| architecture | Ubuntu | ERP.Architecture.Tests completo | Sin filtro | PASS |
| api-01 | Ubuntu | 25 clases explícitas | 350 | 350 |
| api-02 | Ubuntu | 39 clases explícitas | 510 | 527 |
| api-03 | Ubuntu | 28 clases explícitas | 758 | 793 |
| api-04 | Ubuntu | 42 clases explícitas | 595 | 595 |
| infrastructure-01 | Ubuntu | 30 clases explícitas | 457 | PASS |
| infrastructure-02 | Ubuntu | 30 clases explícitas | 338 | PASS |
| infrastructure-03 | Ubuntu | 31 clases explícitas | 307 | PASS |
| infrastructure-04 | Ubuntu | 25 clases explícitas | 193 | PASS |
| infrastructure-05 | Ubuntu | 24 clases explícitas | 202 | PASS |
| infrastructure-06 | Ubuntu | 35 clases explícitas | 284 | PASS |
| infrastructure-07 | Ubuntu | 37 clases explícitas | 401 | PASS |
| infrastructure-08 | Ubuntu | 37 clases explícitas | 384 | PASS |
| ride-golden | Windows | RideGoldenFileTests completo | 6 | PASS |

Descubrimiento de referencia (Release local de `4b4e620f5`, mismo código de pruebas que `161128d3f`,
sin ejecutar pruebas): **API 2213 casos / 134 clases** y **Infrastructure 2572 casos / 250 clases**
(incluidos los seis golden), sin solapamiento. Ejecución en CI #1303: **2265 PASS en API**, cero
fallidas u omitidas; los casos adicionales provienen de teorías expandidas durante la ejecución.
Los conteos por grupo Infrastructure y de los proyectos sin filtro constan en los artefactos de
CI #1303. Las cantidades son una observación, no una allowlist: nuevos métodos de clases existentes
se incluyen automáticamente; clases nuevas de API o Infrastructure requieren asignación explícita.

Los grupos API se equilibraron por coste observado en CI #1302 (instalaciones de ERP por caso o por
fixture y duraciones entre resultados), no por número de casos; `OpenApiContractTests` y
`PurchaseReturnEndToEndTests` quedan en grupos distintos. Infrastructure conserva
`maxParallelThreads: 2` / `conservative`; API usa la configuración por defecto de xUnit. No se usa
`Category=PostgreSql`: los traits no cubren todas las clases con contenedores. PostgreSQL/Redis de
integración siguen siendo recursos efímeros de Testcontainers; no se suministran conexiones de
desarrollo o producción.

Duración de los grupos API en CI #1303: api-01 9 min 07 s, api-02 6 min 14 s, api-03 6 min 46 s,
api-04 5 min 09 s. Es una observación de esa ejecución, no una garantía de rendimiento futuro.

## Cobertura verificable

[`backend_tests.py`](../../tools/ci/backend_tests.py), sin paquetes Python externos:

1. Comprueba que todos los proyectos `.Tests` de `ERP.slnx` figuren en el manifiesto; API e
   Infrastructure se reparten por clases con un único grupo por clase y el resto se ejecuta sin filtro
   una sola vez. Solo los seis golden se asignan a Windows.
2. Precarga las imágenes de los builders de Testcontainers del proyecto y la de Ryuk de su versión
   (`testcontainers/ryuk:0.9.0` para 4.3.0; Ryuk activo): 5 intentos de 120 s como máximo y 300 s en
   total. Agotarlos falla el job como error externo antes de ejecutar pruebas.
3. Restaura y compila únicamente el proyecto del job en Release.
4. Descubre todas las pruebas del ensamblado sin ejecutarlas. API e Infrastructure fallan ante clases
   sin asignar u obsoletas; Infrastructure, además, ante un número de golden distinto de seis.
5. Contrasta el filtro real de VSTest con el inventario esperado del grupo antes de ejecutarlo.
6. Ejecuta el grupo; solo los grupos API añaden `--blame-hang` con 5 minutos por prueba.
7. Contrasta los métodos/casos del TRX con el descubrimiento; teorías expandidas durante ejecución
   pueden añadir casos, pero ningún caso descubierto puede desaparecer. Resultados vacíos,
   ausentes, fallidos, omitidos o incompletos fallan el reporte. Un fallo de test conserva su exit code.

Los golden existentes se conservan byte a byte. Diagnóstico CI #972: Windows 6/6 PASS y Linux 6/6
FAIL con el mismo ensamblado; las diferencias son de métricas de fuentes/posiciones de glifos del
render nativo, reproducibles por plataforma, no de fechas normalizadas ni texto documental.

## CI #978 — BUG REAL (2026-10-21)

Reproducido el inventario con nueve clases SriCatalogs sin asignar y ninguna obsoleta.
Asignadas en el manifiesto existente a los grupos 01–06; 07–08 conservan su carga.
La clase `SriIceTable18CatalogTests` aporta 40 casos y permanece indivisible en 03.
Validación focal: 17/17 pruebas del distribuidor y descubrimiento/filtros de los ocho
grupos Infrastructure, sin ejecutar pruebas funcionales; `unassigned=[]`, `obsolete=[]`.

## Evidencia por job

El artefacto `backend-<grupo>` (14 días) contiene `tests.trx`, `inventory.json`, logs de
restore/build/discovery/test, `timings.json` y `summary.md`; en API, también el volcado de
`--blame-hang` si una prueba se bloquea. El resumen de Actions publica tiempos de pared por etapa,
outcomes y las 20 pruebas más lentas según TRX. Se intenta publicar incluso si el job falla; una
cancelación puede dejar solo logs parciales y nunca representa PASS.

Los tiempos por prueba del adaptador no sustituyen el tiempo de pared de fixtures, Docker y build.
Contexto anterior: [705 pruebas Testcontainers en 55 min 56 s](../evidence/testing/testcontainers-full-regression-stability.md).

## Publicación única tras los gates

`build-and-deploy.yml` es exclusivamente reutilizable. `ci.yml` lo llama después de backend,
frontend y seguridad (arquitectura ya es dependencia); conserva las ramas de publicación
main/develop y PR hacia main. También puede alcanzarse con el dispatch manual de CI.
Publica la API sin volver a ejecutar pruebas. El contrato de plan, gate final, perfiles
selectivos y autorización manual de publicación se mantiene únicamente
en [Enforcement — Plan de CI](../architecture/enforcement.md#plan-de-ci-y-activación-selectiva).
La llamada exige validación completa del mismo SHA; documentación o frontend ordinario
no generan un artefacto API. Azure sigue condicionado a push en main y
`AZURE_WEBAPP_NAME`; se pasa únicamente el secret de publicación existente.
Los controles de arquitectura/seguridad permanecen en sus workflows; el guard Platform continúa
en arquitectura y frontend, sin la tercera repetición del antiguo backend monolítico.

## Validación local

```powershell
python -m unittest discover -s tools/ci -p test_backend_tests.py -v
python tools/ci/backend_tests.py --matrix
# Descubrimiento únicamente, con un ensamblado Release ya compilado:
python tools/ci/backend_tests.py --group api-01 --no-build --verify-only
python tools/ci/backend_tests.py --group infrastructure-01 --no-build --verify-only
# Precarga de imágenes de un grupo (requiere Docker):
python tools/ci/backend_tests.py --group api-01 --pull-images
# Ejecución focal Windows, sin reconstruir:
python tools/ci/backend_tests.py --group ride-golden --configuration Debug --no-build
python tools/ci/backend_tests.py --group ride-golden --report
```

Validado localmente para `161128d3f`: 39/39 pruebas del ejecutor (CPython 3.14 y 3.12);
descubrimiento real y filtros de los cuatro grupos API y de los nueve grupos Infrastructure
(incluido `ride-golden`); sintaxis YAML de los workflows con PyYAML y `git diff --check`. No se
ejecutó la suite completa localmente; la ejecución de los 16 grupos consta en CI #1303.
