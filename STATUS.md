# Estado vigente — ERP ZH V1

ZH-LABEL-ENGINE-01: L1, L2-A, L2-B y L3-A técnicamente CLOSED, según confirmación del propietario en LABELS-L3-B. L2: `aef95f3ae`, CI #1338 SUCCESS ([run 50049868721](https://github.com/szhinin89/erp-saas/actions/runs/50049868721)). Cierre L3-A: `5842e0f9e`, CI #1340 SUCCESS ([run 50119090767](https://github.com/szhinin89/erp-saas/actions/runs/50119090767)), 24 jobs aprobados. L3-B y L3-C.1 (proveedor comercial Central/Ítems) técnicamente CLOSED: `c539adc211`, CI #1343 SUCCESS; [contrato L3-B](docs/architecture/label-engine.md#implementación-local-l3-b) y [L3-C.1](docs/architecture/label-engine.md#implementación-local-l3-c1). L3-C.2-A (API operativa prepare/generate PDF, Central/Ítems) técnicamente CLOSED: `9e0246d0a`, CI #1344 SUCCESS: [contrato](docs/architecture/label-engine.md#implementación-local-l3-c2-a) y [pruebas](docs/testing/backend-tests.md#labels-l3-c2-a--api-operativa). L3-C.2-B (pantalla operativa central `/labels/print`, `labels.generate`) publicada en `d3f559a0b`, pendiente de confirmación CI: [contrato](docs/architecture/label-engine.md#implementación-local-l3-c2-b). L3-C.3 (integración desde Ítems: acción en el listado, contexto Items por fachada de navegación, sin cambios backend) implementada localmente, pendiente de publicación; LabelPrintPage 20 e ItemsPage 18, TypeScript, ESLint, fronteras frontend y diff --check PASS: [contrato](docs/architecture/label-engine.md#implementación-local-l3-c3). LABELS-UX-01 (reorganización UX frontend de administración, diseñador, formatos, predeterminados y generación; sin cambios backend) implementada localmente: pruebas Labels, TypeScript, ESLint, guardrails frontend y verificación visual 1440/390 px PASS; aceptación UX pendiente de revisión manual del propietario: [contrato](docs/architecture/label-engine.md#experiencia-de-usuario-labels-ux-01). LABELS-UX-02 (diseño asistido del código de barras: mínimo real del motor, verificación `designer/barcode-check`, ajuste al mínimo, muestras EAN13/EAN8 y Code128 con código de ejemplo editable y resolución explicada) implementada localmente; pruebas Labels backend/frontend, OpenAPI, guardrails y 48 escenarios del motor real sin discrepancias PASS; pendiente de revisión independiente y de prueba integral del diseñador con sesión real: [contrato](docs/architecture/label-engine.md#experiencia-de-usuario-labels-ux-02). LABELS-UI-01-A (administración: tamaños publicado/borrador en el DTO administrativo por consulta en lote, consulta de versiones publicadas en solo lectura, formatos por grupos con espacio por etiqueta y plantillas compatibles/incompatibles, predeterminados con compatibilidad previa, exceso por eje y contextos reservados, errores dentro del modal) implementada localmente; LabelsHttpTests y contratos OpenAPI 162, Application Labels 64, Vitest Labels 144, TypeScript, ESLint, `architecture:check`, guardrails oficiales y verificación visual 1440/390 px PASS; aceptación funcional pendiente: [contrato](docs/architecture/label-engine.md#administración-de-etiquetas-labels-ui-01-a). Diseñador único de plantillas (Nuevo/Ver en el mismo diseñador editable; Guardar valida y publica en una transacción, POST/PUT `templates`; `changes` solo Activate/Deactivate; borradores previos recuperables o reemplazables con confirmación; historial en solo lectura y «Usar como base»; incompatibilidad del ejemplo diferenciada de los errores de la definición) implementado localmente; predeterminado opcional por contexto (POST `defaults/{context}/clear` con baja lógica `is_active` en la baseline única, reasignación como alta, «Sin configuración predeterminada» y selección manual en `/labels/print`) implementado localmente: `LabelsHttpTests` + OpenAPI 29, `LabelsPostgreSqlTests` 7, baseline vs modelo, `LabelDefaultsTests` 5, Vitest Labels afectados 79, TypeScript, ESLint, build, `architecture:check` y guardrails PASS: [contrato](docs/architecture/label-engine.md#predeterminado-opcional-labels-ui-01-a); Labels backend (Domain 21, Application 64, Infrastructure 121, API/OpenAPI 28), Vitest Labels 151, `e2e/labels-ux.spec.ts` 8, TypeScript, ESLint, build, `architecture:check` y guardrails oficiales PASS; aceptación funcional pendiente: [contrato](docs/architecture/label-engine.md#diseñador-único-de-plantillas-labels-ui-01-a). LABELS-UI-01 (presentación uniforme de los tres listados y ayuda general DS-HELP-01 en pestañas, diseñador, modales e impresión; solo frontend) implementada localmente: Vitest Labels 158, `e2e/labels-ux.spec.ts` 8 (1440/390 px), TypeScript, ESLint, build, `architecture:check` y guardrails PASS; chunk inicial 649.7 KB de 650 KB; aceptación del propietario pendiente: [contrato](docs/architecture/label-engine.md#presentación-y-ayuda-general-labels-ui-01). Integración desde Compras/Inventario, L4 y L5 no iniciados. Sin aceptación física ni autorización de producción.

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
| Platform | F0 aprobado; F1–F5 publicados (F5 en `18383da5e`, CI #1313 SUCCESS; auditoría independiente y aceptación pendientes); F6-A publicada, pruebas locales 4/4 y CI #1320 SUCCESS; F6-B pendiente de Platform operativo; integración real con Platform no cerrada |

**Cómo leer este documento.** Cada ficha resume el estado vigente y remite a su SSOT; las reglas funcionales
solo están en las SSOT. La [evidencia de aceptación V1](#evidencia-de-aceptación-v1) conserva los registros
que acreditan la matriz 75/75. Los resultados citados acreditan su alcance y fecha; no son nuevas ejecuciones
sobre este árbol. El registro cronológico completo anterior a esta consolidación (relatos de implementación,
correcciones intermedias y CI superados) se conserva sin cambios en `git show e9077708a:STATUS.md`, y las
evidencias detalladas en `docs/evidence/`.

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

Publicación posterior acreditada: ZH-NAV-COMMERCIAL-TERMS-01, ZH-CREDIT-TERM-REMOVAL-01 (fases 1 y 2) y
ZH-SALES-ORDER-UI-01 en `85487c975`, `058386cc4`, `3e8ae4916` y `2a4a190a2`; **CI #1299 SUCCESS**
(run 48670216263, 2026-12-10), sin despliegue. Ninguna de esas entregas amplía V1.

<a id="cierre-documental-conjunto-2026-12-09"></a>

### Cierre documental conjunto (2026-12-09)

- **RIDE-V1-RECONCILIATION-01: CLOSED técnico y funcional** del alcance aprobado. Implementación
  `73888a57296a7a8842ae919a6b6bfe99160433cb`; correcciones `0b7a7247d`, `5636dee45` y `641df8f15`;
  [CI #1287 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/48389927664); gate del propietario
  29/29 PASS y aprobación visual. **COR-02 tributario sigue siendo requisito obligatorio previo al GO**.
  [Evidencia](docs/evidence/RIDE-V1-RECONCILIATION-01.md#cierre-del-alcance-aprobado).
- **SALES-RETURN-CONSUMER-FINAL-NC-01:** F1 de prevención **CLOSED** (CI #1267), implementada mediante
  `SalesReturnInvoiceEligibility`, compartida por creación, modificación y autorización ([SSOT Ventas](docs/functional/sales.md)). La implementación general
  de **F2 permanece FUTURE / DIFERIDA** por decisión del propietario, sin necesidad operativa demostrada ni autorización
  de desarrollo. Permanece **obligatorio antes de producción** definir el procedimiento de regularización de
  devoluciones con efectos económicos ejecutados y rechazo fiscal definitivo. La condición obligatoria se
  conserva hasta autorización expresa del propietario para reclasificarla.
- **Incidencia histórica de Pruebas NC-003, preservada íntegra (no es incidencia de producción):** `DEV-1cef7f35e2`, NC `001-001-000000003`, 6.70 USD,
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
| Procedimiento ante devoluciones con efectos económicos ejecutados y rechazo fiscal definitivo (SALES-RETURN-CONSUMER-FINAL-NC-01) | Tributario | [Ventas](#ventas-caja-y-devoluciones) |
| COR-02: criterio tributario de las salidas excepcionales sin plazo/unidadTiempo | Tributario | [SRI](#facturación-electrónica-sri-ride-y-retenciones) |
| Confirmación tributaria definitiva de D3 (ADR-053) y supuestos profesionales de ADR-054 §3 | Tributario / contable | [Ventas](#ventas-caja-y-devoluciones), [Compras](#compras) |
| Pendientes SRI externos: resoluciones reales del piloto, variantes R21/R22/R23, obligaciones administrativas | Tributario | [SRI](#facturación-electrónica-sri-ride-y-retenciones) |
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
- **Logs de autenticación anteriores a AUTH sensitive logging:** pueden contener `successorHash` de la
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

**Gobierno de errores (GOV-002, CLOSED 2026-10-27):** cierre documental del contrato central; dos deudas no
bloqueantes (códigos de módulo sin catalogar y formateador frontend alternativo) en
[error-handling.md](docs/integration/error-handling.md#deudas-conocidas-y-límite-del-cierre). No certifica
cumplimiento exhaustivo de todos los módulos.

<a id="identidad-seguridad-y-sesión"></a>

### Identidad, seguridad y sesión

- **Estado:** CLOSED: login/JWT/refresh, SEC-03 a SEC-06, SEC-A01 (implementación), SEC-SUSP-01/02b,
  IAM-V1-F1 y F3, AUTH-INTERCEPTOR-FIX-01, SECURITY-PRECISION-POLICY-01 (gate de protección). IAM-V1-F2
  implementado (CI #1144 SUCCESS), pendiente solo de la aceptación del propietario.
- **Fuente:** [Seguridad](docs/security/security.md); administración real por `perm:`.
- **Aceptación:** capacidades Security-01/02 y Session-01/02/03 aprobadas
  ([evidencia](#evidencia-de-aceptación-v1)); SEC-06 en `bbaa708cd`, CI #1011; SEC-A01 con CI #1071 y #1072;
  IAM-V1-F3 con CI #1146 y aceptación del 2026-11-11; SEC-SUSP con CI #1183/#1184.
- **Limitaciones:** las de [riesgos vigentes](#riesgos-y-limitaciones-vigentes); `E2ESeedService` no siembra
  perfiles iniciales; una empresa por defecto parcial ya existente en algún entorno no se repara
  automáticamente (COMPANY-DEFAULT-PROVISIONING-ATOMICITY-01); la recuperación de ventas de una empresa
  suspendida sigue create-only y una pausa mayor a 90 días expone pendientes al error SRI 65.
- **Pendientes:** aceptación de IAM-V1-F2 ([cola §A](docs/agent/work-queue.md#a-aceptaciones-y-validaciones-funcionales)).
- **Producción:** verificaciones de SEC-A01 en el servidor productivo (IP real tras el proxy y proxies
  confiables, Redis e instancias, `t_bcrypt` en el hardware real, concurrencia/cola/límites, bloqueo temporal
  dirigido K3, HTTPS/`X-Forwarded-Proto` y mensajes 429/503); Redis de autorización conforme a SEC-06; revisión
  de logs de autenticación anteriores.

<a id="empresas-configuración-navegación-e-interfaz"></a>

### Empresas, configuración, navegación e interfaz

- **Estado:** CLOSED/aceptado: perfil, branding y fiscal de empresa; configuración organizacional;
  administración empresarial única (COMPANY-ADMIN-CONSOLIDATION-01); sucursales y bodegas; navegación por
  permisos e idioma es/en; Design System consolidado (UIUX-DS-CONSOLIDATION-V1); ajustes de cabecera,
  navegación y condiciones de pago publicados con CI #1299.
- **Fuente:** [Frontend](docs/frontend/frontend.md), [Arquitectura](docs/architecture/architecture.md),
  [preparación de empresa](docs/architecture/company-readiness.md), [precisión](docs/architecture/data-standards.md).
- **Aceptación:** Companies-01, Configuration-01 y Navigation-01/02/03 aprobadas
  ([evidencia](#evidencia-de-aceptación-v1)).
- **Limitaciones:** UIUX-PRICELISTS-TABS-OVERFLOW y UIUX-PERMISSIONS-HEADER-390 registradas sin corregir,
  pendientes de decisión del propietario; hallazgo `LEGACY_REDIRECT_PREFIXES` de NAV-COVERAGE sin corregir;
  los `<Navigate>` existentes no conservan query/hash; excepciones vigentes del DS (controles nativos de Ítems
  y Compras, pestañas de `ConfigTabsLayout` y Kardex, [ADR-047](docs/decisions/ADR-047-historical-tsx-size-debt.md));
  accesibilidad con tecnología asistiva no validada.
- **DS-HELP-01:** estándar de ayuda general (`helpKey` en `ErpPageTemplate`/`PageShell`/`ZHScreenHeading`/`ZHModal`,
  carga diferida, Escape y foco dentro de modales) publicado en `f1bb83897`; Vitest de ayuda/encabezados/modal y
  consumidores afectados, TypeScript, ESLint, build, `architecture:check` y guardrails PASS; primer
  consumidor: Etiquetas (LABELS-UI-01, local), con chunk inicial de 649.7 KB de 650 KB; migración de otros módulos no
  iniciada; pendiente de revisión del propietario: [contrato](docs/frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01).
- **Pendientes:** ninguno funcional; UIUX-GLOBAL-ARCHITECTURE-02 bloques 4–5 en
  [ROADMAP](docs/roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1).

<a id="terceros-y-empleados"></a>

### Terceros (clientes y proveedores) y Empleados

- **Estado:** BP-CONSOLIDATION-01 CLOSED (2026-11-15) y aceptado (2026-11-26); BP-NAV-GUARD-01 CLOSED con
  limitaciones aceptadas (`9761470e8`, CI #1202). Empleados V1 **CLOSED** (EMP-E1 a EMP-E7, CI #1244 SUCCESS,
  2026-11-26).
- **Fuente:** [Clientes y proveedores](docs/functional/business-partners.md), [Seguridad](docs/security/security.md), [Empleados](docs/functional/employees.md),
  [ADR-050](docs/decisions/ADR-050-employees-v1-architecture.md).
- **Aceptación:** Employees-01 a 05 aprobadas ([evidencia](#evidencia-de-aceptación-v1)); aceptación visual y
  funcional del propietario de Empleados (2026-11-25).
- **Limitaciones:** BP-NAV-GUARD-01: «Salir» del overlay de inactividad, shell AdminCore y fin automático de
  sesión con confirmación abierta. Empleados: la búsqueda de socios no informa el rol Employee; responsive
  (T-14) sin prueba automatizada; `Down` de la baseline sin verificar; la baja con asignaciones futuras se
  bloquea, sin procedimiento de regularización. F-51 (desactivar tercero con documentos en curso) es KEEP por
  decisión del propietario.
- **Pendientes:** BP-CONSOLIDATION-01-DEBT (deuda no bloqueante); procedimiento de regularización de
  asignaciones futuras de Empleados (decisión del propietario); integración con Spa no autorizada.

<a id="ítems-y-precios"></a>

### Ítems y precios

- **Estado:** Ítems FROZEN; Pricing Engine v2 CLOSED; A1 y FUNC-ITEM-IMAGE-REACTIVATION-01 aceptados.
- **Fuente:** [Ítems](docs/functional/items.md), [infraestructura congelada](docs/architecture/frozen-infrastructure.md).
- **Aceptación:** Items-01 ([evidencia](#cierres-acreditados-y-límites)); E2E visual Product/Service
  Chromium 48/48 ([evidencia](docs/evidence/items-e2e-visual-01/README.md)).
- **Limitaciones y pendientes:** ITEMS-LOOKUP-PICKER-FOCUS-RACE-01 (PENDING; requiere reapertura expresa de
  Ítems); ICE específico sin base física por producto (D2 de ADR-053).

<a id="inventario"></a>

### Inventario

- **Estado:** Inventario V1 CLOSED (B1–B4; Kardex canónico, promedio ponderado, ajustes y transferencias);
  PURCHASES-INVENTORY-POSTING-GUARD-01 CLOSED (CI #1270).
- **Fuente:** [Inventario](docs/functional/inventory.md).
- **Aceptación:** Inventory-01 a 04 ([evidencia](#evidencia-de-aceptación-v1)); CI de referencia
  [#999–#1002](#inventario-v1--evidencia-ci-de-referencia).
- **Limitaciones:** H-3 sin listado ni detalle de transferencias; validación visual del buscador de documento
  del Kardex no acreditada con datos reales.

<a id="compras"></a>

### Compras

- **Estado:** Compras V1 **CLOSED** (2026-11-03); rediseño de Nueva compra aceptado (2026-11-26);
  PURCHASES-EXPENSES-SCOPE-V1-01 CLOSED documental y PURCHASES-DISTRIBUTED-TRANSPORT-PREVIEW-01 CLOSED técnico
  (2026-12-09); ADR-054 publicado (OV-04 PASS); ICE-CAPITALIZADO-TRAZABILIDAD-01 CLOSED técnico (CI #1278).
- **Fuente:** [Compras](docs/functional/purchases.md), [ADR-054](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md),
  [matriz QA](docs/evidence/closeouts/purchases-expenses-payables-closeout.md).
- **Aceptación:** Purchases-01 a 05 ([evidencia](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03));
  recepción con documentos SRI auténticos y seguridad de recepción CLOSED (2026-11-08).
- **Limitaciones:** compras locales de mercaderías por comercializadores; supuestos especiales de ADR-054 §3
  fuera del alcance; al cambiar de idioma, los mensajes de validación visibles de Nueva compra conservan el
  idioma anterior hasta revalidar; ICE-CAPITALIZADO sin validación visual manual.
- **Pendientes:** preview backend del transporte distribuido (DEBT no bloqueante);
  aceptación ampliada de ProductPicker (63 archivos); PURCHASES-SERVICE-LINES-POSTING-DEBT es FUTURE en
  [ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core).
- **Producción:** marco contable por empresa, tratamiento del ICE para fabricantes e importadores y base de
  retención de renta respecto del ICE (confirmación tributaria vigente y profesional pendiente, ADR-054 §3).
  La [revisión estática de ADR-054 §7](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#7-evidencia-de-revisión-estática-posterior-a-bf9155e4f)
  acredita fórmulas que excluyen el ICE discriminado, sin defecto funcional demostrado; esa verificación ya no está pendiente;
  costo inventariable e impuestos no recuperables permanecen CLOSED dentro del alcance aprobado.
  Detalle residual en la [cola §C](docs/agent/work-queue.md#c-requisitos-previos-a-producción-producción-no-go);
  revisión de perfiles productivos con `purchases.view`.

<a id="purchases-expenses-scope-v1-01--closed-documental-2026-12-09"></a>

**PURCHASES-EXPENSES-SCOPE-V1-01 (CLOSED documental, 2026-12-09):** PURCHASES-SERVICE-LINES-POSTING-DEBT queda
**FUTURE**, fuera del alcance operativo V1, no implementada ni autorizada; la diferencia semántica del preview
backend del transporte distribuido queda como **DEBT independiente no bloqueante**. La prevención del descuadre
Inventario/Kardex permanece CLOSED. Se mantienen íntegros los requisitos de D3 y ADR-054 §3.
[Decisión](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).

<a id="gastos"></a>

### Gastos

- **Estado:** CLOSED para el alcance Compras/Gastos/CxP/Pagos (2026-09-12) y ampliaciones publicadas:
  EXPENSE-SUPPLIER-SUBCATEGORIES-01 CLOSED (2026-11-26), EXPENSE-UI-02 aceptado, EXPENSE-BACKEND-01 y
  EXPENSE-UX-01 publicados, EXPENSE-CATEGORIES-UX-01 CLOSED.
- **Fuente:** [Gastos](docs/functional/expenses.md).
- **Aceptación:** Expenses-01/02 ([evidencia](#cierres-acreditados-y-límites)).
- **Limitaciones:** subcategorías sin E2E ni validación con API real; aprobación documental inexistente (ver
  [riesgos](#riesgos-y-limitaciones-vigentes)).

<a id="ventas-caja-y-devoluciones"></a>

### Ventas, caja y devoluciones

- **Estado:** Ventas V1 aprobadas (R3, A3–A9); SALES-PAYMENT-CONDITION-01 y su CI-FIX CLOSED (CI #1270);
  SALES-RETURN-REFUND-DEFAULT-01 CLOSED (CI #1273); SALES-COST-SNAPSHOT-CLARITY-01 CLOSED (CI #1275);
  SALES-OPERATIONAL-PRECISION-01 CLOSED (CI #1260); devoluciones F1 CLOSED (CI #1267); ADR-053 **ACCEPTED —
  CIERRE TÉCNICO CONDICIONADO** (2026-12-07; código en `f18069277` y `892da328d`).
- **Fuente:** [Backend / Ventas](docs/architecture/backend.md), [CxC](docs/functional/receivables.md),
  [ADR-053](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md).
- **Aceptación:** Sales-04/05/06 y Caja-01/02/03 ([R3](#r3--caja-y-ventas-de-contado--closed-2026-10-28));
  validación operativa OV-04 a OV-12 en `erp_zh_dev` con conciliación integral PASS
  ([OV-10/OV-11](#adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07)).
- **Limitaciones:** D1 — riesgo residual aceptado del extremo de 80 líneas sin emisión; D2 — ICE específico
  excluido del alcance operativo; retransmisión corregida de históricos rechazados y NC que liquide descuento
  histórico de 6 decimales; facturas de Pedidos con condición de crédito congelada; el reembolso por defecto
  no tiene prueba manual en el ERP.
- **Pendientes:** CI remoto de `892da328d` sin ejecución; D2 como pendiente funcional sujeto a autorización;
  RECEIVABLES-MULTI-COLLECTION-01 (mejora); F2 de devoluciones diferida en
  [ROADMAP](docs/roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core).
- **Producción:** únicamente confirmación tributaria de D3 sobre importes declarados cuando el total declarado
  difiere del redondeo directo del total matemático exacto. Motor fiscal, precisión, conversiones, liquidación
  y consistencia financiera permanecen CLOSED técnicamente, sin nueva auditoría ni modificación del motor;
  procedimiento residual de devoluciones según la [cola §C](docs/agent/work-queue.md#c-requisitos-previos-a-producción-producción-no-go).

<a id="adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07"></a>

**ADR-053 — OV-10 y OV-11 (2026-12-07):** dos NC 04 autorizadas por el SRI de Pruebas, con XML almacenados,
verificadas en solo lectura sobre `erp_zh_dev`; conciliación integral PASS (26 asientos Posted, 0
obligaciones Pending/Failed). La cabecera `sales_receivables.status` de la CxC 012 permanecía «pending»
con saldo 0.49 en cuotas 0.25 + 0.24. El extracto conciliado en el ERP no acredita disponibilidad bancaria real.

<a id="pedidos-de-venta"></a>

### Pedidos de venta

- **Estado:** PEDIDOS-VENTA-V1 versión actual (F1 + F1-B) **CLOSED** (CI #1257 y #1259 SUCCESS); ZH-SALES-ORDER-UI-01
  publicado con CI #1299.
- **Fuente:** [Pedidos](docs/functional/sales-orders.md), [ADR-049](docs/decisions/ADR-049-sales-order-v1-architecture.md).
- **Limitaciones:** facturación completa (sin parcial); facturar exige turno de caja abierto; sin reservas,
  preparación ni entregas; condición de crédito congelada no se normaliza a Contado.
- **Pendientes:** siguiente versión en [ROADMAP](docs/roadmap.md), sin autorización.

<a id="facturación-electrónica-sri-ride-y-retenciones"></a>
<a id="zh-sri-documentation-reconciliation-01--estado-vigente-de-facturación-electrónica-sri"></a>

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
  ([V1-FUNCTIONAL-CLOSE-01](#v1-functional-close-01--cierre-funcional-aprobado-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04)).
  ElectronicDocuments-04 a 07 aprobadas ([evidencia](#evidencia-de-aceptación-v1)); la retransmisión
  corregida se aprobó con SRI simulado y el reenvío corregido real es evidencia futura oportunista, no
  requisito V1.
- **Limitaciones:** Caso #32 y R16 ([riesgos](#riesgos-y-limitaciones-vigentes)); salud técnica SRI por
  proceso (reinicio o varias instancias → vistas independientes) y ConsultaComprobante no observada; R11
  `Signed` sin evidencia de recepción; hosts no oficiales bajo responsabilidad de configuración.
- **Pendientes:** incidencias sin causa confirmada: facturas 010–013 del 01/11 con error del SRI en Recepción
  de Pruebas.
- **Producción:** COR-02 limitado a las salidas excepcionales de [Backend — RIDE](docs/architecture/backend.md#ride);
  RIDE, XML y proyección ordinaria de plazos permanecen CLOSED técnicamente. La revisión estática acredita que
  Create/Update generan o mantienen cronogramas para saldos pendientes y Authorize conserva las cuotas persistidas;
  existe fallback para ausencia de cronograma. Solo quedan pendientes la delimitación de excepciones alcanzables
  y su confirmación tributaria, sin calificarlas todas como históricas; resoluciones reales del piloto; variantes R21/R22/R23 (salidas con
  `contribuyenteEspecial`, `agenteRetencion` y «Gran Contribuyente» sin aceptación real); obligaciones
  administrativas y tributarias del [cierre SRI §5](docs/sri/sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked).

<a id="finanzas"></a>

### Finanzas: cuentas por cobrar, cobros, cuentas por pagar, pagos y anticipos

- **Estado:** CxC y cobros CLOSED (2026-10-27); anulación documental de cobros CLOSED (Caso #20);
  OV-OBS-11-CXC CLOSED (CI #1272); CxP y pagos CLOSED para su alcance; anticipos de proveedores aprobados;
  **Anticipos de clientes V1 CLOSED** (CA-F1 a CA-F6, 2026-11-27).
- **Fuente:** [CxC](docs/functional/receivables.md), [Anticipos](docs/functional/customer-advances.md),
  [ADR-052](docs/decisions/ADR-052-customer-advances-v1-architecture.md), [ADR-035](docs/decisions/ADR-035-supplier-payment-unapplied-advance.md),
  [matriz QA CxC](docs/evidence/closeouts/receivables-collections-closeout.md).
- **Aceptación:** Finance-01 a 06 ([evidencia](#evidencia-de-aceptación-v1)); Anticipos de clientes con
  CA-F1 en `1b37c5d72` (CI #1249), CA-F3 con CI #1252 y cierre con CI #1255; prueba operativa del propietario
  del ciclo bancario (2026-11-27).
- **Limitaciones:** tras `ApplyReturnCredit` + `RebuildInstallments`, una reversa posterior reduce `PaidAmount`
  sin devolver saldo a las cuotas (existente, no reproducida); una aplicación de anticipo sobre una CxC así
  desalineada no puede revertirse; las cuentas y reglas de empresas reales no se inspeccionaron; bases que
  aplicaron la baseline antes de CA-F1 pueden carecer de las tablas de anticipos; el formulario de cobro admite
  una sola factura; la devolución de cobros ordinarios sigue fuera.
- **Pendientes:** RECEIVABLES-MULTI-COLLECTION-01 (mejora sin autorización).

<a id="contabilidad"></a>

### Contabilidad

- **Estado:** CLOSED: R4, plan de cuentas (integridad y UX), reglas, asientos, reportes profesionales, cierre
  anual, ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 (`31afd5fb4`, CI #1289, gate 156/156) y
  ACCOUNTING-POSTING-RULE-LOCK-01 (`b21ff672e`, CI #1290, gate 126/126), ambos 2026-12-09.
- **Fuente:** [Accounting](docs/functional/accounting.md).
- **Aceptación:** Accounting-01 a 08 ([evidencia](#evidencia-de-aceptación-v1)).
- **Limitaciones:** los backfills de caja y gastos no comparten el lock del plan de cuentas; el origen
  documental del asiento de saldos a favor sigue sin resolver.
- **Producción:** validar la exclusión de los backfills contables de caja y gastos frente a otra instancia
  operativa.

<a id="carga-inicial"></a>

### Carga inicial

- **Estado:** CLOSED (R1); InitialLoad-01 a 07 aprobadas.
- **Fuente:** [Carga inicial](docs/functional/initial-load.md).
- **Aceptación:** [R1](#r1--arranque-carga-inicial-apertura-contable-y-usuario-limitado--closed-2026-10-28) y
  [V1-CONFIGURATION-INITIALLOAD-01](#v1-configuration-initialload-01--capacidades-aprobadas-commit-98f7eae11-cubierto-por-ci-1094-success-2026-11-04).
- **Limitaciones:** el cierre irreversible de la carga y la liquidación total de saldos iniciales no se
  ejecutaron en la aceptación.

<a id="dashboard-documentación-api-y-ci"></a>

### Dashboard, documentación API y CI

- **Estado:** Dashboard-01 aprobado; API-DOC-V1 publicado (CI #1176/#1177), **no CLOSED**;
  CI-BACKEND-API-OPTIMIZATION-01 (`161128d3f`, CI #1303) y CI-SELECTIVE-OPTIMIZATION-02 (`4b4e620f5`, CI #1303 y
  #1304) CLOSED (2026-12-11).
- **Fuente:** [Enforcement](docs/architecture/enforcement.md), [Backend CI](docs/testing/backend-tests.md).
- **Pendientes:** hallazgos F-03, F-30, F-31, F-34, F-41 y F-49 pendientes de clasificación; deuda técnica de
  API-DOC (F-04 a F-44 listados como deuda) y API-DOC-F01-DATOS-HISTORICOS; CI-SELECTIVE-ARCHITECTURE-01 y la
  evidencia de los perfiles backend y mixto; incidencias sin causa confirmada: Redis #1171, `Test8_D` (`OriginFinalized`) e
  intermitencia contractual OpenAPI; falso positivo de seguridad de CI #1114 diagnosticado, no corregido.

<a id="ci-selective-optimization-02--activaciones-completas-innecesarias-del-ci--closed-2026-12-11"></a>

**CI-SELECTIVE-OPTIMIZATION-02 (CLOSED, 2026-12-11):** perfil documental ampliado validado con
[CI #1304](https://github.com/szhinin89/erp-saas/actions/runs/48899286202) sobre `bdabfa68e`. Todo cambio de
`architecture-grandfather.json` sigue en perfil completo: verificar su reducción exige modificar `ci.yml`
(`fetch-depth: 0` y nueva detección en `ci-gate`), sin autorización (CI-SELECTIVE-ARCHITECTURE-01).

<a id="integración-zh-platform"></a>

### Integración ZH Platform

ERP FIRST y Standalone independiente se mantienen; Platform no añade requisitos de producción V1.

| Fase | Estado | Fuente | Pendiente |
|---|---|---|---|
| F0 | CLOSED / APROBADO (2026-12-11); registro D01–D20 y contrato F0-D01–F0-D09 incorporados sin alterar su texto | [contrato F0](docs/platform/erp-platform-integration-architecture.md) | — |
| F1 | PUBLICADO (`11d00fe74`, `b5e1de94d`, `a06fe2e01`); catálogo funcional | [Contratos](docs/integration/contracts.md#catálogo-funcional--get-apiintegrationv1catalog-zh-platform-f1) | Limitación RBAC: nombres Contador/Facturador no expuestos, sin autorización de cambio |
| F2 | AUDITADO Y PUBLICADO (`3ea9c7945`); falla de matriz de CI #1308 corregida en F3 | [Seguridad](docs/security/security.md#identidad-técnica-de-integración-zh-platform-f2--implementado-pendiente-de-auditoría-y-ci) | Revocación por variables exige reiniciar instancias; límite por identidad distribuido solo con Redis |
| F3 | PUBLICADO / CERRADO TÉCNICAMENTE (`b80963745`, `37aabf580`, `6d097f57b`; CI #1311) | [ADR-055](docs/decisions/ADR-055-commercial-entitlements-local-enforcement.md) | Revocación entre instancias depende de Redis; `AppLayout.test.tsx` falla desde `3e19e593b` (ajeno a F3) |
| F4 (A y B) | PUBLICADO (`ac1394616`, CI #1312 SUCCESS) | [ADR-056](docs/decisions/ADR-056-commercial-quantitative-limits.md), [ADR-057](docs/decisions/ADR-057-automated-tenant-provisioning.md) | Auditoría independiente y aceptación no acreditadas; códigos comerciales no declarados en OpenAPI |
| F5-A, F5-B1, F5-B2 | PUBLICADAS (`18383da5e`, CI #1313 SUCCESS) | [ADR-058](docs/decisions/ADR-058-financial-integration-security-boundary.md), [Seguridad](docs/security/security.md#frontera-financiera-zh-platform-f5-a) | Auditoría independiente y aceptación del propietario no acreditadas; cierre de la caja dedicada (decisión operativa); comprobación normativa del momento de emisión en servicios recurrentes (requisito previo a producción) |
| F5-C | PUBLICADA (`18383da5e`, CI #1313 SUCCESS; sus pruebas API 12 y Application 5 forman parte de ese CI) | [Seguridad](docs/security/security.md#cobros-integrados-zh-platform-f5-c) | Auditoría independiente y aceptación no acreditadas; limitaciones vigentes: reversas, anticipos, retenciones, conciliación bancaria y cuentas autorizadas por cliente técnico fuera del contrato |
| F6-A | PUBLICADA en `40a7abd6dbc9a6109861d0d7c479343b55cb5800`; pruebas locales 4/4; [CI #1320 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/49446396516), verificado en GitHub; sin cambios de código productivo | `PlatformManagedSaasLifecycleHttpTests` (api-01), `PlatformFinanceStandaloneTransversalHttpTests` (api-03) | Auditoría y aceptación no acreditadas; medición de rendimiento pendiente |
| F6-B | PENDING de Platform operativo | [contrato F0](docs/platform/erp-platform-integration-architecture.md) | Validación cruzada con Platform real; no es requisito de producción del ERP Standalone |

Bases ya migradas no reciben `identity_users.kind`, las columnas `max_*` ni las tablas de F3 (misma baseline);
toda instalación limpia o SQL aditivo exige autorización expresa.

<a id="spa"></a>

### Spa V1.1

Planificación documental completa y [ADR-051](docs/decisions/ADR-051-spa-v1.1-architecture.md) ACCEPTED
(publicado en `8e04e3a6d`, CI #1227 SUCCESS). **No implementado; F0–F8 sin autorización.** Condiciones
COND-01..13, O-14, O-24/V-01 y validaciones técnicas, jurídicas y fiscales pendientes en su alcance
([cola §D](docs/agent/work-queue.md#d-ampliaciones-futuras-no-autorizadas)).

# Evidencia de aceptación V1

Registros que acreditan la matriz funcional 75/75. Cada uno conserva su alcance, fecha, aprobación y límites;
se conservan los encabezados y marcas históricas `[V1-APPROVED:*]`.
Detalle íntegro en `git show e9077708a:STATUS.md`.

## Cierres acreditados y límites

<a id="estado-de-entrega"></a>

| Ámbito | Estado previamente registrado |
|---|---|
| A1 Ítems | CLOSED, 43cce57a9 |
| A2 costo negativo | CLOSED, 64e1b21ca |
| B1/B2 Inventario | CLOSED; evidencia en los bloques precedentes |
| First Run | Cerrado; SSOT en first-run.md |
| QA-INVENTORY-INFRA-SUITES-01 | CLOSED, 509ac6d75; PostgreSQL 39/39 PASS |
| Compras/Gastos/CxP/Pagos, cierre 2026-09-12 | LISTO / CERRADO para ese alcance; [matriz QA](docs/evidence/closeouts/purchases-expenses-payables-closeout.md). No cierra ampliaciones posteriores ni Accounting global |
| CxC y cobros, cierre 2026-10-27 | **CLOSED** para el alcance de la sección precedente; [SSOT](docs/functional/receivables.md) y [matriz QA](docs/evidence/closeouts/receivables-collections-closeout.md) |
| Compras: distribución canónica de costos y precisión de prorrateo | CLOSED (2026-10-26), `29a69fcaa` y `617253d38`; `PurchaseCostDistribution` es la única autoridad ([SSOT](docs/functional/purchases.md)) |
| Unificación de NC de compra | CLOSED (2026-10-27), `51678b165`; [Compras §§6–7](docs/functional/purchases.md#6-nota-de-crédito-del-proveedor--entrada-única) |
| A3–A8 Ventas (borrador atómico, ICE/IRBPNR en devoluciones, barcode de presentación, guardas de bodega, concurrencia y retry de autorización) | CLOSED (2026-10-27); A5 gate independiente 10/10 PASS en PostgreSQL real; [Ventas](docs/functional/sales.md#búsqueda-por-barcode-de-presentación-a5) |
| A9 recovery comercial | **CLOSED (2026-10-27)**, solo alcance create-only de [Sales recovery](docs/architecture/backend.md#lotes-fairness-y-ownership) |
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
V1-FUNCTIONAL-CLOSE-01); H-2 y H-3 diferidos. [Evidencia](docs/evidence/r2-purchases-inventory-e2e-01/README.md).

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

## INVENTARIO V1 — B4: Cuadre monetario Compras/Kardex/Contabilidad — CLOSED (2026-10-26)

El importe de `TotalLineCost` se conserva entre Compras, Kardex y Contabilidad; la anulación revierte el
importe original y un histórico ambiguo se rechaza sin efectos parciales. Alcance: compras de Product
inventariable. Focales B4 6/6 PASS en CI #1001. Publicado en `8a2c3692d`.
[SSOT Inventario](docs/functional/inventory.md#4-valoración-promedio-ponderado).

<a id="inventario-v1--evidencia-ci-de-referencia"></a>

**Evidencia CI de referencia de Inventario V1:** CI #999 (`6c5c8c111`, segundo intento SUCCESS),
[CI #1000](https://github.com/szhinin89/erp-saas/actions/runs/40322826093) (`ba06799ac`),
[CI #1001](https://github.com/szhinin89/erp-saas/actions/runs/40327986902) (`fa7b2d842`; `infrastructure-01`
208/208 con las seis pruebas B4) y [CI #1002](https://github.com/szhinin89/erp-saas/actions/runs/40357020744)
(`fce60ea1d`). Resultados acumulativos del pipeline; no acreditan gates del propietario ni despliegue.

## Caso #20 — CLOSED integral por aprobación del propietario (2026-11-03)

**CASO-20-CLOSE:** el propietario aprueba expresamente el cierre integral de la anulación documental de
cobros, con 11 escenarios API/PostgreSQL PASS (permisos, aislamiento, concurrencia, período cerrado, destinos
bancario y de caja, históricos sin trazabilidad) y 3 PASS de contabilización, más la aceptación funcional
manual del 2026-11-03. Publicado en `ab8f4fb1b`, [CI #1076](https://github.com/szhinin89/erp-saas/actions/runs/41765246734)
SUCCESS. Límites: TestServer con JWT y contexto sintéticos; sin login real.

## Caso #32 — IMPLEMENTADO — V1 APROBADO (2026-11-04)

Recuperación y conciliación de respuestas inciertas del SRI. **ED-V1-CLOSE-04 — V1 aprobado por el
propietario `[V1-APPROVED:ElectronicDocuments-04]`**, con las decisiones D1 (sin reenvío ni cierre manual) y
D2 (retenciones anteriores a ADR-036 con evidencia sin consulta); D3 sin casos heredados en `erp_zh_dev`.
Evidencia: reconsulta real sin reenvío en `celcer` (SRI-INCIDENT-01), autorización HTTP 3/3 y PASS de
conciliación, auditoría y aislamiento. [Contrato](docs/architecture/backend.md#límites-y-finalización).

## SRI 2.34 R12 Fase B — corrección y retransmisión 01/04/07 — ACEPTADO V1 (2026-11-04)

Entrega técnica registrada READY FOR REVIEW el 2026-10-31: única salida de `Rejected` mediante comando
explícito del Monitor con permiso, motivo, idempotencia y evidencia versionada. **ED-V1-CLOSE-07 (2026-11-04)
— V1 aprobado por el propietario `[V1-APPROVED:ElectronicDocuments-07]`**, con SRI simulado: Application
71/71, PostgreSQL 15/15, HTTP 3/3. La simulación acredita solo corrección y retransmisión.

## SEGURIDAD — SEC-06: revocación de permisos con caché — CLOSED (2026-10-27)

Sello de versiones, invalidación en dos fases fail-closed y Redis de autorización `noeviction`, sin RDB/AOF y
primario sin réplicas. Gate independiente del propietario PASS; **SEC-06 CLOSED: commit `bbaa708cd`, CI #1011
SUCCESS.** Sin despliegue: el Redis productivo no fue verificado ([riesgos](#riesgos-y-limitaciones-vigentes)).

## SEC-A01 — límites de intentos de login — IMPLEMENTACIÓN V1 CLOSED / DESPLIEGUE: VERIFICACIONES PENDIENTES (2026-11-03)

Admisión previa al handler en `login` y `global-login` con reservas atómicas por cuenta e IP. CI #1071 y #1072
SUCCESS; identity guardrails PASS. Cierre de la implementación aprobado expresamente por el propietario.
Despliegue: PRODUCCIÓN NO-GO solo hasta completar las comprobaciones de configuración del servidor productivo
listadas en [Identidad](#identidad-seguridad-y-sesión).
[Contrato](docs/security/security.md#límites-de-intentos-de-login-sec-a01--implementación-v1-closed--verificaciones-de-despliegue-pendientes).

## DOC-CLEANUP-COMPRAS-01 — Compras V1 aprobado y CLOSED (2026-11-03)

Compras V1 aprobado y CLOSED por el propietario. Los registros anteriores de Compras conservan la evidencia de
su fecha y no representan trabajo funcional abierto. El cierre no cubre entregas posteriores, SRI ni
ampliaciones FUTURE; la deuda de Vitest de Compras (fallos deterministas en plazos XML y uno intermitente bajo
carga) no se corrigió ni se declara PASS.

## Contabilidad y Retenciones

Accounting: capacidades implementadas de continuidad 01–06, períodos 07, manuales 08, reglas/reportes 11,
ajustes 12A, caja 12C y cierre anual 12D documentadas en [Accounting](docs/functional/accounting.md).
Retenciones: emisión, XML/RIDE, transmisión y anulación asistida implementados en el alcance de
[Backend](docs/architecture/backend.md).

## V1-FUNCTIONAL-CLOSE-01 — cierre funcional aprobado; commit a84a0aeb9, cubierto por CI #1094 SUCCESS (2026-11-04)

**Retentions-02 APROBADA [V1-APPROVED:Retentions-02]** con evidencia real: retención 07 `001-001-000000001`,
compra origen `001-001-000006222`, SRI Pruebas, **AUTORIZADO** el 2026-11-04T13:56:35-05:00, XAdES descargado y
RIDE comprobados (RETENTION-AUTHORIZED-EVIDENCE-01). La aprobación funcional no sustituye los controles de
seguridad, despliegue y operación.

## Aprobaciones de capacidades V1 (2026-11-04 a 2026-11-26)

<a id="v1-configuration-initialload-01--capacidades-aprobadas-commit-98f7eae11-cubierto-por-ci-1094-success-2026-11-04"></a>

Bloques de origen: V1-INTERNAL-CLOSE-01, V1-INTERNAL-SOLUTIONS-01 (CI #1084), V1-EVIDENCE-CLOSE-01,
V1-LANG-FINANCE-ACCOUNTING-01 y V1-CONFIGURATION-INITIALLOAD-01 (`98f7eae11`, CI #1094), aceptados en el
alcance de la matriz V1; EMPLOYEES-V1 (CI #1244).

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
| Ficha laboral, BusinessPartner y catálogos laborales [V1-APPROVED:Employees-01] | EMP-E2 a E4 y E7; aceptación visual y funcional |
| Ciclo laboral, baja, reincorporación e historial [V1-APPROVED:Employees-02] | EMP-E5 y E7; PostgreSQL 29/29 |
| Asignaciones a sucursales y vigencia temporal [V1-APPROVED:Employees-03] | EMP-E5 y E7 |
| Vinculación de usuarios y protección IAM [V1-APPROVED:Employees-04] | EMP-E6 y E7; API de Empleados 100/100 |
| Directorio transversal y elegibilidad operativa [V1-APPROVED:Employees-05] | EMP-E6b; contrato interno sin interfaz ni verificación con API real |
