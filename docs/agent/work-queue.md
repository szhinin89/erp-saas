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

- ZH Label Engine (motor, UX y UI aceptados por el propietario el 2026-12-19; [estado](../../STATUS.md#etiquetas),
  [contrato](../architecture/label-engine.md)). Abierto:
  - Validación física L5 **parcialmente aceptada**, no bloqueante para producción del ERP independiente: confirmar la
    medición y el escaneo de la última impresión térmica; impresión convencional diferida hasta disponer de equipo.
    [Evidencia](../architecture/label-engine.md#validación-física-l5).
  - Decisión a confirmar por el propietario: `labels.generate` clasificado en la capacidad `settings.system`
    (no comercial), igual que `labels.manage`. [Contrato](../architecture/label-engine.md#implementación-local-l3-c2-a).
  - Revisión independiente de LABELS-UX-01 y LABELS-UX-02 no acreditada.
  - Limitaciones: barcode de presentación sin tipo registrado en Ítems, sin cambio de modelo autorizado; una base ya
    migrada no recibe la columna `label_context_defaults.is_active` de la baseline única. L4 (Compras e Inventario)
    no iniciada y fuera del alcance autorizado.
- SALES-RETURN-CUSTOMER-ADVANCE-01 B01–B04: pendientes de revisión independiente, suite completa y CI (no ejecutadas
  por el agente). Operativo para empresas ya aprovisionadas: agregar la línea Debe 2.1.01.002 a la regla
  `Sales/InvoiceIssued` y configurar la forma de pago SRI de anticipos antes de facturar electrónicamente con anticipos.
  [Estado](../../STATUS.md#finanzas), [contrato](../functional/sales.md#aplicación-de-anticipos-del-cliente-al-confirmar).
- DS-HELP-01: estándar compartido de ayuda general, aplicado a Etiquetas; pendiente de revisión del propietario.
  Migración de otros módulos no autorizada.
  [Contrato](../frontend/frontend.md#ayuda-general-de-pantalla-y-formulario-ds-help-01).
- I18N-BUNDLE-01: traducciones por dominio bajo demanda; pendiente de revisión independiente. Por decidir por el
  propietario: eliminar las claves sin consumidor agrupadas en `unreferenced` (no autorizado).
  [Contrato](../frontend/frontend.md#i18n).
- IAM-V1-F2 (IMPLEMENTADO, pendiente solo la aceptación del propietario; sin siguiente fase
  IAM autorizada): administración de Perfiles, Permisos y Usuarios, visibilidad fail-closed y protección de
  rutas por permisos efectivos. Estado y evidencia en [STATUS](../../STATUS.md#identidad-seguridad-y-sesión).
- SRI-ID-TYPE-SHORT-NAME-01 (PUBLICADO): `short_name` en `global.sri_id_type`. Pendiente: verificar
  `shortName` en la API real con sesión autorizada.
- Aceptación ampliada de ProductPicker (PENDING; distinta de PURCHASES-PRODUCT-PICKER-RACE-01, CLOSED):
  ejecución ampliada de 63 archivos por el propietario sin la intermitencia previa; aún no acreditada.
  [STATUS](../../STATUS.md#compras).
- API-DOC-V1 (no CLOSED): F-30 implementado (paginación efectiva del historial de configuración), pendiente de
  revisión; F-03, F-31, F-41 y F-49 en KEEP. Clasificación en
  [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).

## B. Incidencias técnicas y deuda

- RECEIVABLES-MULTI-COLLECTION-01 (mejora posterior, registrada 2026-12-07; sin implementación
  autorizada): el backend admite cobros aplicados a varias facturas (`payment_application_lines`),
  pero el formulario de cobro solo permite una factura por cobro. Incorporar una interfaz de cobro
  conjunto reutilizando el motor financiero existente. La distribución automática entre cuotas
  («Sin cuota específica») funciona y no es defecto.
- Preview backend del transporte distribuido (**DEBT independiente no bloqueante para V1**, no corregida, sin
  autorización de implementación): una línea origen de transporte XML distribuida (Service) muestra su costo de
  compra previo al reparto mientras su costo congelado es 0; `DistributedSourceAmount` no forma parte del contrato
  de la vista previa. No afecta al costo inventariable ni al Kardex. Clasificación en [STATUS](../../STATUS.md#compras);
  decisión: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
- SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 ([ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md),
  **CIERRE TÉCNICO CONDICIONADO** del 2026-12-07; no es autorización tributaria ni de producción): D2 (ICE específico)
  en el [ROADMAP](../roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1);
  el riesgo residual de D1 y las limitaciones aceptadas, en [STATUS](../../STATUS.md#ventas-caja-y-devoluciones).
- Incidencias sin causa confirmada (PENDING de diagnóstico): intermitencia contractual OpenAPI y
  facturas 010–013 del 01/11 con error del SRI en Recepción de Pruebas. Registros en [STATUS](../../STATUS.md).
- Redis (SEC-06) y finalización concurrente de retenciones (`Test8_D`): controles implementados, pendientes de
  revisión. El mecanismo del fallo original de Redis no se reprodujo y sigue sin demostrar.
  Registro en [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).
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
  `tools/architecture/architecture-grandfather.json` clasifica como perfil completo: el gate debe
  volver a verificar la reducción contra el rango Git del evento y su checkout no tiene historial;
  resolverlo exige modificar `ci.yml` (`fetch-depth: 0` y nueva detección en `ci-gate`), sin
  autorización. Incluye la evidencia pendiente de los perfiles backend y mixto (CI-SELECTIVE-01).
  [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).
- API-DOC-F01-DATOS-HISTORICOS (PENDING): revisar si
  hay empresas creadas por integración con JSON en `website`. Sin autorización de consulta ni de cambio de datos;
  API-DOC-V1 no está CLOSED.
- Deuda registrada sin autorización de implementación: hallazgos de deuda técnica e investigación de API-DOC-V1
  (incluida F-34, inconsistencias HTTP de la carga inicial, DEBT no bloqueante) y
  `E2ESeedService` sin perfiles iniciales. Detalle en [STATUS](../../STATUS.md).

### Contingencias operativas no bloqueantes

No condicionan la producción del ERP independiente ni autorizan implementaciones.

- SALES-RETURN-CONSUMER-FINAL-NC-01 — rechazo fiscal definitivamente insubsanable de una devolución con efectos
  económicos ejecutados. **Decisión expresa del propietario (2026-12-19): no bloqueante para producción del ERP
  independiente**; deja de ser requisito de §C. F1 permanece CLOSED; F2 permanece FUTURE, sin implementación autorizada
  ([ROADMAP](../roadmap.md#etapa-1--ampliaciones-futuras-del-erp-core)).
  - Evidencia e impacto: incidencia de Pruebas NC-003, preservada íntegra y sin regularización ejecutada
    ([STATUS](../../STATUS.md#decisiones-de-cierre-vigentes)); no se descartan rechazos futuros, que dejarían
    efectos internos sin nota de crédito autorizada.
  - Acción y responsable: si ocurre, el propietario escala el caso a evaluación contable y tributaria profesional,
    conforme a la [SSOT Ventas](../functional/sales.md#contingencia-por-rechazo-fiscal-insubsanable).
  - Criterio de cierre: por caso, con el criterio profesional documentado. No acredita conformidad tributaria.

## C. Requisitos previos a producción (Producción NO-GO)

- SEC-A01 (requisitos de despliegue; implementación CLOSED; SEC-A01-INFRA-01 deja el código de
  `X-Forwarded-Proto` y las variables Compose preparados y probados, sin desplegar): antes de
  producción, verificar IP real tras el proxy y declarar proxies confiables, Redis e instancias API, medir BCrypt y fijar límites,
  concurrencia y cola, y evaluar el bloqueo temporal dirigido. Desarrollo terminado; son
  comprobaciones de configuración del servidor productivo previas al despliegue. Estado y gates en
  [STATUS](../../STATUS.md).
- Revisión de perfiles de acceso productivos (PENDING; riesgo residual de la seguridad de recepción, CLOSED):
  antes de habilitar producción, comprobar en solo lectura que ningún perfil operativo con
  `purchases.view` pierda acciones de recepción y conciliación por no tener `purchases.create`/`purchases.update`.
  Detalle en [STATUS](../../STATUS.md).
- Backfills contables de caja y gastos (**PENDING independiente, obligatorio antes del despliegue**):
  validar la exclusión frente a otra instancia operativa; no comparten el lock del plan. Sin cambios
  a seeds ni backfills y sin validación de esa concurrencia sobre datos reales acreditada.
  Cierres relacionados en [STATUS](../../STATUS.md#contabilidad).
- Redis de autorización, SEC-06 (PENDING): verificar que el Redis productivo cumple el contrato antes de desplegar;
  si no lo cumple, la API no arranca. [Riesgos](../../STATUS.md#riesgos-y-limitaciones-vigentes).
- Despliegue Coolify y worker (PENDING): inspección, respaldo y autorización de la transición, collector del worker y
  ajuste de carga. Estado en [STATUS](../../STATUS.md); operación en el [runbook](../deployment/README.md).
- SRI — condiciones legales y operativas para habilitar producción (no son desarrollo pendiente ni bloquean el cierre
  técnico y funcional V1; decisión del propietario del 2026-12-19): aplicar, según la instalación y cada empresa, las
  condiciones, responsables y límites de la [clasificación SRI §9](../sri/sri-2.34-compliance-closure.md#9-clasificación-de-los-asuntos-externos-2026-12-19):
  registro del proveedor y exigibilidad de Anexo 26 (ZH Technologies), resoluciones reales (configuración
  empresarial), validación de R21/R22/R23 solo con designación aplicable y vigencia del catálogo ATS.
  Cierre: condición aplicable acreditada o no aplicabilidad registrada. Aceptación básica real de 01/04/07
  acreditada documentalmente (04/11 y 07/12).
  El reenvío corregido real es evidencia futura oportunista, no requisito de aceptación funcional V1
  (ED-V1-CLOSE-07). Nuevas actuaciones externas requieren autorización. Se conservan incidentes SRI.
  [Estado consolidado](../../STATUS.md#facturación-electrónica-sri-ride-y-retenciones).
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
- ZH-PLATFORM-F4 (A y B implementados): auditoría independiente y aceptación no
  acreditadas; publicación y CI no sustituyen aceptación ni cierre.
- ZH-PLATFORM-F5-A, F5-B1 y F5-B2 (**IMPLEMENTADAS / PENDIENTES DE AUDITORÍA**):
  auditoría independiente y aceptación; cierre de la caja dedicada (decisión
  operativa); comprobación normativa del momento tributario de emisión en servicios recurrentes y confirmación
  normativa profesional antes de producción. Reglas en
  [Seguridad](../security/security.md#frontera-financiera-zh-platform-f5-a) y
  [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md); decisiones F5-D01–F5-D16 en el
  [contrato F0](../platform/erp-platform-integration-architecture.md#decisiones-complementarias-f5-f5-decisions-01).
  `identity_users.kind` está en la baseline: bases ya migradas requieren instalación limpia o SQL aditivo autorizado.
- ZH-PLATFORM-F5-C (**IMPLEMENTADA / PENDIENTE DE AUDITORÍA**): auditoría
  independiente y aceptación. Reglas en [Seguridad](../security/security.md#cobros-integrados-zh-platform-f5-c).
  Fuera del contrato: reversas, anticipos, retenciones, conciliación bancaria y lista de cuentas bancarias
  autorizadas por cliente técnico.
- ZH-PLATFORM-F6-A (**IMPLEMENTADA**; pruebas 4/4; sin cambios de código productivo): `PlatformManagedSaasLifecycleHttpTests` (tenant aprovisionado bajo techo,
  límites, suspensión y recuperación) y `PlatformFinanceStandaloneTransversalHttpTests` (Standalone sin
  configuración de Platform, matriz de identidades administrativa/financiera, flujo factura–cartera–cobro–
  contabilidad con recuperación idempotente y sustitución del emisor sin redirección). Pendientes: auditoría,
  aceptación no acreditada y medición de rendimiento. No cierra la integración real con Platform.
- ZH-PLATFORM-F6-B (**PENDING de Platform operativo**): validación cruzada con Platform real;
  no añade requisitos de producción del ERP Standalone. Se preservan las aceptaciones residuales no acreditadas.
