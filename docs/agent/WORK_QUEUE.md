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

- SALES-PAYMENT-CONDITION-01 (pendiente obligatorio antes del cierre V1, registrado 2026-12-07; sin
  implementación autorizada): revisar la restricción que impide facturar totalmente al contado a un
  cliente con condición Crédito (en OV-07/07B/08 se usó Consumidor Final). Evidencia en [STATUS](../../STATUS.md).
- Presentación fiscal de resúmenes (registrado 2026-12-07; **CORRECCIÓN APROBADA, no es un pendiente
  de implementación**: revisión visual y gate del propietario 131/131 PASS el 2026-12-07; solo resta
  su commit, y la entrada se retira de la cola al publicarse) — entrega final acumulada con el historial de Ventas (HTTP 500), el resumen del panel
  de Facturación y el listado de Devoluciones; incluye `TotalIrbpnr` y la ampliación aditiva de
  `SalesReturnListDto`): (1) **Facturación**: la factura 010 incluye IRBPNR 0.06
  en el total 7.65, pero el resumen no lo muestra (`authorized_total_tax` 1.59 = ICE + IVA);
  (2) **Devoluciones**: el resumen tampoco muestra IRBPNR (NC-004, IRBPNR 0.02 en el total 6.70);
  (3) **Compras**: «Base imponible» del resumen tributario (71.09 frente a base fiscal 72.59,
  OV-OBS-07/08). Evidencia en [STATUS](../../STATUS.md).
- SALES-RETURN-CONSUMER-FINAL-NC-01 (BUG, **bloqueante obligatorio antes de producción V1** por decisión
  del propietario, registrado 2026-12-07; sin implementación autorizada). Alcance: (1) prevención
  normativa antes de autorizar una devolución y (2) tratamiento de rechazos fiscales definitivos con
  efectos internos ya aplicados. el SRI rechaza NC con receptor Consumidor Final (error 69; referencia del
  propietario NAC-DGERCGC25-00000014, texto normativo por confirmar). El ERP no lo valida antes de
  autorizar la devolución, aplica Kardex, reembolso, CxC y asientos antes del resultado del SRI y no
  ofrece salida para una NC `Rejected` no corregible. Caso real: DEV-1cef7f35e2 (NC 001-001-000000003,
  6.70) Authorized con efectos y NC rechazada; su regularización requiere decisión del propietario.
  Definir también el proceso de devoluciones de ventas a Consumidor Final. Evidencia en [STATUS](../../STATUS.md).
- RECEIVABLES-MULTI-COLLECTION-01 (mejora posterior, registrada 2026-12-07; sin implementación
  autorizada): el backend admite cobros aplicados a varias facturas (`payment_application_lines`),
  pero el formulario de cobro solo permite una factura por cobro. Incorporar una interfaz de cobro
  conjunto reutilizando el motor financiero existente. La distribución automática entre cuotas
  («Sin cuota específica») funciona y no es defecto. Evidencia OV-10 en [STATUS](../../STATUS.md).
- Reembolso de devolución por defecto en efectivo (observación de UX, registrada 2026-12-07; sin
  implementación autorizada): `AuthorizeSalesReturnModal` propone «Efectivo (Caja)» por el total también
  en facturas con CxC pendiente; en OV-09 ambas NC se reembolsaron en efectivo en lugar de crédito a CxC.
  Revisar el valor propuesto. Evidencia en [STATUS](../../STATUS.md).
- Snapshot de costo de la línea de factura (revisión pendiente, registrado 2026-12-07; sin
  implementación autorizada): `sales_invoice_details.total_cost_at_sale` difiere en centésimas de la
  obligación de costo y del Kardex (Σ 46.334292 frente a 46.34); contabilidad, Kardex y devoluciones
  usan la obligación. Revisar los consumidores del snapshot. Evidencia en [STATUS](../../STATUS.md).
- ICE-CAPITALIZADO-TRAZABILIDAD (PENDING independiente, registrado 2026-12-07; sin implementación
  autorizada): revisar la trazabilidad descriptiva y estructurada del ICE capitalizado en los
  movimientos contables, desde documento/línea e impuesto origen hasta importe y movimiento
  de Inventario. No equivale a un descuadre: OV-04 aprobado, Kardex = mayor 72.59. No reabre
  Compras ni autoriza alterar fórmulas, datos históricos o asientos Posted. Relación con
  [ADR-054](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md) y continuación
  OV-05–12 en [STATUS](../../STATUS.md).

