# Cola de actuaciones abiertas

Autoridad de entrega y gates: [STATUS](../../STATUS.md). Reglas y responsables:
[flujo por fase](../architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase).
No incluye entregas terminadas ni autoriza desarrollos por mencionarlos: solo hay autorización cuando la entrada la
declara de forma expresa y para ese alcance ([vocabulario](../architecture/enforcement.md#vocabulario-de-estado)). Sus entradas no son funcionalidades V1
pendientes de implementación; lo cerrado o aceptado no regresa salvo la
[regla de no reapertura](../architecture/enforcement.md#no-reapertura-de-funcionalidades-cerradas-o-aceptadas).

## Marco vigente — ERP-V1-FUNCTIONAL-CLOSURE (2026-12-09)

Desarrollo funcional V1 terminado y alcance congelado por decisión del propietario
([registro de cierre](../../STATUS.md#erp-v1-functional-closure--cierre-de-desarrollo-funcional-v1-2026-12-09)).
No iniciar nuevas auditorías generales, refactorizaciones ni ampliaciones; la deuda no bloqueante queda
pospuesta con su trazabilidad y solo se admiten correcciones ante defectos bloqueantes demostrados.
**Producción permanece NO-GO** hasta satisfacer los requisitos de §C; el cierre funcional no acredita
su cumplimiento.

## A. Aceptaciones y validaciones funcionales

- LABELS-L3-B: técnicamente CLOSED en `c539adc211`, CI #1343 SUCCESS. L4/L5 no iniciadas.
  [Estado](../../STATUS.md) y [contrato](../architecture/label-engine.md).
- LABELS-L3-C.1: proveedor comercial Central/Ítems técnicamente CLOSED en `c539adc211`, CI #1343 SUCCESS. Decisiones aprobadas por el propietario: `pricing.view` para
  `price.final`, moneda ISO, barcode principal y cotización fiscal por presentación. Limitación
  vigente: barcode de presentación sin tipo registrado en Ítems, sin cambio de modelo autorizado.
  [Contrato](../architecture/label-engine.md#implementación-local-l3-c1).
- LABELS-L3-C.2-A: API operativa `api/v1/labels/printing` (prepare/generate PDF con huella, Central/Ítems)
  técnicamente CLOSED en `9e0246d0a`, CI #1344 SUCCESS.
  Decisión a confirmar por el propietario: `labels.generate` clasificado en la capacidad `settings.system`
  (no comercial), igual que `labels.manage`. [Contrato](../architecture/label-engine.md#implementación-local-l3-c2-a).
- LABELS-L3-C.2-B: pantalla operativa central `/labels/print` (Configuración › Sistema, `labels.generate`)
  publicada en `d3f559a0b`, pendiente de confirmación CI.
  [Contrato](../architecture/label-engine.md#implementación-local-l3-c2-b).
- LABELS-L3-C.3: integración desde Ítems, acción «Generar etiquetas» en el listado de Ítems, contexto Items en
  `/labels/print` mediante `labelPrintNavigationFacade` (selección en memoria ligada a empresa y sesión)
  implementada localmente, pendiente de publicación y gate del propietario.
  Compras e Inventario no iniciados. [Contrato](../architecture/label-engine.md#implementación-local-l3-c3).
- LABELS-UX-01: reorganización UX frontend de Etiquetas (administración sin pestañas internas, diseñador
  en tres paneles con representación orientativa, formatos rollo/hoja, resumen de predeterminados y
  generación en cuatro pasos), sin cambios backend. Implementada localmente; pendiente de revisión visual
  e independiente y de aceptación UX del propietario. [Contrato](../architecture/label-engine.md#experiencia-de-usuario-labels-ux-01).
- LABELS-UX-02: diseño asistido y validación real del código de barras (mínimo del motor, endpoint
  `designer/barcode-check`, ajuste al tamaño mínimo, muestras EAN13/EAN8 y Code128 con código de ejemplo
  editable, resolución explicada).
  Implementada localmente; pendiente de revisión independiente y de la prueba integral del diseñador con
  sesión real del propietario. [Contrato](../architecture/label-engine.md#experiencia-de-usuario-labels-ux-02).
- LABELS-UI-01-A: administración de etiquetas (tamaños publicado/borrador, compatibilidad dimensional de formatos
  y predeterminados, contextos reservados, errores en el modal) y diseñador único de plantillas (Guardar con
  publicación atómica, sin acciones manuales de borrador/publicación) y predeterminado opcional por contexto
  (quitar con baja lógica `is_active`, reasignación como alta, textos de preferencia no restrictiva).
  Implementada localmente; pendiente de aceptación funcional del propietario. Una BD de
  desarrollo ya migrada no recibe la columna `label_context_defaults.is_active` de la baseline única.
  [Contrato](../architecture/label-engine.md#administración-de-etiquetas-labels-ui-01-a).
- LABELS-UI-01: presentación uniforme de Etiquetas y ayuda general DS-HELP-01 (pestañas, diseñador, modales e
  impresión), sin cambios funcionales. Implementada localmente; pendiente de aceptación visual del propietario.
  [Contrato](../architecture/label-engine.md#presentación-y-ayuda-general-labels-ui-01).
- DS-HELP-01: estándar compartido de ayuda general (`helpKey` en encabezados y `ZHModal`, carga diferida,
  Escape/foco en modales). Publicado en `f1bb83897`; pendiente de revisión del propietario. Aplicado a Etiquetas
  (LABELS-UI-01); migración de otros módulos no autorizada. Chunk inicial 649.7 KB de 650 KB (P-01): el catálogo
  español viaja en el chunk inicial, así que nuevas ayudas exigen antes recuperar margen.
  [Contrato](../frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01).

- IAM-V1-F2 (IMPLEMENTADO, pendiente solo la aceptación del propietario; CI #1144 SUCCESS; sin siguiente fase
  IAM autorizada): administración de Perfiles, Permisos y Usuarios, visibilidad fail-closed y protección de
  rutas por permisos efectivos. Estado y evidencia en [STATUS](../../STATUS.md#identidad-seguridad-y-sesión).
- SRI-ID-TYPE-SHORT-NAME-01 (PUBLICADO en `f4f04c272`; CI #1206 SUCCESS): `short_name`
  en `global.sri_id_type` vía baseline inicial. Pendiente: verificar
  `shortName` en la API real con sesión autorizada. Estado y evidencia en [STATUS](../../STATUS.md).
- Aceptación ampliada de ProductPicker (PENDING; distinta de PURCHASES-PRODUCT-PICKER-RACE-01, CLOSED):
  ejecución ampliada de 63 archivos por el propietario sin la intermitencia previa; aún no acreditada.
  [STATUS](../../STATUS.md#compras).
- API-DOC-V1, hallazgos funcionales F-03, F-30, F-31, F-34, F-41 y F-49 (PENDING de clasificación del propietario;
  no son defectos confirmados ni autorizan cambios). Detalle en [STATUS](../../STATUS.md).

## B. Incidencias técnicas y deuda

- RECEIVABLES-MULTI-COLLECTION-01 (mejora posterior, registrada 2026-12-07; sin implementación
  autorizada): el backend admite cobros aplicados a varias facturas (`payment_application_lines`),
  pero el formulario de cobro solo permite una factura por cobro. Incorporar una interfaz de cobro
  conjunto reutilizando el motor financiero existente. La distribución automática entre cuotas
  («Sin cuota específica») funciona y no es defecto. Evidencia OV-10 en [STATUS](../../STATUS.md).
- Preview backend del transporte distribuido (**DEBT independiente no bloqueante para V1**, no corregida, sin
  autorización de implementación): una línea origen de transporte XML distribuida (Service) muestra su costo de
  compra previo al reparto mientras su costo congelado es 0; `DistributedSourceAmount` no forma parte del contrato
  de la vista previa. No afecta al costo inventariable ni al Kardex. Clasificación en [STATUS](../../STATUS.md#compras);
  decisión: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
- SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 ([ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md),
  **CIERRE TÉCNICO CONDICIONADO** del 2026-12-07; no es autorización tributaria ni de producción): **CI remoto de
  `892da328d` pendiente** (sin ejecución: la rama de revisión no dispara `ci.yml`). La confirmación tributaria de
  D3 figura en §C; D2 (ICE específico) en el [ROADMAP](../roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1);
  el riesgo residual de D1 y las limitaciones aceptadas, en [STATUS](../../STATUS.md#ventas-caja-y-devoluciones).
- Incidencias sin causa confirmada (PENDING de diagnóstico): Redis #1171 (intento 1 FAILURE, intento 2 SUCCESS
  sobre el mismo SHA, confirmados por API), `Test8_D` (`OriginFinalized`), intermitencia contractual OpenAPI y
  facturas 010–013 del 01/11 con error del SRI en Recepción de Pruebas. Registros en [STATUS](../../STATUS.md).
- ITEMS-LOOKUP-PICKER-FOCUS-RACE-01 (PENDING; Items FROZEN, no reabierto): `ItemLookupPicker`
  reinicia `focusIdx` con un efecto pasivo sobre `results`, mismo patrón de carrera que
  PURCHASES-PRODUCT-PICKER-RACE-01; requiere reapertura expresa de Items, reproducción determinista
  y corrección en el componente. Registro en [STATUS](../../STATUS.md).
- Compras, «Nueva compra» (deuda; no reabre la entrega aceptada): al cambiar de idioma, los mensajes de validación
  visibles conservan el idioma anterior hasta revalidar (`usePurchasesPage.ts`; sin autorización de implementación).
- BP-CONSOLIDATION-01-DEBT (deuda técnica independiente; **no bloquea el cierre**; sin autorización de
  implementación): flechas/*roving tabindex* en `ZHTabBar`; auditoría de contraste y axe-core con herramienta
  aprobada; accesibilidad de `ZHPromptModal`; rama `section="review"` de `MasterDataBpFormFields` y rama de
  edición no embebida del wizard; y las limitaciones de BP-NAV-GUARD-01 (overlay de bloqueo, shell AdminCore,
  confirmación abierta al terminar la sesión).
- CI-SELECTIVE-ARCHITECTURE-01 (PENDING): retirar una excepción de
  `tools/architecture/architecture-grandfather.json` clasifica como perfil completo (p. ej. CI #1121
  sobre `bd816be40`). Evaluado en CI-SELECTIVE-OPTIMIZATION-02 y conservado en completo: el gate debe
  volver a verificar la reducción contra el rango Git del evento y su checkout no tiene historial;
  resolverlo exige modificar `ci.yml` (`fetch-depth: 0` y nueva detección en `ci-gate`), sin
  autorización ([STATUS](../../STATUS.md#ci-selective-optimization-02--activaciones-completas-innecesarias-del-ci--closed-2026-12-11)).
  Incluye la evidencia pendiente de los perfiles backend y mixto (CI-SELECTIVE-01).
- API-DOC-F01-DATOS-HISTORICOS (PENDING; residuo de F-01, CLOSED el 2026-11-26 con CI #1181 SUCCESS): revisar si
  hay empresas creadas por integración con JSON en `website`. Sin autorización de consulta ni de cambio de datos;
  API-DOC-V1 no está CLOSED. Evidencia en [STATUS](../../STATUS.md).
- Deuda registrada sin autorización de implementación: hallazgos de deuda técnica e investigación de API-DOC-V1 y
  `E2ESeedService` sin perfiles iniciales. Detalle en [STATUS](../../STATUS.md).

## C. Requisitos previos a producción (Producción NO-GO)

- SALES-RETURN-CONSUMER-FINAL-NC-01 (**PENDING obligatorio previo a producción**): definir un
  procedimiento ante devoluciones con efectos económicos ejecutados y rechazo fiscal definitivo.
  Su condición obligatoria se conserva hasta autorización expresa del propietario para reclasificarla.
  Decisión del propietario del 2026-12-09: F1 permanece CLOSED, con prevención ya implementada en
  `SalesReturnInvoiceEligibility` para creación, modificación y autorización ([SSOT Ventas](../functional/sales.md));
  regularización automática general F2 FUTURE, sin autorización de implementación.
  Se preserva íntegra la incidencia histórica de Pruebas NC-003, no de producción (DEV-1cef7f35e2, NC 001-001-000000003,
  6.70 USD, SRI 1 de pruebas), con sus efectos internos; no hay regularización ejecutada.
  La consulta de solo lectura del propietario en `erp_zh_dev` identificó una única devolución
  Authorized con documento Rejected; no descarta rechazos futuros ni acredita conformidad tributaria.
  Decisión y efectos históricos en [STATUS](../../STATUS.md#cierre-documental-conjunto-2026-12-09).

- Confirmaciones tributarias y contables profesionales (**PENDING obligatorio previo a producción**, sin
  confirmación obtenida): (1) D3 de [ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md), importes
  declarados cuando el total declarado difiere del redondeo directo del total matemático exacto (§20 (1));
  motor fiscal, precisión, conversiones, liquidación y consistencia financiera permanecen CLOSED técnicamente,
  sin nueva auditoría ni modificación del motor. (2) [ADR-054 §3](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md):
  marco NIIF aplicable según las características de cada empresa; tratamiento del ICE en los supuestos especiales
  de fabricantes e importadores, diferenciados del alcance ordinario de comercializadores; y base de retención
  de renta respecto del ICE. La [evidencia estática de ADR-054 §7](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#7-evidencia-de-revisión-estática-posterior-a-bf9155e4f)
  acredita fórmulas que excluyen el ICE discriminado; su verificación estática ya no está pendiente.
  No se ha demostrado un defecto funcional; se conserva la confirmación tributaria vigente y profesional.
  Costo de inventario e impuestos no recuperables permanecen
  CLOSED dentro del alcance aprobado. Los supuestos especiales de §3 siguen fuera de ese alcance; no reabrir
  Compras. Evidencia (OV-04 PASS) en [STATUS](../../STATUS.md#compras).

- RIDE-V1-RECONCILIATION-01 / COR-02 (**PENDING tributario**, implementación CLOSED técnico y funcional): resolver antes del GO de producción
  el criterio tributario de plazo/unidadTiempo en las salidas excepcionales: ausencia de cronograma, métodos
  no encontrados, códigos de crédito distintos o asignaciones no utilizables, según la SSOT enlazada.
  `SalesElectronicPaymentProjection` ya proyecta las cuotas originales con asignación inequívoca;
  RIDE, XML y proyección ordinaria de plazos permanecen CLOSED técnicamente. La revisión estática acredita que
  Create/Update generan o mantienen cronogramas para saldos pendientes y Authorize conserva las cuotas persistidas.
  Existe fallback para ausencia de cronograma. Solo quedan pendientes la delimitación de excepciones alcanzables
  en los flujos actuales y su confirmación tributaria; no se consideran todas históricas.
  La autorización del propietario permite preservar la operación
  previa; no acredita conformidad tributaria. La validación XSD es insuficiente. Contrato y alcance:
  [Backend — RIDE](../architecture/backend.md#ride); [evidencia](../evidence/RIDE-V1-RECONCILIATION-01.md#corrección-cor-01-y-cor-02).

- SEC-A01 (requisitos de despliegue; implementación CLOSED; SEC-A01-INFRA-01 deja el código de
  `X-Forwarded-Proto` y las variables Compose preparados y probados, sin desplegar): antes de
  producción, verificar IP real tras el proxy y declarar proxies confiables, Redis e instancias API, medir BCrypt y fijar límites,
  concurrencia y cola, y evaluar el bloqueo temporal dirigido. Desarrollo terminado; son
  comprobaciones de configuración del servidor productivo previas al despliegue. Estado y gates en
  [STATUS](../../STATUS.md).
- Revisión de perfiles de acceso productivos (PENDING; riesgo residual de PURCHASES-RECEPTION-SECURITY-01, CLOSED
  con CI #1128 SUCCESS): antes de habilitar producción, comprobar en solo lectura que ningún perfil operativo con
  `purchases.view` pierda acciones de recepción y conciliación por no tener `purchases.create`/`purchases.update`.
  Detalle en [STATUS](../../STATUS.md).
- Backfills contables de caja y gastos (**PENDING independiente, obligatorio antes del despliegue**):
  validar la exclusión frente a otra instancia operativa; no comparten el lock del plan. Sin cambios
  a seeds ni backfills y sin validación de esa concurrencia sobre datos reales acreditada.
  Pendiente residual de ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 y ACCOUNTING-POSTING-RULE-LOCK-01, ambos
  CLOSED (2026-12-09); cierres en [STATUS](../../STATUS.md#contabilidad).
- Redis de autorización, SEC-06 (PENDING): verificar que el Redis productivo cumple el contrato antes de desplegar;
  si no lo cumple, la API no arranca. [Riesgos](../../STATUS.md#riesgos-y-limitaciones-vigentes).
- Despliegue Coolify y worker (PENDING): inspección, respaldo y autorización de la transición, collector del worker y
  ajuste de carga. Estado en [STATUS](../../STATUS.md); operación en el [runbook](../deployment/README.md).
- SRI — pendientes externos específicos (PENDING): aceptación básica real de 01/04/07 acreditada
  documentalmente (04/11 y 07/12). Permanecen resoluciones reales del piloto, variantes fiscales
  aplicables no acreditadas (R21/R22/R23) y obligaciones administrativas y tributarias existentes.
  El reenvío corregido real es evidencia futura oportunista, no requisito de aceptación funcional V1
  (ED-V1-CLOSE-07). Nuevas actuaciones externas requieren autorización. Se conservan incidentes SRI.
  [Estado consolidado](../../STATUS.md#zh-sri-documentation-reconciliation-01--estado-vigente-de-facturación-electrónica-sri).
- Logs de autenticación anteriores a la corrección (PENDING según cada entorno): revisión o depuración.
  [Riesgos](../../STATUS.md#riesgos-y-limitaciones-vigentes).

<a id="d-ampliaciones-futuras-no-autorizadas"></a>

## D. Decisiones y verificaciones abiertas

Ampliaciones futuras sin autorización: [ROADMAP](../roadmap.md). Estado de cada fase de Platform y Spa:
[STATUS](../../STATUS.md#integración-zh-platform).

- SPA-V1.1-DOC (planificación documental completa; [ADR-051](../decisions/ADR-051-spa-v1.1-architecture.md)
  ACCEPTED; **no implementado, F0–F8 sin autorización**, tampoco preparación de solo lectura): pendientes reales
  COND-01..13 según corresponda (parte arquitectónica de COND-13 aprobada, autorizaciones por fase pendientes),
  autorizaciones especiales de componentes protegidos y validaciones técnicas, jurídicas y fiscales aplicables.
  O-14 y O-24/V-01 siguen abiertos en su alcance; O-13 conserva aspectos parciales. La dependencia de Empleados
  cuenta con Empleados V1 CLOSED e `IEmployeeDirectory`, sin integración con Spa ni condiciones declaradas
  satisfechas. No se reabren decisiones aprobadas
  ([registro §25](../specifications/spa-v1.1-approved-decisions.md#25-aprobación-arquitectónica-de-adr-051-spa-sel-0112-y-dp-0103),
  [plan F0–F8](../specifications/spa-v1.1-implementation-plan.md)); estado en [STATUS](../../STATUS.md#spa).
- ZH-PLATFORM-F4 (A y B publicados en `ac1394616`, CI #1312 SUCCESS): auditoría independiente y aceptación no
  acreditadas; publicación y CI no sustituyen aceptación ni cierre.
- ZH-PLATFORM-F5-A, F5-B1 y F5-B2 (**PUBLICADAS / PENDIENTES DE AUDITORÍA**; autorizadas por el propietario;
  `18383da5e`, CI #1313 SUCCESS): auditoría independiente y aceptación; cierre de la caja dedicada (decisión
  operativa); comprobación normativa del momento tributario de emisión en servicios recurrentes y confirmación
  normativa profesional antes de producción. Reglas en
  [Seguridad](../security/security.md#frontera-financiera-zh-platform-f5-a) y
  [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md); decisiones F5-D01–F5-D16 en el
  [contrato F0](../platform/erp-platform-integration-architecture.md#decisiones-complementarias-f5-f5-decisions-01).
  `identity_users.kind` está en la baseline: bases ya migradas requieren instalación limpia o SQL aditivo autorizado.
- ZH-PLATFORM-F5-C (**PUBLICADA / PENDIENTE DE AUDITORÍA**; `18383da5e`, CI #1313 SUCCESS): auditoría
  independiente y aceptación. Reglas en [Seguridad](../security/security.md#cobros-integrados-zh-platform-f5-c).
  Fuera del contrato: reversas, anticipos, retenciones, conciliación bancaria y lista de cuentas bancarias
  autorizadas por cliente técnico.
- ZH-PLATFORM-F6-A (**PUBLICADA** en `40a7abd6dbc9a6109861d0d7c479343b55cb5800`; pruebas locales 4/4;
  [CI #1320 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/49446396516), verificado en GitHub; autorizada por el propietario 2026-12-14;
  sin cambios de código productivo): `PlatformManagedSaasLifecycleHttpTests` (tenant aprovisionado bajo techo,
  límites, suspensión y recuperación) y `PlatformFinanceStandaloneTransversalHttpTests` (Standalone sin
  configuración de Platform, matriz de identidades administrativa/financiera, flujo factura–cartera–cobro–
  contabilidad con recuperación idempotente y sustitución del emisor sin redirección). Pendientes: auditoría,
  aceptación no acreditada y medición de rendimiento. No cierra la integración real con Platform.
- ZH-PLATFORM-F6-B (**PENDING de Platform operativo**): validación cruzada con Platform real;
  no añade requisitos de producción del ERP Standalone. Se preservan las aceptaciones residuales no acreditadas.
