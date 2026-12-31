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

ITEMS-LOOKUP-PICKER-FOCUS-RACE-01 **CLOSED (2026-12-22)**, retirado de pendientes activos tras aceptación
funcional expresa del propietario desde Impresión de etiquetas mediante ArrowDown y Enter. Ítems restablecido
a **FROZEN**; evidencia técnica y aceptación en [STATUS](../../STATUS.md#ítems-y-precios).

## A. Aceptaciones y validaciones funcionales

- SALES-ORDER-UX-01 (implementado el 2026-12-30): pendiente la aceptación funcional del propietario.
  [Estado](../../STATUS.md#pedidos-de-venta).
- ZH Label Engine (motor, UX y UI aceptados por el propietario el 2026-12-19; [estado](../../STATUS.md#etiquetas),
  [contrato](../architecture/label-engine.md)). LABELS-UX-01/02/03 **CLOSED documental (2026-12-22)**:
  revisión estática independiente favorable de ChatGPT del 2026-12-22 y aceptaciones del propietario
  registradas en STATUS. Sin pendientes de revisión ni aceptación UX; no acredita CI #1384. Se conservan:
  - Validación física L5 **térmica confirmada por el propietario**, no bloqueante para producción del ERP independiente;
    impresión convencional diferida hasta disponer de equipo.
    [Evidencia](../architecture/label-engine.md#validación-física-l5).
  - Decisión confirmada por el propietario: `labels.generate` clasificado en la capacidad `settings.system`
    (no comercial), igual que `labels.manage`. [Contrato](../architecture/label-engine.md#implementación-local-l3-c2-a).
  - Limitaciones: barcode de presentación sin tipo registrado en Ítems, sin cambio de modelo autorizado; una base ya
    migrada no recibe la columna `label_context_defaults.is_active` de la baseline única. L4 (Compras e Inventario)
    no iniciada y fuera del alcance autorizado.
- API-DOC-V1 (**EVIDENCIA INSUFICIENTE** para resolver F-20, F-24 y F-32; no CLOSED): F-03, F-31, F-41 y F-49 en KEEP; F-30 CLOSED técnico (2026-12-22). Clasificación en
  [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).

  Para F-20/F-24/F-32 faltan descripciones vigentes de obligación, comportamiento e impacto;
  no se exige al propietario reconstruir información histórica eliminada. No se declaran corregidos
  ni defectos activos demostrados. F-34 y
  E2ESeedService se siguen solo en §B; los datos F-01 tienen su entrada propia.

## B. Defecto identificado y deuda no bloqueante

- Preview backend del transporte distribuido (**DEBT independiente no bloqueante para V1**, no corregida, sin
  autorización de implementación): una línea origen de transporte XML distribuida (Service) muestra su costo de
  compra previo al reparto mientras su costo congelado es 0; `DistributedSourceAmount` no forma parte del contrato
  de la vista previa. No afecta al costo inventariable ni al Kardex. Clasificación en [STATUS](../../STATUS.md#compras);
  decisión: [ADR-054 §6](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
- SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 ([ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md),
  **CIERRE TÉCNICO CONDICIONADO** del 2026-12-07; no es autorización tributaria ni de producción): D2 (ICE específico)
  en el [ROADMAP](../roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1);
  el riesgo residual de D1 y las limitaciones aceptadas, en [STATUS](../../STATUS.md#ventas-caja-y-devoluciones).
  Conciliación: D1 aceptado, D2 FUTURE fuera del alcance operativo y D3 CLOSED por decisión del 2026-12-19;
  no queda trabajo activo de esta entrada ni autorización para reabrir los motores.
- Fallos preexistentes de `SalesPage.moneyValues.test.tsx` y `SalesPage.paymentMethod.test.tsx`
  (reproducidos sobre `9cfad05`): **resueltos** el 2026-12-23 por SALES-POS-TEST-ALIGNMENT-01, solo en las pruebas
  (desalineación con el diseño vigente de ZH Collection: total fuera del resultado con `showTotal={false}` y nombre
  accesible del método de pago); sin defecto funcional ni cambio productivo. Sin trabajo pendiente.
- INVENTORY-AVAILABILITY-SSOT-01 (alcance no autorizado, no bloqueante): Compras no usa el lector único
  (Ajustes, Compras y Reportes adoptaron `ZHStockAvailability` sobre su consulta vigente en
  INVENTORY-AVAILABILITY-SSOT-04, -05 y -06, pendientes de revisión según
  [STATUS](../../STATUS.md#inventory-availability-ssot-04), [STATUS](../../STATUS.md#inventory-availability-ssot-05) y
  [STATUS](../../STATUS.md#inventory-availability-ssot-06))
  ([contrato](../functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01)); adoptarlo
  requiere autorización. Reportes no lo necesita por decisión del propietario (SSOT-06): su consulta ya carga
  `CurrentStock` con física, reservada y disponible.
- Incidencias históricas: intermitencia OpenAPI y facturas 010–013 del 01/11 en Recepción de Pruebas.
  Causa sin confirmar, sin defecto actual demostrado ni diagnóstico activo justificado. Se conserva
  el registro en [STATUS](../../STATUS.md); no autoriza reenvíos.
- Redis (SEC-06) y finalización concurrente de retenciones (`Test8_D`): SEC-06 técnicamente CLOSED;
  finalización protegida por el bloqueo de la retención. La causa histórica permanece sin demostrar;
  no genera otra revisión técnica obligatoria. Redis productivo se verifica exclusivamente en §C.
  Registro en [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).
- Compras, «Nueva compra» (deuda; no reabre la entrega aceptada): al cambiar de idioma, los mensajes de validación
  visibles conservan el idioma anterior hasta revalidar (`usePurchasesPage.ts`; sin autorización de implementación).
- BP-CONSOLIDATION-01-DEBT (deuda técnica independiente; **no bloquea el cierre**; sin autorización de
  implementación): flechas/*roving tabindex* en `ZHTabBar`; auditoría de contraste y axe-core con herramienta
  aprobada; accesibilidad de `ZHPromptModal`; rama `section="review"` de `MasterDataBpFormFields` y rama de
  edición no embebida del wizard; y las limitaciones de BP-NAV-GUARD-01 (overlay de bloqueo, shell AdminCore,
  confirmación abierta al terminar la sesión).
- CI-SELECTIVE-ARCHITECTURE-01 (**DEUDA NO BLOQUEANTE**, ineficiencia, sin omisión demostrada): retirar una excepción de
  `tools/architecture/architecture-grandfather.json` clasifica como perfil completo: el gate debe
  volver a verificar la reducción contra el rango Git del evento y el checkout de `ci-gate` no tiene historial (`changes` sí usa `fetch-depth: 0`);
  resolverlo exige modificar `ci.yml` (`fetch-depth: 0` y nueva detección en `ci-gate`), sin
  autorización. La evidencia Actions backend y mixto (CI-SELECTIVE-01) sigue no acreditada; no equivale a omisión de controles.
  [STATUS](../../STATUS.md#dashboard-documentación-api-y-ci).
- API-DOC-F01-DATOS-HISTORICOS (**CONDICIÓN EXTERNA**, único seguimiento de datos API-DOC): código corregido;
  sin evidencia de consulta por entorno ni de filas afectadas. Consulta de lectura para propietario/operador:
  `SELECT tenant_id, id, website FROM public.company WHERE ltrim(website) LIKE '{%' OR ltrim(website) LIKE '[%';`
  Detecta candidatos, no demuestra su origen. Cierre: resultado por entorno y evaluación de candidatos;
  toda regularización requiere autorización. API-DOC-V1 no está CLOSED.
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

- SPA-V1.1-DOC (**FUTURE**, fuera de pendientes activos V1; planificación documental completa; [ADR-051](../decisions/ADR-051-spa-v1.1-architecture.md)
  ACCEPTED; **no implementado, F0–F8 sin autorización**, tampoco preparación de solo lectura): pendientes reales
  COND-01..13 según corresponda (parte arquitectónica de COND-13 aprobada, autorizaciones por fase pendientes),
  autorizaciones especiales de componentes protegidos y validaciones técnicas, jurídicas y fiscales aplicables.
  O-14 y O-24/V-01 siguen abiertos en su alcance; O-13 conserva aspectos parciales. La dependencia de Empleados
  cuenta con Empleados V1 CLOSED e `IEmployeeDirectory`, sin integración con Spa ni condiciones declaradas
  satisfechas. No se reabren decisiones aprobadas
  ([registro §25](../specifications/spa-v1.1-approved-decisions.md#25-aprobación-arquitectónica-de-adr-051-spa-sel-0112-y-dp-0103),
  [plan F0–F8](../specifications/spa-v1.1-implementation-plan.md)); estado en [STATUS](../../STATUS.md#spa).
- ZH-PLATFORM-F4 (**ACEPTACIÓN PENDIENTE**; A y B implementados): auditoría independiente y aceptación no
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
- ZH-PLATFORM-F6-A (**ACEPTACIÓN PENDIENTE; implementada**; pruebas 4/4; sin cambios de código productivo): `PlatformManagedSaasLifecycleHttpTests` (tenant aprovisionado bajo techo,
  límites, suspensión y recuperación) y `PlatformFinanceStandaloneTransversalHttpTests` (Standalone sin
  configuración de Platform, matriz de identidades administrativa/financiera, flujo factura–cartera–cobro–
  contabilidad con recuperación idempotente y sustitución del emisor sin redirección). Pendientes: auditoría,
  aceptación no acreditada y medición de rendimiento. No cierra la integración real con Platform.
- ZH-PLATFORM-F6-B (**CONDICIÓN EXTERNA: Platform operativo**): validación cruzada con Platform real;
  no añade requisitos de producción del ERP Standalone. Se preservan las aceptaciones residuales no acreditadas.
