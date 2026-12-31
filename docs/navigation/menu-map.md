# Mapa de menú ERP — SSOT de navegación

**Tickets:** MAPA-MENU-ERP-SSOT-01, URLS-MENU-ALIGNMENT-01, NAV-CONSOLIDATION-A01, NAV-COVERAGE-H1..H4 · **Actualizado:** 2026-12-10

Fuente de verdad **ejecutable** del menú: `backend/src/ERP.Domain/Kernel/Modules/*.cs`
(atributos `[Module]`/`[NavItem]`, leídos por reflexión en `KernelRegistry`). Este documento es
la fuente **legible** — describe el árbol resultante y las reglas que lo gobiernan, pero si un día
diverge del código, **el código gana** (ver `docs/architecture/enforcement.md`).

El frontend nunca hardcodea el árbol: consume `GET /api/v1/me/menu` (`NavigationBuilder`,
filtrado por permisos del usuario) y lo renderiza recursivamente (`ZHAppLauncher` /
`LauncherCategoryGroup`, sin límite de profundidad). Los únicos mapas estáticos que quedan en
frontend son puramente cosméticos y no afectan qué aparece en el menú: el orden de fallback de la
barra principal para grupos sin `[Module]` real (`MAIN_NAV_GROUP_ORDER` en `nav/navConfig.ts` —
home/access/security/saas/plan-custom, sintéticos) y el glifo de ícono por código de módulo
(`MODULE_ICON_BY_ID` en `LauncherIcon.tsx`).

---

## Árbol oficial (13 módulos de nivel superior)

Orden de módulos e ítems = `SortOrder` de `[Module]`/`[NavItem]`; etiquetas = texto visible en
español (`LabelKey` → `frontend/src/i18n/locales/es.json`). Cada usuario ve solo las ramas que
sus permisos resuelven (`NavigationBuilder`); un grupo sin hijos visibles no aparece.

