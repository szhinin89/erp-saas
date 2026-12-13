# Cola de actuaciones abiertas

Autoridad de entrega y gates: [STATUS](../../STATUS.md). Reglas y responsables:
[flujo por fase](../architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase).
No incluye entregas terminadas ni autoriza desarrollos por mencionarlos: solo hay autorización cuando la entrada la
declara de forma expresa y para ese alcance ([vocabulario](../architecture/enforcement.md#vocabulario-de-estado)). Sus entradas no son funcionalidades V1
pendientes de implementación; lo cerrado o aceptado no regresa salvo la
[regla de no reapertura](../architecture/enforcement.md#no-reapertura-de-funcionalidades-cerradas-o-aceptadas).

## Marco vigente — ERP-V1-FUNCTIONAL-CLOSURE (2026-12-09)

Por decisión expresa del propietario, la etapa de desarrollo funcional V1 está terminada
y el alcance funcional queda congelado: **matriz ERP V1 75/75 capacidades aprobadas (100%)**
y **núcleo operativo 43/43 capacidades aprobadas (100%)**. **Empleados, Anticipos a clientes
y Pedidos de venta: CLOSED en su alcance actual**. Registro de cierre en
[STATUS](../../STATUS.md#erp-v1-functional-closure--cierre-de-desarrollo-funcional-v1-2026-12-09).

No iniciar nuevas auditorías generales, refactorizaciones ni ampliaciones. Las mejoras
y la deuda técnica no bloqueante de esta cola quedan pospuestas con su trazabilidad;
sus menciones históricas a diagnósticos o revisiones no autorizan iniciarlos. Solo se
admiten nuevas correcciones ante defectos bloqueantes demostrados.

Se conservan las aceptaciones residuales de §A y los requisitos obligatorios tributarios,
contables, de seguridad y despliegue de §B y §C. La siguiente etapa será la **preparación
para la primera salida a producción**. **Producción permanece NO-GO** hasta satisfacer
todos sus requisitos obligatorios; el cierre funcional no acredita su cumplimiento.

## A. Aceptaciones y validaciones funcionales

- IAM-V1-F2 (IMPLEMENTADO, pendiente solo la aceptación del propietario; autorizado 2026-11-10; CI #1144
  SUCCESS valida su contenido; IAM-V1-F3 ya CLOSED con CI #1146 SUCCESS y aceptación del propietario
  2026-11-11, evidencia en [STATUS](../../STATUS.md); sin siguiente fase IAM autorizada): administración de Perfiles, Permisos y Usuarios, visibilidad
  fail-closed y protección de rutas por permisos efectivos. Estado, evidencia y archivos en
  [STATUS](../../STATUS.md).
- SRI-ID-TYPE-SHORT-NAME-01 (PUBLICADO en `f4f04c272`; CI #1206 SUCCESS): `short_name`
  en `global.sri_id_type` vía baseline inicial. Pendiente: verificar
  `shortName` en la API real con sesión autorizada. Estado y evidencia en [STATUS](../../STATUS.md).
- Aceptación ampliada de ProductPicker (PENDING; separado de PURCHASES-PRODUCT-PICKER-RACE-01,
  CLOSED con CI #1126 SUCCESS): ejecución ampliada de 63 archivos por el propietario sin la
  intermitencia previa; aún no acreditada. Cierre y evidencia en [STATUS](../../STATUS.md).
- API-DOC-V1, hallazgos funcionales F-03, F-30, F-31, F-34, F-41 y F-49 (PENDING de clasificación del propietario;
  no son defectos confirmados ni autorizan cambios). Detalle en [STATUS](../../STATUS.md).

## B. Incidencias técnicas y deuda

- RECEIVABLES-MULTI-COLLECTION-01 (mejora posterior, registrada 2026-12-07; sin implementación
  autorizada): el backend admite cobros aplicados a varias facturas (`payment_application_lines`),
  pero el formulario de cobro solo permite una factura por cobro. Incorporar una interfaz de cobro
  conjunto reutilizando el motor financiero existente. La distribución automática entre cuotas
  («Sin cuota específica») funciona y no es defecto. Evidencia OV-10 en [STATUS](../../STATUS.md).
- Preview backend del transporte distribuido (**DEBT independiente no bloqueante para V1**, no corregida,
  sin autorización de implementación;
  separado de `PURCHASES-SERVICE-LINES-POSTING-DEBT` por PURCHASES-EXPENSES-SCOPE-V1-01): una línea origen de
  transporte XML distribuida (Service) muestra su costo de compra previo al reparto mientras su costo congelado
  es 0; `DistributedSourceAmount` no forma parte del contrato de la vista previa. No afecta al costo inventariable
  ni al Kardex. No resuelto por la presentación del margen en Draft, **CLOSED técnico**. La revisión independiente
  estática no demuestra afectación operativa adicional en los flujos soportados; no acredita nuevas pruebas
  ni validación visual. Clasificación y fundamento de la revisión:
  [STATUS](../../STATUS.md); decisión posterior: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
- ADR-054 (alcance operativo aprobado y publicado; OV-04 PASS, 2026-12-07): compras locales de mercaderías
  por comercializadores, ICE/IRBPNR no recuperables capitalizados, IVA recuperable separado del costo; no
  repetir ni reabrir Compras. **Requisitos obligatorios previos a producción V1, sin confirmación profesional
  obtenida:** marco contable aplicable a cada empresa, tratamiento tributario del ICE para fabricantes e
  importadores y base de retención de renta con ICE ([ADR-054 §3](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md)).
  Supuestos especiales de §3 fuera del alcance aprobado. Evidencia en [STATUS](../../STATUS.md).
- SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 ([ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md)):
  **CIERRE TÉCNICO CONDICIONADO autorizado el 2026-12-07** (§23; D1–D5 decididas; código publicado en
  `f18069277` y `892da328d`). No es autorización tributaria ni de producción. Se mantiene en la cola solo por
  sus condiciones abiertas: (1) **confirmación tributaria definitiva de D3** (importes declarados, §20 (1)),
  requisito obligatorio previo a producción V1; (2) **CI remoto de `892da328d` pendiente** (sin ejecución: la
  rama de revisión no dispara `ci.yml`); (3) **D2 — ICE específico** excluido del alcance operativo, pendiente
  funcional sujeto a autorización (base física por producto para cigarrillos y bebidas con azúcar); (4) riesgo
  residual aceptado de D1 (80 líneas sin emisión electrónica). Limitaciones documentadas que se conservan:
  retransmisión corregida de históricos rechazados y NC que liquide descuento histórico de 6 decimales.
  Evidencia en [STATUS](../../STATUS.md).
- Incidencia Redis #1171: intento 1 FAILURE, intento 2 SUCCESS sobre el mismo SHA, confirmados por API; causa pendiente de diagnóstico independiente. Detalle en [STATUS](../../STATUS.md).
- Incidencias sin causa confirmada (PENDING de diagnóstico): `Test8_D` (`OriginFinalized`), intermitencia
  contractual OpenAPI y facturas 010–013 del 01/11 con error del SRI en Recepción de Pruebas. Registros en
  [STATUS](../../STATUS.md).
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
  procedimiento de regularización de devoluciones con rechazo fiscal definitivo. Decisión del
  propietario del 2026-12-09: F1 permanece CLOSED; implementación general F2 diferida (§D).
  Se preserva íntegra la excepción fiscal NC-003 (DEV-1cef7f35e2, NC 001-001-000000003,
  6.70 USD, SRI 1 de pruebas), con sus efectos internos; no hay regularización ejecutada.
  La consulta de solo lectura del propietario en `erp_zh_dev` identificó una única devolución
  Authorized con documento Rejected; no descarta rechazos futuros ni acredita conformidad tributaria.
  Decisión y efectos históricos en [STATUS](../../STATUS.md#cierre-documental-conjunto-2026-12-09).

- RIDE-V1-RECONCILIATION-01 / COR-02 (**PENDING tributario**, implementación CLOSED técnico y funcional): resolver antes del GO de producción
  la exigencia de plazo/unidadTiempo en los pagos conservados sin plazo por compatibilidad cuando
  no existe asignación inequívoca. La autorización del propietario permite preservar la operación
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
  ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 queda **CLOSED** por autorización del propietario
  del 2026-12-09: commit `31afd5fb4280c9d87fe1d16241b51056dc1c6790`, CI #1289 SUCCESS,
  gate propietario 156/156 PASS. ACCOUNTING-POSTING-RULE-LOCK-01 queda **CLOSED** por la misma
  autorización: commit `b21ff672efbee490a254f5072d0b86255db847cb`, CI #1290 SUCCESS,
  gate propietario 126/126 PASS. Ambas salen de las actuaciones abiertas; se conserva esta
  referencia para trazar el pendiente residual. CI #1288, #1289 y #1290 verificados en GitHub
  por el propietario. ACCOUNTING-CHART-INTEGRITY-01 permanece cerrado, sin reapertura.
  Evidencia en [STATUS](../../STATUS.md). **Producción ERP V1 permanece NO-GO**.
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

## D. Ampliaciones futuras no autorizadas

- SALES-RETURN-CONSUMER-FINAL-NC-01 — implementación general F2 (**DIFERIDA**, decisión del
  propietario del 2026-12-09): ausencia de necesidad operativa demostrada; no implementada ni
  resuelta, sin autorización de desarrollo. F1 de prevención permanece CLOSED. Se conserva en §C
  la definición obligatoria del procedimiento de regularización antes de producción y la excepción
  fiscal histórica NC-003 sin regularizar. [Decisión](../../STATUS.md#cierre-documental-conjunto-2026-12-09).

- PURCHASES-SERVICE-LINES-POSTING-DEBT (**FUTURE**, reclasificada por decisión aprobada
  PURCHASES-EXPENSES-SCOPE-V1-01, 2026-12-09): ampliación contable para facturas mixtas con gastos no
  capitalizables y adquisición de servicios para reventa, fuera del alcance operativo V1, no implementada
  ni autorizada. Deja de ser ampliación obligatoria previa a producción V1. La prevención del descuadre
  Inventario/Kardex está **CLOSED** y no se reabre; el preview backend queda como DEBT independiente no bloqueante para V1 en §B.
  Decisión posterior: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
  Se conservan íntegros los requisitos profesionales, tributarios y contables de ADR-053 y ADR-054.
- SPA-V1.1-DOC (**PLANIFICACIÓN DOCUMENTAL COMPLETA / ARQUITECTURA APROBADA / CI #1227 SUCCESS**): 13 áreas funcionales y 19 pantallas especificadas; [ADR-051](../decisions/ADR-051-spa-v1.1-architecture.md) ACCEPTED / APROBADO, SPA-SEL-01..12 y DP-01..03 aprobadas por el propietario el 2026-11-19, publicadas en `8e04e3a6d` y verificadas con [CI #1227 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/44629184698). [Contrato central](../decisions/SPA-V1.1-CONTRACT-SPEC-01.md), [registro de aprobación §25](../decisions/SPA-V1.1-APPROVED-DECISIONS-01.md#25-aprobación-arquitectónica-de-adr-051-spa-sel-0112-y-dp-0103) y [plan F0–F8 documentado](../decisions/SPA-V1.1-IMPLEMENTATION-PLAN-01.md). La dependencia de Empleados cuenta con Empleados V1 CLOSED (2026-11-26) e `IEmployeeDirectory` (EMP-E6b) entregado, sin integración con SPA ni condiciones declaradas satisfechas. Pendientes reales: COND-01..13 según corresponda (parte arquitectónica de COND-13 aprobada, autorizaciones por fase pendientes); autorizaciones especiales de componentes protegidos y validaciones técnicas, jurídicas y fiscales aplicables. O-14 y O-24/V-01 siguen abiertos en su alcance; O-13 conserva aspectos parciales. La planificación general y la aprobación de ADR-051 están completadas; no se reabren decisiones aprobadas. **SPA no implementado; F0–F8 sin autorización de implementación**, tampoco preparación de solo lectura. El CI no acredita API real ni cierre funcional. Estado y conciliación CI #1202–#1227 SUCCESS, con #1201 FAILURE histórico e incidencia abierta, en [STATUS](../../STATUS.md).
- PEDIDOS-VENTA-V1, siguiente versión ([ADR-049](../decisions/ADR-049-sales-order-v1-architecture.md) ACCEPTED; sin
  autorización): la versión actual (F1 + F1-B) está **CLOSED** con CI #1257 y CI #1259 SUCCESS y SSOT
  [sales-orders.md](../architecture/sales-orders.md). Reservas, preparación, entregas, facturación parcial,
  conciliación avanzada y regularización quedan en [ROADMAP](../ROADMAP.md) con el diseño de
  [ADR-049 §17](../decisions/ADR-049-sales-order-v1-architecture.md#17-alcance-simplificado-de-la-versión-actual-28112026).
  Se conserva la limitación de facturas con condición de crédito congelada: no se normaliza a Contado
  por pago inmediato completo; cualquier cambio requiere decisión específica del propietario.
  El cierre de SALES-PAYMENT-CONDITION-01 y su CI-FIX con CI #1270 no amplía ese contrato
  ([SSOT](../architecture/backend.md#condiciones-de-pago-y-cronogramas)).
- ZH-PLATFORM-F1 — Catálogo funcional oficial (**PUBLICADO** en `main`: `11d00fe74`, `b5e1de94d`, `a06fe2e01`;
  [STATUS](../../STATUS.md)); reglas en
  [Arquitectura](../architecture/architecture.md#catálogo-funcional-y-capacidades-zh-platform-f1). Sin actuación abierta.
- ZH-PLATFORM-F2 — Seguridad de la integración (**PUBLICADO** en `main` `3ea9c7945`, auditado; CI #1308 con una
  única falla de la matriz de códigos de error, corregida en la entrega F3; [STATUS](../../STATUS.md)). Sin
  actuación abierta propia.
- ZH-PLATFORM-F3 — Cumplimiento comercial por tenant (**PUBLICADO** en `main` `b80963745`, `37aabf580`,
  `6d097f57b`; CI #1311 SUCCESS; [STATUS](../../STATUS.md)). Sin actuación abierta propia.
- ZH-PLATFORM-F4-A — Límites comerciales cuantitativos (**IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI**;
  autorizado por el propietario el 2026-12-12; sin commit; [STATUS](../../STATUS.md)): límites en la proyección
  F3, control único bajo bloqueo por tenant, consulta `GET …/usage` y First Run en ManagedSaaS sin bypass;
  reglas en [Seguridad](../architecture/security.md#límites-comerciales-por-tenant-zh-platform-f4-a) y
  [ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md). Pendiente: auditoría independiente, commit
  autorizado y CI.
- ZH-PLATFORM-F4-B — Aprovisionamiento automatizado (**IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI**; autorizado
  por el propietario el 2026-12-12; sin commit; [STATUS](../../STATUS.md)): orquestador persistente por etapas,
  invitación segura, activación verificada y auditoría persistente; reglas en
  [Seguridad](../architecture/security.md#aprovisionamiento-automatizado-zh-platform-f4-b) y
  [ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md). F4 completo pendiente de auditoría independiente,
  commit autorizado y CI. No implementa planes, precios, suscripciones ni facturación SaaS (F5); F5–F6 sin autorización.
- ZH-PLATFORM-F5-A — Frontera de seguridad financiera (**IMPLEMENTADA / PENDIENTE DE AUDITORÍA**; autorizada por el
  propietario; sin commit; [STATUS](../../STATUS.md)): identidad técnica `Financial` limitada a la empresa
  facturadora de ZH, scopes `integration.finance.*` y `GET /api/integration/v1/finance/context` de solo lectura;
  reglas en [Seguridad](../architecture/security.md#frontera-financiera-zh-platform-f5-a) y
  [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). F4 publicado (`ac1394616`, CI #1312
  SUCCESS, verificado en GitHub). Decisiones F5-D01–F5-D16 en el
  [contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01).
  Pendientes (no autorizados): F6 validación integral; comprobación normativa del momento tributario de emisión en servicios
  recurrentes.
- ZH-PLATFORM-F5-B1 — Identidad operativa financiera de servicio (**IMPLEMENTADA / PENDIENTE DE AUDITORÍA**;
  autorizada por el propietario; sin commit; [STATUS](../../STATUS.md)): identidad `Service` persistente sin
  credenciales interactivas, exclusión IAM central, `Finance:OperatorUserId`, contexto de ejecución validado con lista
  cerrada (scope técnico por operación + permiso operativo, F5B1-01), perfil operativo validado (F5B1-02) y caja
  dedicada; reglas en [Seguridad](../architecture/security.md#identidad-operativa-de-servicio-y-contexto-de-ejecución-zh-platform-f5-b1)
  y [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). Columna `identity_users.kind` en la
  baseline: bases ya migradas requieren instalación limpia o SQL aditivo autorizado.
- ZH-PLATFORM-F5-B2 — Facturación electrónica integrada (**IMPLEMENTADA / PENDIENTE DE AUDITORÍA**; autorizada por el
  propietario; sin commit; [STATUS](../../STATUS.md)): `POST/GET /api/integration/v1/finance/invoices`, correlación
  idempotente `financial_invoice_correlations`, motores existentes de Caja/Ventas/contabilidad/comprobante electrónico;
  reglas en [Seguridad](../architecture/security.md#facturación-electrónica-integrada-zh-platform-f5-b2) y
  [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md); correcciones F5B2-01/02/03 (vínculo
  persistente borrador ↔ correlación) y alcance V1 manual, individual y supervisado (F5-DECISIONS-02, F5-D10)
  aplicados. Pendientes: F6, cierre de la
  caja dedicada (decisión operativa) y confirmación normativa profesional antes de producción.
- ZH-PLATFORM-F5-C — Cobros integrados (**IMPLEMENTADA / PENDIENTE DE VERIFICACIÓN Y AUDITORÍA**; autorizada por el
  propietario; sin commit; [STATUS](../../STATUS.md)): `POST/GET /api/integration/v1/finance/collections`, cobro
  bancario por `RegisterCollectionCommand` vía el ejecutor financiero, correlación mínima
  `financial_collection_correlations` (intención estable del motor, sin arrendamientos); reglas en
  [Seguridad](../architecture/security.md#cobros-integrados-zh-platform-f5-c) y
  [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). Pruebas creadas sin ejecutar: el
  propietario ejecuta suites, compilación, Architecture Tests, guardrails y `git diff --check`. Pendientes fuera del
  contrato: reversas, anticipos, retenciones, conciliación bancaria y lista de cuentas bancarias autorizadas por
  cliente técnico; F6.
- Otras ampliaciones futuras: [ROADMAP](../ROADMAP.md#ampliaciones-trasladadas-desde-la-cola-v1).
