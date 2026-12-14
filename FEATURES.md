# Features — ERP ZH V1

Avance funcional V1: [registro único de capacidades y evidencias](docs/ProgressDashboard/data/functional-v1-source.json),
derivado de este catálogo y conciliado con los cierres de STATUS. Fórmula, límites y
actualización en el [contrato del Dashboard](docs/ProgressDashboard/DASHBOARD-CONTRACT.md#dashboard-v1-final--contrato-vigente-del-avance-funcional).
El registro mide aprobaciones por capacidad; no sustituye las SSOT ni declara nuevos cierres.

ERP FIRST: producto independiente en modalidad Standalone; integración opcional con Platform.
Estado vigente y preparación de producción: [STATUS](STATUS.md).

## Instalación inicial manual

First Run (instalación inicial por `/setup` y `/api/v1/setup/admin`): ver [SSOT First Run](docs/architecture/first-run.md).

## Contabilidad

Plan de cuentas, períodos, reglas, asientos manuales, reversos, reportes y contabilizaciones
con reproceso individual/por lote. Alcance funcional: [Accounting](docs/functional/accounting.md).

> Estado de delivery por módulo: [`STATUS.md`](STATUS.md) · Arquitectura y rutas API: [`docs/architecture/system-overview.md`](docs/architecture/system-overview.md)

## Carga inicial

Importación de maestros y saldos iniciales. Contratos: [Backend](docs/architecture/backend.md#carga-inicial);
contabilización: [Accounting](docs/functional/accounting.md). Las capacidades se enumeran abajo.

## Empleados

Directorio laboral por empresa sobre BusinessPartner (`/employees`, `/employees/catalogs`, `/api/v1/employees`): ficha, alta,
baja y reincorporación, especialidades, sucursales laborales, vínculo opcional con usuario ERP y catálogos laborales. Sin
nómina ni agenda. Alcance y límites: [employees.md](docs/functional/employees.md); entrega: [STATUS](STATUS.md).

## Módulos producto (scope: empresa — `company_id`)

**Anulación de compra (2026-10-16):** bloqueo por salidas posteriores y política SRI global. Reglas: [purchases.md § 5](docs/functional/purchases.md#5-anulación-confirmed--cancelled).

| Dominio | Rutas / API | Notas |
|---------|-------------|-------|
| Auth & acceso | `/login`, `/api/auth/*`, `/api/me` | JWT + refresh rotation, RBAC |
| Master data — Business Partners (Customer/Supplier) | `/api/master/business-partners*` | BP V2, roles Customer/Supplier — FROZEN (ver `STATUS.md`). Administración por contexto: `/suppliers/:id` («Administrar proveedor») y `/customers/:id` («Administrar cliente»), sin mezclar módulos — [contrato](docs/frontend/frontend.md#ficha-de-business-partner-por-contexto-proveedor--cliente) |
| Carga inicial — Productos (IL-1) | `/initial-load/products`, `/api/v1/initial-load/*` | Importación del catálogo de productos desde Excel. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Clientes (IL-2) | `/initial-load/customers`, `/api/v1/initial-load/*` | Importación de clientes desde Excel. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Proveedores (IL-3) | `/initial-load/suppliers`, `/api/v1/initial-load/*` | Importación de proveedores desde Excel. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Inventario (IL-4) | `/initial-load/initial-stock`, `/api/v1/initial-load/*` | Carga de saldos iniciales de inventario. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Cuentas por pagar (IL-6) | `/initial-load/initial-payables`, `/api/v1/initial-load/*` | Carga de saldos iniciales de cuentas por pagar. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Cuentas por cobrar (IL-5) | `/initial-load/initial-receivables`, `/api/v1/initial-load/*` | Carga de saldos iniciales de cuentas por cobrar. Contrato: [Carga inicial](docs/architecture/backend.md#carga-inicial). Estado: [STATUS](STATUS.md). |
| Carga inicial — Apertura contable | `/initial-load` | Posting por lote, ASI, conciliación y cierre irreversible; política operativa común conservando el modelo propio de apertura. Alcance V1: [Carga inicial](docs/architecture/backend.md#carga-inicial); reglas contables exclusivamente en [Accounting](docs/functional/accounting.md) |
| Catálogo / Ítems | `/api/v1/items`, `/api/v1/catalog`, `/api/v1/item-types` | Catálogo por empresa, naturaleza Product/Service, variantes, empaques, códigos de proveedor. FROZEN. Reglas: [items.md](docs/functional/items.md) |
| Motor de Pricing v2 | — (consumido internamente vía `IPricingResolver`) | `Item.BaseSalePrice` SSOT + `PricingRule` (reemplaza `ItemPrice`) + `PriceList` con regla general opcional. CLOSED (ADR-021, 2026-07-05) — ver `STATUS.md` |
| Inventario | `/api/v1/inventory/{stock,kardex,warehouses,adjustment-reasons}` | Bodegas, Kardex con promedio ponderado, ajustes, transferencias, saldo inicial. Reglas: [inventory.md](docs/functional/inventory.md) |
| Compras | `/api/v1/purchases`, `/api/v1/purchases/{reception,credit-notes}` | Compras V1 aprobado y CLOSED por el propietario; ver [STATUS](STATUS.md#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03). Recepción electrónica y conciliación, compra, anulación y entrada única NC del proveedor: devolución de productos o descuento/bonificación. Vinculación histórica y reproceso condicionado; devoluciones anteriores solo en consulta. Reglas: [purchases.md](docs/functional/purchases.md) |
| Compras — Product + Service y distribuciones de costos | — | Implementados dentro del alcance de [purchases.md § 2](docs/functional/purchases.md#2-borrador) y [§ 4](docs/functional/purchases.md#4-confirmación). Las facturas mixtas con gastos no capitalizables y la adquisición de servicios para reventa son **FUTURE**, fuera del alcance operativo V1, no implementadas ni autorizadas para implementación; ver [§ 8](docs/functional/purchases.md#8-pendiente-no-operativo). |
| Pagos a proveedor — anticipo por remanente (ZH-SUPPLIER-PAYMENT-UNAPPLIED-ADVANCE-02C, ADR-035) | `POST /api/v1/supplier-payments` (+`confirmUnappliedAmount`), `GET /api/v1/supplier-payments/policy`, `GET /api/v1/finance/supplier-credits*` (origen generalizado) | Pago mayor que la deuda o sin CxP (si la empresa activa `payables.allow_supplier_payment_without_payable`): el remanente, con confirmación explícita, queda como `SupplierCredit` de origen SupplierPayment (mismo libro de saldo que las devoluciones; aplicar/reembolsar sin cambios). La reversa solo procede si el anticipo sigue íntegro. |
| Saldos a favor de proveedor — reembolso | `/api/v1/finance/supplier-credits/*` | Reembolso/reversa operativos implementados con continuidad contable durable; contrato en [Accounting](docs/functional/accounting.md) |
| Ventas | `/api/v1/sales/*`, `/sales` | SalesInvoice + Detail; Draft→Authorize→Cancel; snapshot fiscal IVA/ICE; DocumentSequence SRI; facturación electrónica. FROZEN. Condición efectiva y cronogramas: [SSOT](docs/architecture/backend.md#condiciones-de-pago-y-cronogramas) |
| Cuentas por cobrar — corrección de cobros | `/finance/receivables`, `/api/v1/finance/collections/*` | Consulta y anulación documental con permiso específico, confirmación y motivo; sin devolución de dinero. Reglas: [receivables.md](docs/functional/receivables.md#reversa-de-un-cobro). Estado y aceptaciones en [STATUS](STATUS.md) |
| Anticipos de clientes (ERP V1.1, ADR-052) | `/finance/customer-advances`, `/api/v1/finance/customer-advances/*` | Capacidad entregada y CLOSED; fuera de la población de la matriz funcional V1. Registro, consultas, aplicación a CxC y reversa, devolución, reversas y anulación administrativa, con pantallas y permisos de perfil. Contrato: [customer-advances.md](docs/functional/customer-advances.md). CLOSED (CI #1255 SUCCESS, 2026-11-27): [STATUS](STATUS.md) |
| Órdenes de Pedido de venta — F1 (ADR-049) | `/sales/orders`, `/api/v1/sales/orders/*` | Ampliación fuera de la matriz funcional V1. Pedido en Borrador y Cancelado: alta, edición, cancelación, listado, detalle e historial, con total con impuestos referencial; stock informativo; factura completa desde el pedido con confirmación explícita, datos comerciales protegidos, liberación documental y trazabilidad; estado operativo único con filtro en servidor (F1-B). Sin reservas, preparación, entregas ni facturación parcial (siguiente versión, [ROADMAP](docs/ROADMAP.md)). SSOT: [sales-orders.md](docs/functional/sales-orders.md); diseño: [ADR-049](docs/decisions/ADR-049-sales-order-v1-architecture.md). CLOSED: F1 con CI #1257 SUCCESS y F1-B con CI #1259 SUCCESS: [STATUS](STATUS.md) |
| Devolución de Ventas (SalesReturn) + Nota de Crédito SRI | `/api/v1/sales/returns*`, `/sales/returns` | Devolución parcial/total sobre factura autorizada; Draft→Update→Cancel→Authorize; control de remanente bajo concurrencia (advisory lock); reversión de inventario; reembolso explícito Efectivo/Crédito CxC/mixto con [propuesta inicial editable](docs/functional/receivables.md#propuesta-de-reembolso-de-venta); Entity Audit; Nota de Crédito electrónica SRI V1.1.0 + RIDE (ADR-031). **P0-01 — COMPLETED/CLOSED (2026-07-31)**; propuesta de reembolso vigente en la SSOT de CxC; aceptación en [STATUS](STATUS.md) |
| Configuración / SRI | `/api/settings/*`, catálogos SRI, `/api/v1/electronic-invoicing/sri-health` | Sucursales, geografía, parámetros; salud técnica SRI (Recepción/Autorización, Pruebas/Producción) observada de las comunicaciones existentes, visible en Ventas, NC, Retenciones, Monitor y Configuración SRI — [contrato](docs/frontend/electronic-environment-banner.md#salud-técnica-sri--monitor-central-zhsriservicehealth); interruptor "Emisión electrónica habilitada" por empresa en Preferencias operativas (deshabilitada por defecto; pausa total: ninguna llamada de la empresa al SRI —comprobantes propios, XML/NC de proveedores, ping de diagnóstico—; operaciones comerciales, registro manual y lectura local siguen; pendientes con reanudación explícita) — [contrato](docs/architecture/backend.md#límites-y-finalización) |
| Configuración organizacional | `/api/v1/org-config/*`, `/api/v1/configuration/change-log` | Settings validados por catálogo, defaults de factura Company/Branch e historial de cambios de solo lectura; [Backend](docs/architecture/backend.md#configuración-organizacional) |
| Sucursales | `/api/v1/settings/branches`, `/settings/branches`, `/settings/branches/:id` | CRUD + soft-disable; organizativas, no fiscales. FROZEN |
| Establecimientos | `/api/v1/settings/establishments`, `/settings/establishments` | Código fiscal SRI (001-999) único por empresa; BranchId opcional; disable bloqueado si tiene PEs activos. FROZEN |
| Puntos de emisión | `/api/v1/settings/emission-points`, `/settings/emission-points` | Código 001-999 único por Establecimiento; DocumentSequence automático. FROZEN |
| Empleados | `/employees`, `/employees/catalogs`, `/api/v1/employees` | Ficha laboral sobre BusinessPartner por empresa, ciclo laboral, asignaciones a sucursales, vínculo opcional con usuario ERP, directorio interno de elegibilidad y catálogos laborales. Reglas: [employees.md](docs/functional/employees.md); entrega: [STATUS](STATUS.md) |
| Acceso / Seguridad | `/api/admin/iam`, `/api/admin/activity`, `/api/v1/admin/access/sessions*`, `/admin/access/sessions`, `/api/v1/admin/iam/company-users/{id}/preferences`, `/api/v1/admin/iam/memberships`, `/api/v1/admin/iam/memberships/revoke`, `/api/v1/admin/iam/memberships/{id}/branches`, `/admin/users` | Perfiles, permisos, auditoría; UserSession (contexto operativo empresa/sucursal/terminal) — ver `docs/security/identity.md#usersession-contexto-operativo-del-usuario`; CompanyUserPreferences (sucursal por defecto + modo de login por usuario, UI en Usuarios `/access/users`) — ver `docs/security/identity.md#companyuserpreferences-preferencias-operativas-de-login`; **`/admin/users` — administración completa de `CompanyUserMembership`** (alta/edición de rol y perfil, sucursales autorizadas, preferencias de login, revocación/reactivación; `UsersPage`, Fase I-C, ver `STATUS.md`); **Security Hardening Fase S1** (ver `STATUS.md`) — `POST /api/v1/auth/register` y `POST /api/v1/auth/password-reset` eliminados (registro anónimo cross-tenant y reset de password sin verificación); alta de usuarios exclusivamente vía `/api/v1/setup/admin` (first-run) + administración de memberships; reset de password exclusivamente vía `forgot-password`/`reset-password` (token por email); endpoints admin de memberships/branches/preferences ahora exigen `IRequiresCompanyContext` (mismo patrón ya usado por alta/revocación de membership) |
| Contabilidad | `/accounting/*`, `/api/v1/accounting/*` | Core y lectura/reportes implementados. Modo contable por empresa (`/accounting/configuration/operational-mode`) y asientos automáticos durables con reproceso manual individual y por lote (`/accounting/postings`) para las integraciones comerciales, financieras y el costo de ventas; apertura bajo el modo contable; modo Deshabilitado disponible con precondiciones; asientos manuales generales implementados. Única especificación: [Accounting](docs/functional/accounting.md) |

## Administración del ERP (scope: tenant — `tenant_id`)

| Feature | Ruta | Notas |
|---------|------|-------|
| Empresas | `/settings/company`, `/api/v1/companies/profile` | El administrador de la empresa edita razón social, nombre comercial, contacto y datos regionales; RUC, estado y alta de empresas son solo de Admin Global (`/admin-core`) |
| Tenant / onboarding | `Modules/Tenants`, `/api/v1/setup` ([First Run](docs/architecture/first-run.md)) | Administración multiempresa — ver [`docs/architecture/system-overview.md`](docs/architecture/system-overview.md#jerarquía-multiempresa) |

> La capa de planes/billing/entitlements descrita en versiones anteriores de este documento fue **eliminada en FASE 1 — ERP Kernel Cleanup** (2026-06-05). No existen rutas `/superadmin/*` ni `/api/saas/*` activas — ver [`STATUS.md`](STATUS.md) y [`docs/archive/platform/saas-commercial.md`](docs/archive/platform/saas-commercial.md) (histórico).

## i18n

Español e Inglés.