```
Clientes                                    [Module("customers")]
├─ Gestión de clientes
│  └─ Clientes                              /customers
└─ Cuentas por cobrar
   ├─ Cuentas por cobrar                    /finance/receivables
   └─ Anticipos de clientes                 /finance/customer-advances

Proveedores                                 [Module("suppliers")]
├─ Gestión de proveedores
│  └─ Proveedores                           /suppliers
└─ Cuentas por pagar
   ├─ Cuentas por pagar                     /payables
   ├─ Pagos a proveedores                   /supplier-payments
   └─ Saldos a favor de proveedores         /suppliers/credits

Empleados                                   [Module("employees")]
└─ Gestión de empleados
   ├─ Empleados                             /employees
   └─ Catálogos laborales                   /employees/catalogs

Compras                                     [Module("purchases")]
├─ Compras
│  ├─ Facturas de compra                    /purchases
│  ├─ Documentos de proveedores             /purchases/reception
│  └─ Notas de crédito del proveedor        /purchases/credit-notes
└─ Reportes
   └─ Reporte de Compras                    /reportes/compras

Gastos                                      [Module("expenses")]
└─ Gastos
   ├─ Documentos de gastos                  /expenses/documents
   └─ Categorías de gastos                  /expenses/categories

Productos y servicios                       [Module("products")]
├─ Catálogo de productos
│  ├─ Productos                             /products/items
│  ├─ Tipos de Producto                     /products/item-types
│  ├─ Categorías de Productos               /products/categories
│  ├─ Marcas                                /products/brands
│  ├─ Grupos de atributos                   /products/attribute-groups
│  └─ Atributos                             /products/attribute-definitions
└─ Precios
   └─ Listas de Precios                     /products/pricing

Inventario                                  [Module("inventory")]
├─ Inventario
│  ├─ Bodegas                               /inventory/warehouses
│  ├─ Kardex                                /inventory/kardex
│  ├─ Ajustes de inventario                 /inventory/adjustments
│  ├─ Transferencias entre bodegas          /inventory/transfers
│  └─ Costos pendientes                     /inventory/pending-costs
├─ Configuración
│  └─ Motivos de ajuste                     /inventory/adjustment-reasons
└─ Reportes
   └─ Reporte de Inventario                 /reportes/stock

Ventas                                      [Module("sales")]
├─ Ventas
│  ├─ Gestión de Ventas                     /sales/orders
│  ├─ Punto de venta                        /sales
│  ├─ Facturas de venta                     /sales/invoices
│  └─ Devoluciones de venta                 /sales/returns
└─ Reportes
   └─ Reporte de Ventas                     /reportes/ventas

Caja y Bancos                               [Module("treasury")]
├─ Caja
│  ├─ Turno de caja                         /treasury/cash
│  ├─ Solicitudes de efectivo               /treasury/cash/funding-requests
│  ├─ Motivos de movimientos                /treasury/cash/movement-reasons
│  └─ Configuración
│     └─ Cajas registradoras                /treasury/cash/registers
└─ Bancos
   └─ Cuentas bancarias                     /treasury/banks/accounts

Contabilidad                                [Module("accounting")]
├─ Asientos
│  ├─ Asientos contables                    /accounting/journal-entries
│  └─ Asientos automáticos                  /accounting/postings
├─ Plan contable
│  └─ Plan de cuentas                       /accounting/chart-of-accounts
├─ Reportes
│  └─ Reportes contables                    /accounting/reports
└─ Configuración
   ├─ Modo contable                         /accounting/configuration/operational-mode
   ├─ Períodos contables                    /accounting/configuration/periods
   ├─ Reglas contables                      /accounting/configuration/posting-rules
   └─ Destinos contables
      └─ Cobros de ventas                   /accounting/configuration/sales-collection-destinations

SRI                                         [Module("sri")]
├─ Comprobantes electrónicos
│  └─ Monitor de comprobantes               /sri/electronic-documents/monitor
└─ Configuración
   └─ Facturación electrónica               /sri/configuration/electronic-invoicing

Configuración                               [Module("settings")]
├─ Empresa
│  ├─ Datos de la empresa                   /settings/company
│  ├─ Sucursales                            /settings/branches
│  ├─ Establecimientos                      /settings/establishments
│  ├─ Puntos de emisión                     /settings/emission-points
│  └─ Ubicaciones geográficas               /settings/geography
├─ Documentos
│  ├─ Políticas de documentos               /settings/document-flows
│  └─ Numeración de documentos              /settings/document-sequences
├─ Catálogos
│  ├─ Instituciones bancarias               /settings/catalogs/banks
│  └─ Condiciones de pago                    /settings/catalogs/payment-terms
├─ Comunicaciones
│  └─ Correo electrónico                    /settings/communications/email
└─ Sistema
   ├─ Parámetros generales                  /settings/operations
   ├─ Carga inicial                         /initial-load
   ├─ Etiquetas                             /settings/labels
   └─ Impresión de etiquetas                /labels/print

Administración                              [Module("admin")]
├─ Usuarios y roles
│  ├─ Usuarios                              /access/users
│  ├─ Perfiles                              /admin/roles
│  └─ Permisos                              /admin/permissions
└─ Seguridad
   ├─ Sesiones                              /admin/access/sessions
   └─ Actividad                             /admin/activity
```

### Desviaciones conocidas del árbol objetivo (documentadas, no accidentales)

El ticket pedía un grupo "Reportes" también en Clientes, Proveedores, Productos y servicios y
Gastos. No se agregó en esos cuatro módulos porque **no existe una pantalla de reporte real**
para esos dominios todavía (solo existen `/reportes/ventas`, `/reportes/compras` y
`/reportes/stock`) — el alcance del ticket prohíbe explícitamente crear pantallas nuevas. Cuando
exista una pantalla de reporte de clientes/proveedores/productos/gastos, agregar su `[NavItem]`
bajo un grupo "Reportes" en el módulo correspondiente siguiendo el mismo patrón que Ventas/
Compras/Inventario/Contabilidad.

---

## Regla de ubicación por tipo de pantalla

1. **Un `[Module]` = un tile del launcher (nivel 1).** Cada módulo agrupa un dominio de negocio
   reconocible por el usuario final, no una capa técnica. Compras/Gastos/Proveedores son tiles
   separados aunque comparten datos de negocio (BusinessPartner) porque son flujos operativos
   distintos para roles distintos (comprador vs. contador vs. gestor de proveedores).
