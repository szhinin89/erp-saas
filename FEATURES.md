# Features — ERP ZH V1

Aceptaciones funcionales V1 y evidencias: [STATUS](STATUS.md#evidencia-de-aceptación-v1).
Este catálogo enlaza las SSOT y no declara nuevos cierres.

ERP FIRST: producto independiente en modalidad Standalone; integración opcional con Platform.
Estado vigente y preparación de producción: [STATUS](STATUS.md).

## Fuentes funcionales

Cada capacidad remite a su SSOT; este catálogo no repite reglas ni contratos.

- Comercial: [Ventas](docs/functional/sales.md) · [Pedidos de venta](docs/functional/sales-orders.md) ·
  [Clientes y proveedores](docs/functional/business-partners.md) · [Anticipos de clientes](docs/functional/customer-advances.md).
- Abastecimiento e inventario: [Compras](docs/functional/purchases.md) · [Gastos](docs/functional/expenses.md) ·
  [Ítems](docs/functional/items.md) · [Inventario](docs/functional/inventory.md).
- Finanzas y contabilidad: [Cuentas por cobrar](docs/functional/receivables.md) ·
  [Cuentas por pagar](docs/functional/payables.md) · [Caja y bancos](docs/functional/cash-banks.md) ·
  [Retenciones](docs/functional/retentions.md) · [Contabilidad](docs/functional/accounting.md).
- Organización y arranque: [Configuración empresarial](docs/functional/company-configuration.md) ·
  [Empleados](docs/functional/employees.md) · [Carga inicial](docs/functional/initial-load.md).
- Fuentes especializadas: [First Run](docs/architecture/first-run.md) · [Seguridad](docs/security/security.md) ·
  [Identidad](docs/security/identity.md) · [cumplimiento SRI](docs/sri/README.md) ·
  [infraestructura congelada](docs/architecture/frozen-infrastructure.md) · [Frontend](docs/frontend/frontend.md).

Índice de las SSOT: [functional/README](docs/functional/README.md). Arquitectura y rutas API:
[mapa del sistema](docs/architecture/system-overview.md). Estado de entrega por módulo: [STATUS](STATUS.md).

## Instalación inicial manual

First Run (instalación inicial por `/setup` y `/api/v1/setup/admin`): ver [SSOT First Run](docs/architecture/first-run.md).

## Módulos producto (scope: empresa — `company_id`)

| Dominio | Rutas / API | Notas |
|---------|-------------|-------|
| Auth & acceso | `/login`, `/api/auth/*`, `/api/me` | JWT + refresh rotation, RBAC |
| Master data — Business Partners (Customer/Supplier) | `/api/master/business-partners*` | BP V2, roles Customer/Supplier — FROZEN (ver `STATUS.md`). Administración por contexto: `/suppliers/:id` («Administrar proveedor») y `/customers/:id` («Administrar cliente»), sin mezclar módulos — [contrato](docs/frontend/frontend.md#ficha-de-business-partner-por-contexto-proveedor--cliente). Reglas: [business-partners.md](docs/functional/business-partners.md) |
| Carga inicial — Productos (IL-1) | `/initial-load/products`, `/api/v1/initial-load/*` | Importación del catálogo de productos desde Excel. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Clientes (IL-2) | `/initial-load/customers`, `/api/v1/initial-load/*` | Importación de clientes desde Excel. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Proveedores (IL-3) | `/initial-load/suppliers`, `/api/v1/initial-load/*` | Importación de proveedores desde Excel. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Inventario (IL-4) | `/initial-load/initial-stock`, `/api/v1/initial-load/*` | Carga de saldos iniciales de inventario. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Cuentas por pagar (IL-6) | `/initial-load/initial-payables`, `/api/v1/initial-load/*` | Carga de saldos iniciales de cuentas por pagar. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Cuentas por cobrar (IL-5) | `/initial-load/initial-receivables`, `/api/v1/initial-load/*` | Carga de saldos iniciales de cuentas por cobrar. Contrato: [Carga inicial](docs/functional/initial-load.md). Estado: [STATUS](STATUS.md). |
| Carga inicial — Apertura contable | `/initial-load` | Posting por lote, ASI, conciliación y cierre irreversible; política operativa común conservando el modelo propio de apertura. Alcance V1: [Carga inicial](docs/functional/initial-load.md); reglas contables exclusivamente en [Accounting](docs/functional/accounting.md) |
| Catálogo / Ítems | `/api/v1/items`, `/api/v1/catalog`, `/api/v1/item-types` | Productos y catálogos de clasificación (marcas, categorías, tipos, atributos) por empresa, naturaleza Product/Service, variantes, empaques, códigos de proveedor. FROZEN. Reglas: [items.md](docs/functional/items.md) |
| Motor de Pricing v2 | `/api/v1/items/{id}/presentation-prices` (administración; el motor se consume vía `IPricingResolver`) | `Item.BaseSalePrice` SSOT + `PricingRule` + `PriceList` con regla general opcional; precios por presentación administrados y simulados desde Ítems, usados por Facturación, POS, Pedidos y Etiquetas. CLOSED ([ADR-021](docs/decisions/ADR-021-pricing-engine-ssot.md)); estado en [STATUS](STATUS.md) |
| Inventario | `/api/v1/inventory/{stock,kardex,warehouses,adjustment-reasons}` | Bodegas, Kardex con promedio ponderado, ajustes, transferencias, saldo inicial. Reglas: [inventory.md](docs/functional/inventory.md) |
| Compras | `/api/v1/purchases`, `/api/v1/purchases/{reception,credit-notes}` | Recepción electrónica y conciliación, compra, anulación y entrada única NC del proveedor: devolución de productos o descuento/bonificación. Vinculación histórica y reproceso condicionado; devoluciones anteriores solo en consulta; anulación bloqueada por salidas posteriores y sujeta a la política SRI global ([§ 5](docs/functional/purchases.md#5-anulación-confirmed--cancelled)). Reglas: [purchases.md](docs/functional/purchases.md); aceptación: [STATUS](STATUS.md#compras) |
| Compras — Product + Service y distribuciones de costos | — | Implementados dentro del alcance de [purchases.md § 2](docs/functional/purchases.md#2-borrador) y [§ 4](docs/functional/purchases.md#4-confirmación). Las facturas mixtas con gastos no capitalizables y la adquisición de servicios para reventa son **FUTURE**, fuera del alcance operativo V1, no implementadas ni autorizadas para implementación; ver [§ 8](docs/functional/purchases.md#8-pendiente-no-operativo). |
| Pagos a proveedor — anticipo por remanente (ADR-035) | `/api/v1/supplier-payments`, `/api/v1/finance/supplier-credits*` | Pagos, remanentes y política de anticipo: [CxP](docs/functional/payables.md). |
| Saldos a favor de proveedor — reembolso | `/api/v1/finance/supplier-credits/*` | Reembolso y reversas: [CxP](docs/functional/payables.md); continuidad contable: [Accounting](docs/functional/accounting.md). |
| Ventas | `/api/v1/sales/*`, `/sales`, `/sales/invoices` | SalesInvoice + Detail; Draft→Authorize→Cancel; snapshot fiscal IVA/ICE; DocumentSequence SRI; facturación electrónica; [aplicación de anticipos del cliente](docs/functional/sales.md#aplicación-de-anticipos-del-cliente-al-confirmar) en la liquidación; [incorporación Normal / Nueva línea](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo) en el POS; [existencias acumuladas por producto y bodega](docs/functional/sales.md#operaciones-y-estados-de-factura); [Punto de venta separado de Facturas de venta con consulta rápida de solo lectura](docs/functional/sales.md#modelo-de-dominio-y-contexto-operativo). FROZEN. Reglas: [Ventas](docs/functional/sales.md) |
| Cuentas por cobrar — corrección de cobros | `/finance/receivables`, `/api/v1/finance/collections/*` | Consulta y anulación documental con permiso específico, confirmación y motivo; sin devolución de dinero. Reglas: [receivables.md](docs/functional/receivables.md#reversa-de-un-cobro). Estado y aceptaciones en [STATUS](STATUS.md) |
| Anticipos de clientes (ERP V1.1, ADR-052) | `/finance/customer-advances`, `/api/v1/finance/customer-advances/*` | Fuera de la población de la matriz funcional V1. Registro, consultas, aplicación a CxC y reversa, aplicación directa a facturas al confirmar ventas (y su restitución al anularlas), devolución, reversas y anulación administrativa, con pantallas y permisos de perfil. Contrato: [customer-advances.md](docs/functional/customer-advances.md); estado: [STATUS](STATUS.md#finanzas) |
| Órdenes de Pedido de venta (ADR-049) | `/sales/orders`, `/api/v1/sales/orders/*` | Ampliación fuera de la matriz funcional V1. Pedido en Borrador y Cancelado: alta, edición, cancelación, listado, detalle e historial, con total con impuestos referencial; stock informativo; factura completa desde el pedido con confirmación explícita, datos comerciales protegidos, liberación documental y trazabilidad; estado operativo único con filtro en servidor. Sin reservas, preparación, entregas ni facturación parcial (siguiente versión, [ROADMAP](docs/roadmap.md)). SSOT: [sales-orders.md](docs/functional/sales-orders.md); diseño: [ADR-049](docs/decisions/ADR-049-sales-order-v1-architecture.md); estado: [STATUS](STATUS.md#pedidos-de-venta) |
| Devolución de Ventas (SalesReturn) + Nota de Crédito SRI | `/api/v1/sales/returns*`, `/sales/returns` | Devolución parcial/total sobre factura autorizada; Draft→Update→Cancel→Authorize; control de remanente bajo concurrencia (advisory lock); reversión de inventario; [liquidación automática](docs/functional/sales.md#liquidación-automática-de-la-devolución) a crédito CxC hasta el saldo vigente y anticipo del cliente por el excedente, sin caja; Entity Audit; Nota de Crédito electrónica SRI V1.1.0 + RIDE (ADR-031). CLOSED; reglas en [Ventas](docs/functional/sales.md), aceptación en [STATUS](STATUS.md) |
| Configuración / SRI | `/api/settings/*`, catálogos SRI, `/api/v1/electronic-invoicing/sri-health` | Sucursales, geografía, parámetros; salud técnica SRI (Recepción/Autorización, Pruebas/Producción) observada de las comunicaciones existentes, visible en Ventas, NC, Retenciones, Monitor y Configuración SRI — [contrato](docs/frontend/electronic-environment-banner.md#salud-técnica-sri--monitor-central-zhsriservicehealth); interruptor "Emisión electrónica habilitada" por empresa en Preferencias operativas (deshabilitada por defecto; pausa total: ninguna llamada de la empresa al SRI —comprobantes propios, XML/NC de proveedores, ping de diagnóstico—; operaciones comerciales, registro manual y lectura local siguen; pendientes con reanudación explícita) — [contrato](docs/architecture/backend.md#límites-y-finalización) |
| Configuración organizacional | `/api/v1/org-config/*`, `/api/v1/configuration/change-log` | Settings validados por catálogo, defaults de factura Company/Branch e historial de cambios de solo lectura; [Configuración empresarial](docs/functional/company-configuration.md#configuración-organizacional) |
| Sucursales | `/api/v1/settings/branches`, `/settings/branches`, `/settings/branches/:id` | CRUD + soft-disable; organizativas, no fiscales. FROZEN. Reglas: [company-configuration.md](docs/functional/company-configuration.md#sucursales) |
| Establecimientos | `/api/v1/settings/establishments`, `/settings/establishments` | Código fiscal SRI (001-999) único por empresa; BranchId opcional; disable bloqueado si tiene PEs activos. FROZEN. Reglas: [company-configuration.md](docs/functional/company-configuration.md#establecimientos-y-puntos-de-emisión) |
| Puntos de emisión | `/api/v1/settings/emission-points`, `/settings/emission-points` | Código 001-999 único por Establecimiento; DocumentSequence automático. FROZEN. Reglas: [company-configuration.md](docs/functional/company-configuration.md#establecimientos-y-puntos-de-emisión) |
| Empleados | `/employees`, `/employees/catalogs`, `/api/v1/employees` | Ficha laboral sobre BusinessPartner por empresa, ciclo laboral, asignaciones a sucursales, vínculo opcional con usuario ERP, directorio interno de elegibilidad y catálogos laborales. Reglas: [employees.md](docs/functional/employees.md); entrega: [STATUS](STATUS.md) |
| Acceso / Seguridad | `/api/admin/iam`, `/api/admin/activity`, `/api/v1/admin/access/sessions*`, `/admin/access/sessions`, `/api/v1/admin/iam/company-users/{id}/preferences`, `/api/v1/admin/iam/memberships`, `/api/v1/admin/iam/memberships/revoke`, `/api/v1/admin/iam/memberships/{id}/branches`, `/admin/users` | Perfiles, permisos y auditoría; UserSession (contexto operativo empresa/sucursal/terminal) — [contrato](docs/security/identity.md#usersession-contexto-operativo-del-usuario); CompanyUserPreferences (sucursal por defecto y modo de login por usuario) — [contrato](docs/security/identity.md#companyuserpreferences-preferencias-operativas-de-login); `/admin/users`: administración de `CompanyUserMembership` (rol y perfil, sucursales autorizadas, preferencias de login, revocación y reactivación). Límites: sin registro anónimo; alta de usuarios solo por First Run (`/api/v1/setup/admin`) y administración de memberships; restablecimiento de contraseña solo por `forgot-password`/`reset-password` con token por correo; endpoints de memberships, sucursales y preferencias exigen contexto de empresa. Reglas: [Seguridad](docs/security/security.md) |
| Etiquetas (ZH Label Engine, ADR-059) | `/settings/labels`, `/labels/print`, `/api/v1/labels/*` | Ampliación fuera de la matriz funcional V1, aceptada funcionalmente el 2026-12-19. Plantillas versionadas con diseñador único (Guardar valida y publica, historial en solo lectura, «Usar como base»), formatos de rollo y hoja con compatibilidad dimensional, predeterminado opcional por contexto, diseño asistido del código de barras (EAN-13, EAN-8, Code 128) y generación en PDF con preview, descarga e impresión desde el formulario central y desde Ítems. Validación física parcialmente aceptada, no bloqueante. La generación desde Compras e Inventario no está implementada ni autorizada. Contrato: [label-engine.md](docs/architecture/label-engine.md); estado: [STATUS](STATUS.md#etiquetas) |
| Contabilidad | `/accounting/*`, `/api/v1/accounting/*` | Core y lectura/reportes implementados. Modo contable por empresa (`/accounting/configuration/operational-mode`) y asientos automáticos durables con reproceso manual individual y por lote (`/accounting/postings`) para las integraciones comerciales, financieras y el costo de ventas; apertura bajo el modo contable; modo Deshabilitado disponible con precondiciones; asientos manuales generales implementados. Única especificación: [Accounting](docs/functional/accounting.md) |

## Administración del ERP (scope: tenant — `tenant_id`)

| Feature | Ruta | Notas |
|---------|------|-------|
| Empresas | `/settings/company`, `/api/v1/companies/profile` | El administrador de la empresa edita razón social, nombre comercial, contacto y datos regionales; RUC, estado y alta de empresas son solo de Admin Global (`/admin-core`) |
| Tenant / onboarding | `Modules/Tenants`, `/api/v1/setup` ([First Run](docs/architecture/first-run.md)) | Administración multiempresa — ver [`docs/architecture/system-overview.md`](docs/architecture/system-overview.md#jerarquía-multiempresa) |

> Límite: el ERP Core no incluye planes, facturación de suscripciones ni entitlements propios; no existen rutas
> `/superadmin/*` ni `/api/saas/*`. Frontera ERP ↔ Platform: [ERP_CORE_FREEZE](erp-core-freeze.md).

## i18n

Español e Inglés.