- OV-OBS-11-CXC (revisión independiente obligatoria antes del cierre de V1; sin implementación
  autorizada): `SalesReceivable.BalanceDue` conserva `OriginalAmount − PaidAmount` tras Cancel,
  que vacía las cuotas. Revisar la semántica de saldo vigente y su exposición en listado/detalle
  frente al contrato actual de [CxC](../architecture/receivables.md). Los consumidores operativos
  revisados excluyen/rechazan anuladas; no implica deuda contable ni autoriza cambiar CxC en la
  intervención de CxP/Compras. Estado en [STATUS](../../STATUS.md).

- PURCHASES-SERVICE-LINES-POSTING-DEBT (DEBT, pendiente obligatorio para la conciliación integral de Compras V1
  antes de producción; sin autorización de implementación): las líneas de servicio no distribuidas a productos se
  contabilizan en Inventario (`CostSubtotal` de `InvoiceReceived` incluye todas las líneas) sin entrada de Kardex.
  Requiere separar servicios capitalizables de gasto del período y su regla contable (cuentas `5.1.01.002` y
  `5.1.01.003` existentes sin regla), con actualización de empresas ya inicializadas. Incluye la vista previa de una
  línea origen de transporte XML distribuida (Service): muestra su costo de compra previo a la distribución
  (`DistributedSourceAmount` no forma parte del contrato de la vista previa) mientras su costo congelado es 0; no afecta
  al costo inventariable ni al Kardex. Origen:
  [ADR-054](../decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md) §5.
- ADR-054 (OV-OBS-07/08 validados operativamente; OV-04 PASS, 2026-12-07): corrección publicada,
  compra 101 anulada y compra 102 confirmada y conciliada; no repetir ni reabrir Compras. Pendiente:
  confirmación normativa de los supuestos del ADR §3. La presentación de «Base imponible IVA» del
  resumen tributario (OV-OBS-07/08: base fiscal 72.59, resumen comercial 71.09) es corrección aprobada
  en la entrega acumulada de ADR-053, pendiente solo de commit. Evidencia y continuación operativa en [STATUS](../../STATUS.md).
- SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 ([ADR-053](../decisions/ADR-053-sales-fiscal-calculation-engine.md),
  arquitectura aprobada 2026-11-29; etapa 1 CLOSED con CI #1262 SUCCESS, incluido el correctivo CI-1261; abierto
  hasta completar etapas y validación fiscal): etapa 2 reorganizada (2A Facturación + 2B Pedidos + 2C validación)
  **IMPLEMENTADA y aprobada**, integrada en la versión publicada `f18069277`; etapas 4 Devoluciones, 5 XML y 6 RIDE/Contabilidad **implementadas y validadas localmente** (ADR-053
  §15–§17); etapa 7 Productos/Pricing/buscador/frontend **implementada con corrección final y cierre técnico local
  (2026-12-03) y configuración tributaria de productos corregida (ICE/IRBPNR en la fuente única
  `ItemSpecialTaxConfiguration`), pendiente de la validación manual del propietario en navegador** (ADR-053 §18);
  `excise_tax_code` eliminada de la baseline y responsabilidad ICE/IRBPNR administrable desde la empresa (2026-12-04);
  unidades base exactas con autoridad única de conversión, vistas previas de Compras/Ajustes por el servidor y
  transporte exacto en Compras, Ajustes, existencias y Kardex publicados (ADR-053 §21); prueba PostgreSQL
  focal de carga de presentaciones de pricing **1/1 PASS el 2026-12-05**, no pendiente. Precios por
  presentación y consumidores asíncronos corregidos; OV-04 y OV-OBS-07–11 aprobados operativamente.
  OV-05–OV-09 aprobados; OV-10 (cobros/pagos con reversión, cuenta OV-BANCO-PRUEBA) y OV-11
  ejecutados y conciliados en solo lectura el 2026-12-07: matriz íntegra PASS, sin diferencias
  (Inventario = Kardex 28.67, costo de ventas 43.92, Caja 16.45, Banco contable 0.54, CxC 17.49,
  CxP 58.45, 26 asientos Posted sin duplicados ni obligaciones Pending/Failed). OV-12: XML ↔
  persistido verificado en 6 facturas y 2 NC; pendientes la revisión visual del RIDE, líneas
  idénticas no consolidadas y la cobertura N1–N6 restante de §11. OV-10/11 aprobados; preparación
  del cierre fiscal registrada; FX-1, FX-2 y NC-004 autorizadas (NC-FX rechazada, error 69):
  criterios fiscales acreditados salvo D1–D3; pendientes de cierre: RIDE, D1–D5 y confirmación
  normativa de ADR-054 §3 (presentación fiscal de resúmenes aprobada, pendiente solo de commit). Detalle en
  [STATUS](../../STATUS.md);
  `erp_zh_dev` reconstruida por el propietario el 2026-12-04 y verificada alineada con la baseline del HEAD el
  2026-12-06 (236 tablas, 742 índices, 0 diferencias reales de columnas; decisión definitiva: no requiere
  reconstrucción; detalle en STATUS); pendientes: validación operativa/manual y, sujeto a autorización, base
  física por producto para habilitar en venta las ICE específicas (cigarrillos, bebidas con azúcar);
  pendiente validación fiscal integral; validación oficial ante SRI sin autorización de ejecución en
  esta tarea. Actualización documental de cobertura autorizada el 2026-12-07, sin cierre del ADR;
  pendientes de decisión del propietario: liquidación de NC con precio derivado (§7), columnas de foto y datos
  históricos (§8). Evidencia en [STATUS](../../STATUS.md).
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