2. **Ningún ítem plano bajo un módulo (NAV-HIERARCHY-UNIFY-01).** Todo módulo agrupa sus
   pantallas en al menos una categoría de nivel 2 (`PermissionsAnyCsv`, sin `Permission` propio).
   Una categoría puede anidar sub-categorías (nivel 3+) cuando el dominio lo justifica —p. ej.
   Contabilidad → Configuración → Destinos contables, o Caja y Bancos → Caja → Configuración— sin
   límite de profundidad; el launcher ya soporta recursión arbitraria
   (`LauncherCategoryGroup`/`collectActiveTrailGroupKeys`).
3. **Una pantalla real (con endpoint/componente propio) es responsabilidad de un solo módulo.**
   Nunca se registra el mismo `[NavItem]` (mismo `Id`) en dos módulos a la vez — "no duplicar
   accesos" es una regla dura. Si una pantalla sirve a dos dominios (p. ej. el listado de formas
   de pago, usado tanto por Ventas/POS como por Contabilidad), el **endpoint** puede quedar
   compartido con autorización `[Authorize]` simple, pero el **NavItem** vive en un solo módulo
   (el que mejor representa su propósito principal).
4. **Contenedores sintéticos (`*/group`, `*/operation-group`, etc.) nunca tienen `<Route>` propio**
   en el frontend — no son pantallas, solo agrupan visualmente. `NavigationBuilder` los filtra
   igual que cualquier `NavItem` (por `PermissionsAnyCsv`), pero no renderizan contenido propio.
5. **No crear pantallas nuevas para completar el árbol.** Si el árbol objetivo pide una categoría
   sin pantalla real detrás (ver "Desviaciones conocidas" arriba), esa categoría queda fuera del
   menú hasta que la pantalla exista — nunca se agrega un `[NavItem]` "vacío" o decorativo.
6. **Evitar contenedores visibles sin hijos.** Un grupo que en un momento dado no resuelve a
   ningún hijo visible para el usuario actual (por permisos) simplemente no aparece —
   `NavigationBuilder.BuildInternalAsync` descarta grupos con `itemDtos.Count == 0`. Al diseñar un
   nuevo grupo, verificar que siempre tenga al menos un hijo real registrado (nunca un grupo
   creado "para el futuro").

## Política de URLs

- La URL de una pantalla real debe empezar con el prefijo del módulo al que pertenece
  conceptualmente (`/treasury/*` para Caja y Bancos, `/sri/*` para SRI, `/accounting/*` para
  Contabilidad, etc.) — la URL visible debe ser coherente con dónde vive la pantalla en el menú,
  no con dónde vivió históricamente.
- NAV-CONSOLIDATION-A01: entrada principal única en Configuración → Sistema →
  Parámetros generales (`/settings/operations`). Se retiran los cuatro accesos por módulo
  y los grupos Configuración de Ventas y Compras sin hijos. Inventario conserva Motivos de
  ajuste y Caja conserva Cajas registradoras, con sus permisos.
- Excepción explícita y permanente: los **deep-links contextuales fuera del menú a pestañas** de la pantalla única de
  Parámetros generales (`/settings/operations?tab=X`) no se mueven — no son una pantalla
  propia, son un ancla a una pestaña dentro de `OperationalPreferencesPage`, y moverlas
  fragmentaría esa pantalla en URLs que no existen.
- Rutas movidas en MAPA-MENU-ERP-SSOT-01:

  | Antes | Ahora |
  |---|---|
  | `/cash` | `/treasury/cash` |
  | `/cash/registers` | `/treasury/cash/registers` |
  | `/settings/financial-destinations` | Retirada (FINANCIAL-DESTINATION-TO-BANK-ACCOUNT-MIGRATION-01): sin ruta ni redirect; `CompanyBankAccount` es la única SSOT de cuentas bancarias |
  | `/electronic-documents/monitor` | `/sri/electronic-documents/monitor` |
  | `/settings/electronic-invoicing` | `/sri/configuration/electronic-invoicing` |
  | `/accounting/posting-rules` | `/accounting/configuration/posting-rules` |

