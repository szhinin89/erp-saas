# Roadmap — ERP ZH V1

Planificación futura, sin autoridad funcional ni autorización de implementación.
Capacidades actuales: [FEATURES](../FEATURES.md). Gates/cierres: [STATUS](../STATUS.md).
Las siete etapas son categorías de planificación; no porcentajes ni certificaciones de cierre.
Platform/Billing/Subscription/Marketplace/Entitlements quedan fuera del ERP Core:
[frontera](../erp-core-freeze.md).

## Etapa 1 — Ampliaciones futuras del ERP Core

Ampliaciones posteriores al alcance V1 congelado; no son funcionalidades faltantes del producto aprobado.

- RECEIVABLES-MULTI-COLLECTION-01: selección de varias facturas en un único formulario de cobro.
  El backend admite aplicaciones múltiples; la UI aprobada admite una factura y distribuye entre sus cuotas.
  FUTURE, sin implementación autorizada; no es defecto de la distribución entre cuotas.

- Órdenes de compra, recepción física sin factura y liquidación de compra SRI 03:
  pendientes dentro de los límites de [Compras](functional/purchases.md#8-pendiente-no-operativo).
- Aprobación de Compras: intención futura de modos Direct/Approval/MultiApproval,
  sin estados, comandos, parámetros ni tablas preventivas. Mantener el agregado de Compra,
  su confirmación y efectos únicos. Niveles, aprobadores, umbrales, reapertura y notificaciones
  requieren definición de negocio. Generalizar workflow solo con al menos dos necesidades reales.
- Gastos: adjuntos, reportes operativos, permisos finos, filtros/exportación y eventual
  aprobación SingleStep deben delimitarse por fase. No volver a planificar emisión de
  retenciones, XML/RIDE ni CxP como inexistentes: ya tienen consumidores operativos.
- Comprobante que no consta recibido por el SRI (R32): reenvío explícito del mismo XML firmado
  con la misma clave (un registro previo respondería 43/70 y pasaría a consulta). FUTURE por
  decisión D1 del 2026-11-04; requiere alcance y reapertura autorizada de
  [ElectronicDocuments](architecture/frozen-infrastructure.md).
- Nuevos tipos electrónicos (guías/débito y extensiones sectoriales) requieren alcance
  propio y respetar [ElectronicDocuments](architecture/frozen-infrastructure.md).
- Lotes/series, reservas y anulación de transferencias: límites actuales en
  [Inventario](functional/inventory.md#8-pendiente-no-operativo); sin obligación V1 implícita.
- Compras mixtas (PURCHASES-SERVICE-LINES-POSTING-DEBT, FUTURE por PURCHASES-EXPENSES-SCOPE-V1-01 del
  2026-12-09): contabilización de facturas con gastos no capitalizables y adquisición de servicios para reventa.
  No es requisito previo a producción V1; la prevención del descuadre Inventario/Kardex permanece CLOSED.
  Decisión: [ADR-054 §6](decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09).
- Devoluciones de venta con rechazo fiscal definitivo (SALES-RETURN-CONSUMER-FINAL-NC-01, F2 DIFERIDA por
  decisión del propietario del 2026-12-09): implementación general sin necesidad operativa demostrada; F1 de
  prevención permanece CLOSED. Por decisión del 2026-12-19, F2 sigue FUTURE sin autorización y el rechazo insubsanable es
  [contingencia operativa no bloqueante](agent/work-queue.md#contingencias-operativas-no-bloqueantes).

## Etapa 2 — Consolidar plataforma técnica del ERP

### ZH Label Engine - ZH-LABEL-ENGINE-01

Arquitectura transversal, modular, centralizada e independiente para
la configuracion, generacion e impresion de etiquetas reutilizables
desde los modulos autorizados del ERP.

Alcance V1 y ampliaciones FUTURE:
[Diseno ZH Label Engine](specifications/label-engine-v1-design.md).

El motor, la administracion, el diseñador y la generacion desde el formulario
central e Items estan implementados y aceptados. La generacion desde Compras e
Inventario (L4) no esta iniciada y queda fuera del alcance autorizado; las
ampliaciones FUTURE tampoco estan autorizadas.
[Estado](../STATUS.md#etiquetas) y
[validacion fisica L5](architecture/label-engine.md#validación-física-l5).

No reabre el alcance ERP V1 congelado ni constituye un requisito
previo a produccion.

### Configuración jerárquica

Punto de partida: [Configuración organizacional](functional/company-configuration.md#configuración-organizacional) y
[defaults de facturación](architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación).

Ampliaciones futuras, sin autorización de implementación:

- Contextos de consumo de Purchases, Inventory, Cash y Settings (solo existe el de Sales).
- Snapshots interpretativos de bodega, punto de emisión, método de pago, lista de precios,
  ambiente y certificado (`RequiresSnapshot` no tiene consumidor). Conservar FK para
  trazabilidad; no sustituir snapshot por lectura de configuración viva.
- Metadatos de presentación y de acceso por definición; UI del historial de cambios.
- Lista de precios por cliente (`CompanyBpTradingSettings` no la tiene), scopes adicionales
  (caja, usuario, perfil, tercero), preferencias de usuario/formulario separadas de la
  configuración de negocio y branding por sucursal, solo ante necesidad real.

No migrar precisión hacia OrgSettings: [CompanyPrecisionPolicy](architecture/data-standards.md)
es la autoridad vigente. PaymentTerm y defaults del tercero conservan su
[decisión diferenciada](decisions/ADR-033-payment-term-ssot-and-document-schedules.md).
No reabrir secuencias, fiscalidad ni otras infraestructuras CLOSED desde este diseño.

### Convergencia UX y adopción técnica

Intenciones todavía no autorizadas para implementar, procedentes de la auditoría UX:
convergencia de tabs/notices/confirmaciones, inputs DS, acciones y paginación; metadatos
de menú e i18n; ayuda contextual fiscal; consumidores de pickers; accesibilidad y plantillas
de página. Antes de cada fase comprobar vigencia del hallazgo y autorización sobre CLOSED.
Cada intención requiere comprobar su aplicabilidad al alcance solicitado.
Idempotencia financiera, identidad de empresa, clientes HTTP y emisión de retenciones
ya tienen reglas vigentes en [Backend](architecture/backend.md) y [Frontend](frontend/frontend.md);
no se vuelven a abrir como defectos por aparecer en la auditoría anterior.

Otras intenciones: evolución RLS solo tras alcance aprobado, optimizaciones de permisos,
retención de Outbox y particionado por evidencia de carga; ninguna modifica el aislamiento
fail-closed actual. Process Audit, UI de jobs/collector del worker y métricas de carga
requieren fases propias. Operación actual: [runbook](deployment/README.md).

## Etapa 3 — Evolución de Accounting

No se planifican como ausentes el core, manuales, períodos, reglas ni reportes existentes.
Cualquier ampliación parte de [Accounting](functional/accounting.md), sin segundo motor,
política de compatibilidad ni reconstrucción de hechos comerciales históricos.

## Etapa 4 — Integraciones financieras futuras

Conciliación bancaria y ampliaciones de Cash & Banks requieren alcance propio.
No confundirlas con bancos, pagos, cobros y caja ya implementados.

## Etapa 5 — Business Intelligence

Exploración futura de lectura/analítica sobre hechos reales y contratos del ERP.
Depende de alcance y datos suficientes; no autoriza consultas que omitan tenant/company.

## Etapa 6 — Automatización

Producción/manufactura, BOM y recetas requieren definición de negocio y evaluación
explícita de impacto sobre Ítems e Inventario CLOSED. No hay autorización implícita.

## Etapa 7 — Inteligencia Artificial

Evolución sujeta a [fronteras IA](architecture/ai-foundation.md), contratos de eventos
y volumen real de datos. No introduce dependencias IA en Domain/Application.

## Otras fases futuras — sin etapa asignada

CRM y RRHH dependen de priorización de negocio; no se fuerzan dentro de otra etapa.
La evolución de SaaS Platform corresponde a su producto externo.

## Ampliaciones trasladadas desde la cola V1

Fuera del alcance funcional V1 (depuración aprobada el 2026-11-26); sin autorización de implementación.

- Compras (PURCHASES-RECEPTION-XML-ATTEMPT-01): historial persistente de intentos y resultados de consulta XML.
  Requiere backend y migración; antes de intervenir el handler congelado, revisar ADR-028/ADR-046, migraciones,
  privacidad y aislamiento, sin alterar contratos fiscales protegidos.
- Pedidos de venta, siguiente versión (decisión del propietario del 28/11/2026): reservas, protección de existencias
  comprometidas, vencimiento, liberación y consumo; facturación parcial; preparación, entregas, conciliación avanzada y
  regularización de incidencias. El diseño se conserva en
  [ADR-049 §17](decisions/ADR-049-sales-order-v1-architecture.md#17-alcance-simplificado-de-la-versión-actual-28112026).
  Normalizar a Contado las facturas con condición de crédito congelada requiere decisión específica del propietario.
- Empleados: definición del propietario sobre las asignaciones futuras al dar de baja (limitación aceptada: hoy
  bloquea la baja; ver [Empleados](functional/employees.md)). No reabre Empleados V1.
- Design System: bloques 4–5 de [UIUX-GLOBAL-ARCHITECTURE-02](agent/uiux-global-architecture-plan.md).
- Impuestos especiales en ventas (registrado el 2026-12-04, ADR-053 §18): (1) ICE específicos que requieren bases
  físicas adicionales por producto —cigarrillos por unidad (`3011`, `3021`), gramos de azúcar añadida (`3053`,
  `3111`)— para calcularlos en la venta; hoy se rechazan en la configuración del producto y Compras conserva el
  importe del XML; (2) ICE mixtos (`3031`, `3033`, `3041`, `3043`, `3532`, `3533`, `3541`, `3545`), sin cálculo
  operativo y deshabilitados por `ck_sri_ice_mixed_catalog_only`. Ambos exigen cambio estructural y autorización
  ([architecture.md § ICE](architecture/architecture.md#ice-definición-oficial-y-corrección-de-referencias)).
- Comprobantes electrónicos que exceden el tamaño admitido (R16): recuperación o límite de líneas, decisión pendiente
  ([matriz SRI §5.6](sri/sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked)).

### Hipótesis UX pendientes de revalidación por fase

IDs conservados de la auditoría previa; sin afirmar vigencia ni autorizar reaperturas.

| ID | Intención a evaluar |
|---|---|
| P2-07 | Dos pipelines de RIDE (`/ride` con caché vs `/retentions/{id}/ride/pdf` on-demand) |
| P3-01 | Tabs `.prd-tab-btn` a mano (13 archivos) + `md-detail-tab` |
| P3-02 | `.prd-error-banner` como segundo diseño de error |
| P3-03 | Dos acciones `primary` simultáneas en confirmación de compra y en retención |
| P3-04 | `type="number"` ×4 / `type="date"` ×6 crudos |
| P3-05 | Paginación propia en listados admin |
| P3-06 | Listado `CompanyManagementListPage` y `ReturnableLinesEditor` (ventas) con `<table>` |
| P3-07 | Descripciones de menú hardcodeadas (`MENU_DESCRIPTION_BY_ROUTE_PREFIX`) |
| P3-08 | ZH-HELP solo en Ventas/Compras; ayudas en `title` largos |
| P3-09 | `<select>` crudos (37) |
| P4-01 | `ZHConfirmModal` directo (11) vs `message.confirm` |
| P4-02 | `ZHFormAlert` directo (6) |
| P4-03 | DS sin consumidores: `ZHActionNotice`, `ZHInlineHint`, `ZHHelpDrawer` |
| P4-04 | `font-size` px mágicos (47), radios/sombras literales |
| P4-05 | Dos toggles de password, avisos locales del wizard de socios, `sf-cash-session-notice`, `prd-draft-banner` |
| P4-06 | HTTP en páginas de auth y `VariantsSection` fuera de `api/` |
| P4-07 | `ConfigContext` decide por rol (`isAdminRole`) en vez de permiso |
| P4-08 | `ErpPageTemplate` y `PageShell` sin decisión de plantilla canónica |

### Decisiones visuales del Design System sin resolver

No son deuda bloqueante ni autorizan cambios: pesos tipográficos 600/700/800 sin token genérico; tagline de marca de
Auth como utilidad global; `.security-badge` frente a `Badge`; `.dsh-footer-brand` del Dashboard; hallazgos
`NEEDS_DECISION` de Caja; e incorporar `scripts/ds/ds-guard.ps1 -Scope modules` al CI.
Detalle: [auditoría del Design System](evidence/design-system/ds-audit-report.md).

### Extensiones de presentación, entrega y trazabilidad

- RIDE: resolución jerárquica avanzada de plantillas; verificar por fase la integración
  de metadata/cache de Retención antes de formular una deuda actual.
- Communications: monitor, reenvío UI, canales adicionales, vencimiento y manejo durable
  de payload sensible cifrado con eliminación segura requieren fases propias. Un propósito
  reservado no acredita productor ni plantilla; Auth conserva tokens y seguridad.
- Secuencias: auditoría granular de captura/configuración y necesidad de series por
  ambiente requieren evidencia y aprobación; no se crean tabla ni clave alternativa ahora.

## Relacionados

- [Índice normativo](architecture/README.md).
- [Decisiones arquitectónicas](decisions/README.md).
- [Desarrollo](development/development.md).
- [Visión objetivo de ZH Technologies](architecture/target-architecture.md): descriptiva y no normativa.