- SPA-V1.1-DOC (**PLANIFICACIÓN DOCUMENTAL COMPLETA / ARQUITECTURA APROBADA / CI #1227 SUCCESS**): 13 áreas funcionales y 19 pantallas especificadas; [ADR-051](../decisions/ADR-051-spa-v1.1-architecture.md) ACCEPTED / APROBADO, SPA-SEL-01..12 y DP-01..03 aprobadas por el propietario el 2026-11-19, publicadas en `8e04e3a6d` y verificadas con [CI #1227 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/44629184698). [Contrato central](../decisions/SPA-V1.1-CONTRACT-SPEC-01.md), [registro de aprobación §25](../decisions/SPA-V1.1-APPROVED-DECISIONS-01.md#25-aprobación-arquitectónica-de-adr-051-spa-sel-0112-y-dp-0103) y [plan F0–F8 documentado](../decisions/SPA-V1.1-IMPLEMENTATION-PLAN-01.md). La dependencia de Empleados cuenta con Empleados V1 CLOSED (2026-11-26) e `IEmployeeDirectory` (EMP-E6b) entregado, sin integración con SPA ni condiciones declaradas satisfechas. Pendientes reales: COND-01..13 según corresponda (parte arquitectónica de COND-13 aprobada, autorizaciones por fase pendientes); autorizaciones especiales de componentes protegidos y validaciones técnicas, jurídicas y fiscales aplicables. O-14 y O-24/V-01 siguen abiertos en su alcance; O-13 conserva aspectos parciales. La planificación general y la aprobación de ADR-051 están completadas; no se reabren decisiones aprobadas. **SPA no implementado; F0–F8 sin autorización de implementación**, tampoco preparación de solo lectura. El CI no acredita API real ni cierre funcional. Estado y conciliación CI #1202–#1227 SUCCESS, con #1201 FAILURE histórico e incidencia abierta, en [STATUS](../../STATUS.md).
- PEDIDOS-VENTA-V1, siguiente versión ([ADR-049](../decisions/ADR-049-sales-order-v1-architecture.md) ACCEPTED; sin
  autorización): la versión actual (F1 + F1-B) está **CLOSED** con CI #1257 y CI #1259 SUCCESS y SSOT
  [sales-orders.md](../architecture/sales-orders.md). Reservas, preparación, entregas, facturación parcial,
  conciliación avanzada y regularización quedan en [ROADMAP](../ROADMAP.md) con el diseño de
  [ADR-049 §17](../decisions/ADR-049-sales-order-v1-architecture.md#17-alcance-simplificado-de-la-versión-actual-28112026).
- Otras ampliaciones futuras: [ROADMAP](../ROADMAP.md#ampliaciones-trasladadas-desde-la-cola-v1).