- Rutas movidas en URLS-MENU-ALIGNMENT-01:

  | Antes | Ahora |
  |---|---|
  | `/inventory/items` | `/products/items` |
  | `/inventory/item-types` | `/products/item-types` |
  | `/catalog/tree` | `/products/categories` |
  | `/catalog/brands` | `/products/brands` |
  | `/catalog/attribute-groups` | `/products/attribute-groups` |
  | `/catalog/attribute-definitions` | `/products/attribute-definitions` |
  | `/pricing` | `/products/pricing` |
  | `/masterdata/customers` | `/customers` |
  | `/masterdata/suppliers` | `/suppliers` |
  | `/finance/supplier-credits` (+ `/:id`) | `/suppliers/credits` (+ `/:id`) |
  | `/master/payment-terms` | `/settings/catalogs/payment-terms` |
  | `/suppliers/payment-terms` | `/settings/catalogs/payment-terms` |


- Rutas nuevas en EMP-E7 (sin URL anterior; no aplican redirects): `/employees`, `/employees/catalogs` y la ficha
  `/employees/:id`, que no es un `[NavItem]` y hereda el acceso de `/employees`.

- Rutas nuevas en CUSTOMER-ADVANCES-V1 CA-F6 (sin URL anterior; no aplican redirects):
  `/finance/customer-advances` y el detalle `/finance/customer-advances/:id`, que no es un `[NavItem]` y hereda el
  acceso de la lista. La categoría «Cuentas por cobrar» es visible con `sales.view` o `finance.view`.

