# Cola de actuaciones abiertas

Autoridad de entrega y gates: [STATUS](../../STATUS.md). Reglas y responsables:
[flujo por fase](../architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase).
No incluye entregas terminadas ni autoriza desarrollos por mencionarlos: solo hay autorización cuando la entrada la
declara de forma expresa y para ese alcance ([vocabulario](../architecture/enforcement.md#vocabulario-de-estado)). Sus entradas no son funcionalidades V1
pendientes de implementación; lo cerrado o aceptado no regresa salvo la
[regla de no reapertura](../architecture/enforcement.md#no-reapertura-de-funcionalidades-cerradas-o-aceptadas).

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

- SALES-RETURN-CONSUMER-FINAL-NC-01 (BUG, **bloqueante obligatorio antes de producción V1** por decisión
  del propietario, registrado 2026-12-07; **pendiente exclusivamente F2 de recuperación, sin implementación
  ni autorización**). F1 de prevención está **CLOSED**, integrada con CI #1267 SUCCESS y cierre autorizado
  el 2026-12-08; no tiene pendientes de commit, push ni CI. Comportamiento de F1:
  [SSOT](../architecture/backend.md#revertir-una-venta-un-solo-camino-por-factura-zh-sales-cancel-authorized-return-rule-01).
  Alcance pendiente: tratamiento de rechazos fiscales definitivos con efectos internos ya aplicados.
  El SRI rechaza NC con receptor Consumidor Final (error 69; referencia del
  propietario NAC-DGERCGC25-00000014, reformada por NAC-DGERCGC25-00000017; ver SSOT). El defecto original
  permitía autorizar sin esta prevención; aplica Kardex, reembolso, CxC y asientos antes del resultado del SRI y no
  ofrece salida para una NC `Rejected` no corregible. Caso real: DEV-1cef7f35e2 (NC 001-001-000000003,
  6.70) Authorized con efectos y NC rechazada; su regularización requiere decisión del propietario.
  **Excepción fiscal NC-003 vigente:** el mayor incluye sus efectos internos (devoluciones 5.98, IVA 0.74,
  ICE 0.20, IRBPNR 0.02, Caja −6.70, Inventario +4.07) que no respalda ningún comprobante autorizado; la
  diferencia frente a la posición autorizada se mantiene hasta la regularización y no se ajusta por datos.
  Definir también el proceso de devoluciones de ventas a Consumidor Final. Evidencia en [STATUS](../../STATUS.md).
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
- RIDE-V1-RECONCILIATION-01 / RIDE-OBS-01..04 (**READY FOR COMMIT**;
  autorización expresa del propietario, 2026-12-09): implementación conjunta y protección histórica
  disponibles sin commit. Revisión independiente aprobada; gate del propietario 29/29 PASS.
  Pendiente: autorización final de commit.
  COR-01 representa plazo cero original; COR-02 conserva pagos previos sin plazos inventados
  cuando falta asignación inequívoca. **RIDE-OBS-03: aprobado visualmente** (factura/NC con
  logo mayor, encabezado sin logo compacto y bloque adicional vacío omitido); Code128/QR
  verificados desde los PDFs a 300/600 dpi (8/8 PASS). Plantilla consolidada y golden
  `commercial-layout-5` regenerados (6/6 PASS); golden históricos intactos; retenciones sin cambios.
  [Gate visual COR-03](../evidence/RIDE-V1-RECONCILIATION-01.md#cor-03--gate-visual-del-propietario).
  Sin cambios financieros. [Informe y evidencia](../evidence/RIDE-V1-RECONCILIATION-01.md);
  [estado](../../STATUS.md#ride-v1-reconciliation-01--ready-for-commit-2026-12-09).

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
  `tools/architecture/architecture-grandfather.json` clasifica hoy como perfil completo (ruta fuera
  de las listas de `ci_changes.mjs`; p. ej. CI #1121 sobre `bd816be40`). Evitar el FULL innecesario
  conservando fail-closed y probando los perfiles frontend, backend, mixed, full y documentation.
  Relacionado con la evidencia pendiente de CI-SELECTIVE-01 en [STATUS](../../STATUS.md).
  Incluye la evidencia pendiente de los perfiles backend y mixto.
- API-DOC-F01-DATOS-HISTORICOS (PENDING; residuo de F-01, CLOSED el 2026-11-26 con CI #1181 SUCCESS): revisar si
  hay empresas creadas por integración con JSON en `website`. Sin autorización de consulta ni de cambio de datos;
  API-DOC-V1 no está CLOSED. Evidencia en [STATUS](../../STATUS.md).
- Deuda registrada sin autorización de implementación: hallazgos de deuda técnica e investigación de API-DOC-V1 y
  `E2ESeedService` sin perfiles iniciales. Detalle en [STATUS](../../STATUS.md).

## C. Requisitos previos a producción (Producción NO-GO)

- RIDE-V1-RECONCILIATION-01 / COR-02 (**PENDING tributario**): resolver antes del GO de producción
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
- ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 (PENDING; limitación de ACCOUNTING-CHART-INTEGRITY-01,
  CLOSED con CI #1127 SUCCESS, no reabierto): las configuraciones de otros módulos no toman el lock
  del Plan de cuentas; una asignación de cuenta concurrente con su desactivación o con quitarle
  movimiento puede confirmarse (`PostingAccountGuard` solo rechaza al contabilizar). Incluye la
  reasignación con propietario inactivo en las seis familias. Revisar antes de producción; detalle
  en [STATUS](../../STATUS.md).
- Redis de autorización, SEC-06 (PENDING): verificar que el Redis productivo cumple el contrato antes de desplegar;
  si no lo cumple, la API no arranca. [Riesgos](../../STATUS.md#riesgos-y-limitaciones-vigentes).
- Despliegue Coolify y worker (PENDING): inspección, respaldo y autorización de la transición, collector del worker y
  ajuste de carga. Estado en [STATUS](../../STATUS.md); operación en el [runbook](../deployment/README.md).
- SRI real (PENDING): resoluciones reales del piloto y aceptación en `celcer` pendiente (04, 07, 01/04 con
  `contribuyenteEspecial` y reenvío corregido). Requiere autorización. Evidencia en [STATUS](../../STATUS.md).
- Logs de autenticación anteriores a la corrección (PENDING según cada entorno): revisión o depuración.
  [Riesgos](../../STATUS.md#riesgos-y-limitaciones-vigentes).

## D. Ampliaciones futuras no autorizadas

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
- Otras ampliaciones futuras: [ROADMAP](../ROADMAP.md#ampliaciones-trasladadas-desde-la-cola-v1).