- Rutas nuevas en PEDIDOS-VENTA-V1 F1 (sin URL anterior; no aplican redirects): `/sales/orders` y su alta, detalle y
  edición (`/new`, `/:id`, `/:id/edit`), que no son `[NavItem]` y heredan el acceso de la lista. Requieren
  `sales.orders.view`; `sales.view` no las concede. La categoría «Ventas» es visible con cualquiera de los dos.
  F1-B agrega a la pantalla las acciones asignables `sales.orders.invoice` y `sales.orders.selection.release`, sin
  rutas nuevas; facturar exige además `sales.create` y abrir la factura, `sales.view`.
  Con `sales.orders.create`, `/sales/orders` abre `/sales/orders/new`; `/sales/orders?view=list` abre el listado
  ([Pedidos §10](../functional/sales-orders.md#10-persistencia-y-navegación)).

- Ruta nueva en SALES-POS-WORKSPACE-01 (sin URL anterior; no aplica redirect): `/sales/invoices`
  («Facturas de venta», `SortOrder` 15), con el mismo permiso `sales.view`, capability `sales.invoicing` y
  entitlement que `/sales`; cada una exige su propio ítem de menú. `/sales` conserva su `Id`, permisos y
  acciones relacionadas, y se rotula «Punto de venta» (`app.nav.item.sales.pos`); `/sales?invoiceId=`
  sigue abriendo una factura en el POS.

- Ruta nueva en BANK-CATALOG-01 (pantalla nueva, sin URL anterior — no aplica redirect legacy):
  `/settings/catalogs/banks`.

- Ruta nueva en TREASURY-BANK-ACCOUNTS-01 (pantalla nueva, sin URL anterior — no aplica redirect
  legacy): `/treasury/banks/accounts`.

- Sin cambios (ya coherentes con su módulo, confirmados en URLS-MENU-ALIGNMENT-01): `/inventory/warehouses`,
  `/inventory/kardex`, `/inventory/transfers`, `/inventory/adjustments`,
  `/inventory/adjustment-reasons`, `/purchases/*`, `/expenses/*`, `/payables`,
  `/supplier-payments`, `/finance/receivables`, `/sales/*`, `/treasury/cash`,
  `/treasury/cash/registers`,
  `/accounting/journal-entries`, `/accounting/chart-of-accounts`, `/accounting/reports`,
  `/accounting/configuration/posting-rules`,
  `/accounting/configuration/sales-collection-destinations`,
  `/sri/electronic-documents/monitor`, `/sri/configuration/electronic-invoicing`,
  `/settings/company`, `/settings/branches`, `/settings/establishments`,
  `/settings/emission-points`, `/settings/geography`, `/settings/document-flows`,
  `/settings/communications/email`, `/settings/operations`, `/initial-load`, `/admin/*`,
  `/access/*`.

## Política de redirects legacy

- Toda URL real que cambia de lugar deja un `<Route>` en el frontend que hace
  `<Navigate to="<url-nueva>" replace />` desde la URL anterior — nunca se elimina una ruta que
  pudo haber sido bookmarkeada o enlazada externamente (RIDE, emails, favoritos).
- El redirect es **solo de ruteo** (frontend, `catalogRoutes.tsx`/`mainRoutes.tsx`); nunca se
  duplica el `[NavItem]` en el backend — una sola entrada de menú por pantalla, siempre apuntando
  a la URL nueva.
- `RouteAccessGuard` decide por el primer segmento de la URL contra el menú. Para que un redirect
  legacy llegue a montar su `<Navigate>` cuando su segmento difiere del destino, se registra en
  `LEGACY_REDIRECT_ALIASES` (ruta **exacta**, `matchPath` end + case-sensitive; NAV-COVERAGE-H4)
  o, históricamente, en `LEGACY_REDIRECT_PREFIXES` (segmentos disueltos de URLS-MENU-ALIGNMENT-01).
  Esto solo permite montar el redirect: el destino canónico se revalida contra el menú.
  `RouteAccessGuard.legacyAliases.test.tsx` falla si un alias no es un redirect registrado o si un
  redirect que cambia de segmento queda bloqueado. Los `<Navigate to="…">` no conservan query/hash.
- Pantallas alcanzadas desde el flujo de otro módulo sin NavItem propio para ese usuario se
  registran en `CONTEXTUAL_ROUTES` (ruta exacta + permiso efectivo que ya exige la API, sin
  prefijos). Única entrada vigente (NAV-COVERAGE-H1): lista y detalle de
  `/treasury/cash/funding-requests` con `supplier-payments.create`; la API filtra por ownership.
- El redirect no tiene fecha de expiración por defecto — se retira solo si un ticket futuro
  confirma que no hay tráfico/enlaces externos activos a la URL vieja.

## Dashboard / Home

El Dashboard **no** es un `[NavItem]` de ningún módulo backend y **no** aparece en el launcher de
módulos (`ZHAppLauncher`). Vive exclusivamente en el header como "Inicio": un `NavItem` sintético
(`id: "synthetic-home-erp-dashboard"`, prefijo `synthetic-` para no colisionar con ids reales del
backend) que `ensureTenantHomeOverview` (`nav/navConfig.ts`) inyecta en el grupo `home`, y que
`ZHAppLauncher` filtra explícitamente fuera de la grilla de módulos antes de renderizarla. La ruta
`/dashboard` sigue existiendo y renderizando `DashboardPage` con normalidad — el usuario llega ahí
por el botón de Inicio del header, nunca desde el launcher de módulos.

---

## Historial

- **2026-09-16 — MAPA-MENU-ERP-SSOT-01**: primera versión de este documento. Reordenó el árbol a
  los 12 módulos de nivel superior descritos arriba; separó Compras y Gastos de Proveedores
  (revierte la consolidación de NAVIGATION-OPERATING-CYCLES-03, decisión explícita de este
  ticket); creó Caja y Bancos (Caja + Bancos) y SRI/Comprobantes electrónicos como módulos nuevos;
  reubicó Reglas contables bajo Contabilidad → Configuración; aplicó la política de URLs anterior
  con redirects legacy; agregó `NavMenuGroupDto.SortOrder` para que el orden de los tiles del
  launcher deje de depender de una lista hardcodeada en frontend.
- **2026-09-16 — URLS-MENU-ALIGNMENT-01**: terminó de alinear las URLs visibles de Productos y
  servicios (`/inventory/*`, `/catalog/*`, `/pricing` → `/products/*`), Clientes
  (`/masterdata/customers` → `/customers`) y Proveedores (`/masterdata/suppliers` → `/suppliers`,
  `/finance/supplier-credits` → `/suppliers/credits`, `/master/payment-terms` →
  `/suppliers/payment-terms`) con el árbol de
  MAPA-MENU-ERP-SSOT-01 — esos módulos habían quedado con URLs heredadas de sus módulos de origen
  (`masterdata`/`catalog`/`master`/`finance`/`pricing`, ya disueltos). Confirmó sin cambios
  Inventario/Caja y Bancos/Contabilidad/SRI/Configuración (ya coherentes). Se agregó
  `RouteAccessGuard.LEGACY_REDIRECT_PREFIXES` para `/masterdata`, `/catalog`, `/master` y
  `/pricing` — sin ningún NavItem activo produciendo ya esos prefijos, el guard de acceso los
  habría bloqueado antes de que el `<Navigate>` legacy llegara a montar.
- **2026-09-16 — BANK-CATALOG-01**: agregó Configuración → Catálogos → Instituciones bancarias
  (`/settings/catalogs/banks`) — catálogo maestro de instituciones bancarias (CRUD + activar/desactivar, sin
  cuenta contable ni relación con `PaymentMethodAccount`/Destinos financieros), tenant-wide sin
  CompanyId, seed mínimo Ecuador (9 bancos). Primera categoría "Catálogos" bajo Configuración;
  preparada para futuros catálogos maestros sin necesitar un módulo Caja y Bancos propio
  todavía.
- **2026-09-16 — TREASURY-BANK-ACCOUNTS-01**: agregó Caja y Bancos → Bancos → Cuentas bancarias
  (`/treasury/banks/accounts`) — `CompanyBankAccount` (CRUD básico + activar/desactivar),
  company-scoped, banco seleccionado siempre desde el catálogo maestro `Bank` (BANK-CATALOG-01,
  nunca texto libre), cuenta contable validada activa/postable/misma empresa (mismo criterio que
  `CompanyFinancialDestination`). Único por CompanyId+BankId+AccountType+AccountNumber. Alcance
  estricto: sin posting, sin caja, sin conciliación, sin movimientos bancarios — eso pertenece a un
  módulo bancario completo futuro. El grupo "Bancos" ahora agrupa dos pantallas (Destinos
  financieros + Cuentas bancarias).
- **2026-11-04 — NAV-CONSOLIDATION-A01 / NAV-COVERAGE-H1..H4**: Parámetros generales
  (`/settings/operations`) como entrada única de los parámetros generales (retirados los cuatro
  accesos por módulo y los grupos Configuración vacíos de Ventas y Compras). Árbol sincronizado
  con el código: se documentan siete pantallas ya implementadas (Inventario → Costos pendientes;
  Caja y Bancos → Caja → Solicitudes de efectivo y Motivos de movimientos; Contabilidad → Asientos →
  Asientos automáticos; Contabilidad → Configuración → Modo contable y Períodos contables;
  Configuración → Documentos → Numeración de documentos) y se retira Destinos financieros
  (Caja y Bancos → Bancos queda con Cuentas bancarias). H3: el agrupador operativo de Compras ya no
  admite `finance.view` (sin hijos con ese permiso); H2: Datos de la empresa visible con `settings.company.view` o `erp.companies.view`,
  pestañas por permiso de lectura; H1: `CONTEXTUAL_ROUTES`; H4: `LEGACY_REDIRECT_ALIASES`.
  Transportistas (H5) fuera de alcance.
- **2026-11-12 — Normalización de nombres visibles**: el árbol y las reglas de este documento
  usan los nombres aprobados por el propietario (`LabelKey` → `es.json`). Solo cambian etiquetas;
  rutas, `LabelKey`, `Id`, `ParentId` y permisos permanecen. «Datos de la empresa» pasa a
  `SortOrder` 10 (primero en Empresa). El historial usa los nombres vigentes.
- **2026-11-25 — EMP-E7**: módulo Empleados (`SortOrder` 25, entre Proveedores y Compras) con «Empleados» y «Catálogos
  laborales»; comportamiento en [employees.md](../functional/employees.md).
- **2026-11-27 — PEDIDOS-VENTA-V1 F1**: Ventas → Ventas → «Gestión de Ventas» (`/sales/orders`, `SortOrder` 5), sin
  renombrar ni mover Facturas ni Devoluciones.
- **2026-12-24 — SALES-POS-WORKSPACE-01**: «Facturas y punto de venta» se separa en «Punto de venta»
  (`/sales`, mismo `Id`) y «Facturas de venta» (`/sales/invoices`, `Id` `d1000000-0000-4000-9000-000000000006`).

ZH-NAV-COMMERCIAL-TERMS-01: PaymentTerm conserva su NavItem ID estable y sus permisos.
Los aliases de PaymentTerm redirigen directamente
al destino protegido. NavigationSyncService actualiza el mismo ID y desactiva los
IDs retirados durante la sincronización oficial.
