# Frontend — reglas de implementación

Fuente canónica de arquitectura y contratos React 19 + TypeScript + Vite.
Consistencia visual, tipografía, apariencia base y procedimientos de auditoría:
[rules.md](../design-system/rules.md). Nomenclatura: [naming.md](../architecture/naming.md).
Controles: [enforcement.md](../architecture/enforcement.md#tests-pre-merge).
Catálogo PR F-xx: [PR-RULES-CATALOG.md](../architecture/pr-rules-catalog.md).

---

## Application Shell (obligatorio)

### Cabecera y navegación controlada (ZH-APP-NAVIGATION-UX-01)

La cabecera tenant presenta empresa y sucursal en dos líneas, logo autenticado o
iniciales, sin indicador de modo runtime. Menú e Inicio se separan de la
identidad. A la derecha conserva `CompanySwitcher` condicional, idioma ES/EN
(opciones con nombres completos) y avatar con rol dinámico, texto de sesión y
flecha. Nombre, correo y logout permanecen en el menú. No muestra acciones futuras
deshabilitadas ni puntos decorativos. En móvil permite varias filas sin desbordar.

El frame `tenant` ocupa `100dvh` (`100vh` como respaldo). Banner y cabecera
permanecen fuera de `.shell-content-frame__scroll`, único scroll vertical de la
página; no se fijan títulos ni pestañas internos. `shell-sticky-context` mantiene
sus elementos sticky anclados a ese scroll. `shell-fill-viewport` conserva el
scroll interno del POS. El frame `platform` y AdminCore no cambian.

Menú y favoritos comparten `LauncherMenuItem`: clic normal usa siempre el router,
independientemente del módulo de origen. Inicio también navega en la misma pestaña.
No hay excepciones automáticas por ruta ni listas de orígenes. El enlace separado
con icono externo usa `target="_blank"`; Ctrl/Cmd y clic central conservan el enlace
nativo (también se respetan los otros modificadores del navegador).

`useUnsavedChangesGuard` es el único registro de cambios pendientes: cada formulario
declara su indicador existente (RHF `isDirty` o comparación con su estado cargado).
Incluye altas/ediciones, catálogos, configuración y formularios operativos del tenant.
Formularios y modales cerrados o de solo lectura no registran trabajo pendiente.
Compras reutiliza sus huellas de borrador/extras; POS compara los valores editables,
el efectivo recibido y el cronograma, excluyendo claves y enriquecimiento de stock.
Los valores iniciales precargados no se confunden con ediciones del usuario.

`useUnsavedChangesNavigationGuard`, del mismo módulo oficial, se monta una sola vez
en `AppLayout`: consulta el registro agregado y usa `useBlocker` + `message.confirm`.
Así varios formularios montados no compiten por bloqueadores. Sin cambios, navega
directamente; cancelar conserva valores y scroll. El callback que devuelve el
registro puede liberar exclusivamente ese formulario tras persistencia exitosa y
antes de su navegación inmediata; no autoriza descartar otros formularios.
Se preservan `beforeunload`, las acciones voluntarias y los cierres automáticos de
sesión del contrato existente; una confirmación obsoleta no reanuda otra navegación.

Abrir otra pestaña no navega ni confirma sobre el formulario original. Las aperturas
operativas propias de Kardex, recepción, PDF/RIDE y otros documentos no se modifican.

Toda pantalla ERP vive dentro del shell único:

```
AppLayout
    │
    LayoutFrame
        │
        ├── ZHAppTenantHeader
        │       ├── ZHHeaderCompanyIdentity  (identidad suscriptor + CompanySwitcher)
        │       ├── ZHAppLauncher            (navegación principal: panel Módulos/Favoritos)
        │       ├── LanguageSwitcher
        │       └── ZHHeaderUserMenu
        │
        ├── React Router <Outlet />
        │
        └── ERP Modules              (modules/{dominio}/pages/**)
```

- **`AppLayout`** (`components/AppLayout.tsx`): obtiene el menú de sesión (`useAppLayoutNavigation`), resuelve logout y monta `LayoutFrame`.
- **`LayoutFrame`** (`components/layout/LayoutFrame.tsx`): frame de contenido compartido — padding, max-width y scroll (`--shell-content-*`). No contiene navegación.
- **`ZHAppTenantHeader`** (`components/zh/ZHAppTenantHeader.tsx`): cabecera fija, orquesta los subcomponentes de `components/zh/header/`: identidad de empresa, App Launcher, selector de idioma (`LanguageSwitcher`), selector condicional de empresa y menú de usuario.
- **`ZHAppLauncher`** (`components/zh/header/ZHAppLauncher.tsx`): botón "apps" que abre un panel con tabs **Módulos** (todos los grupos de `useAppLayoutNavigation` + `nav/navConfig.ts`) y **Favoritos** (`localStorage` `zh-favorites`), reutilizando `MainMenuList`/`navSubtreeMatchesPath`/`NavIcon` de `components/AppLayoutMainMenu.tsx`.
- **Páginas de módulo** (`modules/{dominio}/pages/**`): **no** montan `LayoutFrame` ni navegación; solo renderizan contenido dentro del `<Outlet />`.

---

## Layout, plantillas y composición

La composición de producto es `AppLayout → LayoutFrame → Plantilla → Contenido`.
Las páginas no importan `LayoutFrame`, no duplican cabecera o navegación y no añaden un
segundo H1 con el mismo título. La cabecera y la navegación se rigen por
[Application Shell](#application-shell-obligatorio), con `ZHAppTenantHeader` y `ZHAppLauncher`.
Auth/onboarding usa layouts `zh-auth-*` sin shell; los reportes viven dentro de `AppLayout`.

### LayoutFrame

El frame centraliza `--shell-content-padding`, `--shell-content-padding-compact` (hasta 980 px),
`--shell-content-max-width` (1440 px) y `--shell-content-gap`. Los slots `banner` y
`topUtilities` se componen únicamente desde `AppLayout`; el scroll sigue el contrato del shell.

### Plantillas de página

- `ErpPageTemplate` es la opción predeterminada para pantallas nuevas de producto, CRUD,
  documentos y listados con acciones: compone `PageShell`, título/acción y `.pg-page` opcional.
- `PageShell` directo sigue siendo válido para catálogos jerárquicos y fichas con pestañas
  estabilizadas (`CompaniesPage`, estructura, company-management, security y access), o cuando
  se replica ese patrón de referencia. Las pestañas siguen el contrato actual de `ZHTabBar`.
- `ReportPageTemplate` compone KPIs, filtros y gráfico en reportes, incluida `SalesReportPage`;
  conserva su excepción de dominio.
- No duplicar el título mediante `pg-header-row` cuando `PageShell` ya lo provee.

```tsx
<ErpPageTemplate title="…" action={…}>
  {/* secciones, TableCard y pestañas oficiales */}
</ErpPageTemplate>
```

### Responsive y contenedores

| Breakpoint | Uso | Excepción existente |
|---|---|---|
| 980 px | Recomendado para grids de varias columnas a una y padding compacto del shell | — |
| 1024 px | KPIs de Dashboard y soporte de facturas de venta | Uso previo |
| 760 px | Formulario de Proveedores | Caso estrecho |
| 640 / 480 px | Auth y filtros de reportes | Utilidades puntuales |

Estos usos no sustituyen los contratos específicos actuales de componentes y listados,
como las pestañas responsive de `ZHTabBar`. Para tablas anchas se conserva `pg-overflow-x`
como utilidad de contenedor, sin sustituir `ZHDataTable` ni su `.table-scroll`.
Los tamaños de modal existentes son `pg-modal--sm|md|lg|440|480`, bajo el
[contrato de modales](./modal-standard.md). Los estados vacío/carga disponen de `pg-pad-40`.

### Alcance de inline styles

La regla estructural se aplica en `src/modules/**/pages/**`, `src/templates/**` y
`components/layout/**`; Auth (`src/modules/auth/pages/**`) conserva su excepción.
Se preservan las props `style` permitidas en `Modal` / `ZHConfirmModal` y la indentación dinámica
de `AccountTreeSelect`. Los valores dinámicos siguen la
[regla general vigente](#uso-y-mantenimiento-de-los-estándares-existentes).
Los controles y sus gates se consultan en [enforcement.md](../architecture/enforcement.md#tests-pre-merge).

---

## Estructura de módulo (obligatoria)

```
frontend/src/modules/{dominio}/
├── api/          ← service.ts (HTTP)
├── schemas/      ← Zod
├── hooks/        ← useAsync + estado
└── pages/        ← página + CSS único (prefijo propio)
```

- Organizar por módulos; `shared/` solo para reutilizables con ownership claro.
- Lógica de negocio en hooks/servicios, no en JSX complejo.
- API desde capa `api/` del módulo, no inline en componentes.
- **Un cliente HTTP por endpoint** (ZH-FRONTEND-HTTP-CLIENT-SSOT-01): endpoint → UN service en `api/` del módulo owner (el dueño de la capacidad backend, no el módulo que más lo usa) → facade pública si hay subscribers → consumidores. Pantallas, hooks y componentes nunca importan `apiGet/apiPost/…`, la instancia `api` ni hacen `fetch`/`axios`; un segundo service del mismo endpoint (aunque esté en `api/`) es duplicación. Los DTOs del endpoint se declaran una sola vez en el service del owner y se re-exportan desde su facade (una facade solo de tipos es válida cuando el subscriber no usa el service, p. ej. `retentionDocumentFacade`). Un hook compartido solo existe si aporta responsabilidad (p. ej. `useItemCreationCatalogs`: carga única + normalización a categorías hoja), nunca para renombrar un service.
- **Selección manual de Item** (ZH-PRODUCT-SELECTOR-SSOT-01): `items/facades/itemPickerFacade` — `ItemLookupPicker` (DS `zh-picker`, teclado ↑/↓/Enter/Escape) sobre `useItemLookupSearch` (mínimo 2 caracteres, debounce 300 ms, solo activos, descarte de respuestas viejas; búsqueda y orden del backend vía `itemLookupFacade.search`, nunca ranking en React). El consumidor solo aporta su perfil de línea y, si aplica, un filtro que el backend resuelve antes de paginar (Inventario: `tracksStock=true`, ZH-INVENTORY-STOCK-ITEM-LOOKUP-01) — nunca se filtra en React una página ya paginada. Búsquedas especializadas que no lo usan a propósito: Ventas/POS (`GET /sales/item-search`: barcode/SKU exacto primero, stock por bodega, precio resuelto) y el matching de recepción de Compras.
- **Disponibilidad de inventario** (INVENTORY-AVAILABILITY-SSOT-01): `inventory/facades/stockAvailabilityDisplayFacade` — `ZHStockAvailability` muestra una disponibilidad ya entregada por el backend, sin HTTP, sin recalcular y sin autorizar. El consumidor pasa sus clases de layout y, si aplica, su aviso operativo. Estados y semántica: [Inventario § Lectura de disponibilidad](../functional/inventory.md#lectura-de-disponibilidad-inventory-availability-ssot-01).
- Enforcement: `frontend-http-access` (`F-http-outside-api`) — HTTP solo en carpetas `api/` o en la infraestructura oficial (`src/lib/`, `src/modules/lib/`); excepciones de infraestructura: lista cerrada con motivo en `architecture-rules.json` → `frontendHttpAccess.infrastructureFiles` (`F-http-stale-exception` si una entrada deja de existir o de hacer HTTP). La duplicación de endpoint entre dos services `api/` no tiene guard (resolver URLs compuestas sin falsos positivos no es fiable): se revisa en PR.

### Contratos públicos entre módulos (owner → subscriber)

- **Owner** = módulo dueño de la funcionalidad; **subscriber** = cualquier otro módulo que la consume.
- Un subscriber solo importa del owner archivos ubicados **directamente** en `modules/<owner>/[<área>/]facades/`. Nunca `api/`, services, `pages/`, `hooks/`, `components/`, `store/`, `types`, `utils/`, `constants/` ni barrels (`facades/index`). Aplica también a `import type` e `import()`.
- La facade expone la superficie mínima que los subscribers usan: objeto `<nombre>Facade` que delega al service existente (sin lógica nueva) y, cuando el contrato es UI o un hook, re-export nombrado del componente/hook (`export { SupplierSearchSelect } from "../components/SupplierSearchSelect"`). Los tipos públicos se re-exportan desde la misma facade.
- Antes de crear una facade, reutilizar/extender la del owner que ya cubre el concepto (p. ej. lecturas → `…LookupFacade`). Prohibido: facade duplicada, service proxy que solo renombra, `index.ts` que oculte el owner, mover al `shared` algo que tiene owner de dominio.
- Utilidades genéricas sin dominio (p. ej. descarga de archivos `src/lib/download.ts`) viven en `src/lib/`, no en un módulo de dominio.
- `modules/lib` y `modules/config` son shared (`architecture-rules.json` → `moduleBoundaries.sharedModules`); no dependen de módulos de dominio.
- Naming: [naming.md § Frontend](../architecture/naming.md#frontend). Enforcement: `frontend-subscriber-naming` (`F-subscriber-internal-import`, `F-subscriber-facade-naming`); la dirección de dependencias prohibidas entre pares la valida `module-boundaries`.
- CSS: un módulo nunca importa la hoja de estilos de otro módulo (`F-subscriber-css-import`). Un patrón visual compartido pertenece al Design System (`src/styles/`, CSS del componente en `src/components/zh/`); uno propio del consumidor lleva clases del consumidor. Prohibido copiar el bloque CSS para "resolver" el import. Una clase usada sin importar su hoja (depende de que otro chunk ya la cargó) es deuda, no reutilización.
- Fuera de alcance del guard: assets no-estilo (imágenes/fuentes) y rutas en `vi.mock()` (arnés de test). Un test de subscriber mockea la facade que su código consume.

---

## Permisos en UI (conveniencia — autorización real en backend)

Navegación 100% server-driven (`GET /api/v1/me/menu`). Único gate de página por rol permitido: `isAdminRole()` de `access/permissionUi.ts`. **Prohibido** `role === 'Admin'` ad-hoc o nuevas comparaciones de string. Contrato completo: [SECURITY.md#security--access-contract-v1--locked](../security/security.md#security--access-contract-v1--locked).

```typescript
import { isAdminRole } from '../../../access/permissionUi';

const isAdminUser = isAdminRole(user?.role);
if (!isAdminUser) return <NoAccessPage title={t('security.title')} />;
```

---

## ZH Form System

**Fuente visual:** `frontend/src/styles/design-tokens.css`, `zh-ui.css`, `page-template.css`. Componentes: `frontend/src/components/zh/ZHForm.tsx`.

### Reglas

- **No** formularios CSS ad-hoc (`.companies-form`, `.primary-btn`).
- **No** hardcodear colores; usar tokens (`--color-primary`, `--space-*`, etc.). **No** variables legacy `--zh-blue*`.
- **Sí** `PageShell`, `TableCard`, `Modal` como contenedores.

### Componentes mínimos

`ZHFormHeader`, `ZHMultiTenantHeader`, `ZHFormBody`, `ZHFormSection`, `ZHGrid`, `ZHField`, `ZHFormAlert`, `ZHFormActions`, `ZHToggle`, `ZHBtn`.

### Patrones

- Formulario completo (modal/wizard): `ZHFormHeader` → `ZHFormBody` → `ZHFormActions`.
- Catálogo (`PageShell` + `TableCard` + `.zh-form-tabs`): **no** duplicar `ZHFormHeader` si `PageShell` basta.
- Errores: `ZHFormAlert` / `hintType`.
- Patrón visual nuevo: extender `ZHForm.tsx` + `ZHForm.css` una vez.

### Formularios obligatorios

```tsx
import { ZHBtn, ZHField } from '../../../components/zh/ZHForm';

<ZHField label="RUC" required error={errors.ruc?.message}>
  <input className="zh-input" {...register('ruc')} />
</ZHField>
<ZHBtn variant="primary" size="md" type="submit">Guardar</ZHBtn>
```

---

## Design System — estándares únicos obligatorios

Para evitar fragmentación de UI, los siguientes patrones son **los únicos
permitidos** (componentes en `frontend/src/components/zh/ZHForm.tsx` salvo
indicación contraria). Cualquier alternativa equivalente queda **deprecada**
y debe migrarse al tocar el archivo.

| Necesidad | Estándar único | Deprecado |
|-----------|-----------------|-----------|
| Botón | `ZHBtn` (`variant` opcional, default `'secondary'`; `size?`; `icon?`; `expanded?` = modo disclosure, ver [Acción expandible](#acción-expandible-disclosure-zh-ds-disclosure-01)) | `<button className="zh-btn ...">` crudo — excepción única: `<Link>` de navegación estilizado como botón (`ZHBtn` solo renderiza `<button>`) |
| Campo de formulario | `ZHField` (`label?`, `required?`, `fieldError`/`error`, `hint`/`hintType`, `density?: 'default'\|'compact'`) | `.pf-field`/`.pf-field__*`/`.pf-label` (sin soporte) — usar `density="compact"` para grillas densas de líneas, nunca un segundo sistema |
| Badge / etiqueta de estado corta | `Badge` (`components/PageShell.tsx`; `label`, `variant: 'green'\|'gray'\|'red'\|'blue'\|'orange'`, `size?: 'md'`, `upper?`, resto de atributos de `<span>`) | `<span className="badge badge--...">` crudo |
| Grid de campos en formularios | `<ZHGrid cols={1\|2\|3}>` | `.pg-form-grid`, `.pg-form-grid--N` |
| Checkbox / switch (incluye tablas y matrices) | `ZHToggle` (`label`, `description`, `value`, `onChange`, `disabled?`) para configuración booleana con descripción; `ZhCheckbox` (`components/zh/inputs/`; `forwardRef`, compatible con RHF `register`, `label?`/`labelClassName?`; sin `label` renderiza solo el input) para selección de filas, filtros y opciones en línea | `.zh-inline-check`, `.companies-checkbox-label`, `.toggle`/`.toggle-ui`, `.md-page-check`, `<input type="checkbox">` crudo |
| Tamaño de íconos `material-symbols-outlined` | `.zh-icon-sm` (14px) / `.zh-icon-md` (16px) / `.zh-icon-lg` (18px) / `.zh-icon-xl` (32px) | `style={{ fontSize: N }}`, `.prd-icon-sm` |
| Header/footer de modal (`.zh-modal-overlay > .zh-modal`) | `ZHModal` (props `title`/`subtitle` para header, `footer` para acciones — ver [modal-standard.md](./modal-standard.md)) | headers/footers ad-hoc por archivo, `.md-modal*`, `ZHModalHeader` (**eliminado** — prohibido importarlo, ver modal-standard.md) |
| Tabs de formulario/catálogo | `ZHTabBar` (`components/zh/`; clases `.prd-tabs` en `zh-ui.css`; patrón responsive automático con tres pestañas, ver contrato abajo) | `.zh-form-tabs` |
| Listado tabular de registros (administrativo, transaccional, de detalle o dentro de un formulario) | `ZHDataTable` (`components/zh/ZHDataTable.tsx`; columnas tipadas, `rowKey`, `loading`, `emptyMessage`, paginación opcional, `showRowNumber`/`rowNumberOffset` para columna "N°" auxiliar (ZH-DATATABLE-ROW-NUMBER-01), `rowClassName` por fila, `tableClassName`/`cellClassName` para variantes ya documentadas de `zh-ui.css` (`table--compact`, `table--neutral`, `table--align-top`, `table--matrix`, `table--sticky-column`, `table--grid-rows`, `zh-table-cell--num`) — usa internamente `.table`/`.table-scroll`) — ZH-LISTING-STANDARD-01, ampliado a todo el frontend por ZH-LISTING-GLOBAL-STANDARD-06 | `<table className="table">` armada a mano por página; `.md-table`, `.md-table-wrap`, `.prd-table-wrap` (eliminada 15A). Excepciones documentadas: fila de alta inline sin entidad real, tabla editable compleja por celda/fila (edición inline con RHF, `useFieldArray`), preview técnico calculado en vivo dentro de un formulario activo, matriz dinámica con columnas data-driven, reporte composable con columnas libres por consumidor (`ReportPageTemplate`), o necesidad de `<tfoot>`/comportamiento que `ZHDataTable` no expone (ej. `JournalEntryDetailPage`) — documentar el motivo puntual en el código; no ampliar `ZHDataTable` para cubrirlos sin evaluar impacto en sus consumidores existentes |
| Bloque de "actividad reciente" | `.prd-activity__*` (`items-catalog.css`) | `.bod-activity__*` y equivalentes duplicados por módulo |
| Barra de filtros de listado | `ZHFilterBar` (`plain` cuando ya vive dentro de una card/listado: sin padding/fondo/borde) | `.sr-list-filters` y filas de filtros locales por módulo |
| Resumen label/valor de solo lectura de un documento (cabecera, totales) | `.zh-summary-grid` + `__label`/`__value` (`zh-ui.css` §31; `ZHMoneyValue` hereda la tipografía del valor) | `.sr-general-grid*`, `.pcn-summary-grid*` |
| Texto libre de solo lectura multilínea (motivo, observaciones) / "sin datos" dentro de una sección | `.zh-readonly-text` / `.zh-inline-empty` | `.sr-reason-readonly` / `.sr-lines-empty` |
| Fila de acciones dentro de una card "Acciones" | `.zh-form-actions-row .zh-form-actions-row--end .zh-form-actions-row--flush` | `.sr-draft-actions` |
| Error inline bajo un control de línea | `.zh-field-hint .zh-field-hint--error` | `.sr-lines-table__error` |
| Marca horizontal y error de pantallas de acceso (login, setup, AdminGlobalCore) | `.zh-auth-logo*` / `.zh-auth-error` (`zh-ui.css` §20; variante apilada: `.zh-auth-brand*`) | `.lp-brand*`, `.lp-error` |
| Estilos de componentes de documento electrónico (`components/zh/electronicDocuments/*`) | `.zh-edoc-*` en `components/zh/electronicDocuments/electronic-documents.css`, importado por cada componente | `.edm-*` del Monitor usados fuera de él |
| Input de texto simple | `ZhTextInput` (`components/zh/inputs/`; `type?: "text" \| "email" \| "password" \| "search" \| "tel" \| "url"`, default `"text"`) | `<input type="text">`, `type="email"` y `type="password"` crudos |
| Input numérico entero | `ZhNumberInput` (`components/zh/inputs/`) | `<input type="number">` crudo (además prohibido por el Estándar de Precisión Numérica) |
| Input decimal (montos/cantidades/precios) | `ZhDecimalInput` (`components/zh/inputs/`) | `<input type="number">`/`type="text"` con parseo manual |
| Input de fecha | `ZhDateInput` (`components/zh/inputs/`) | `<input type="date">` crudo |
| Input de teléfono | `ZhPhoneInput` (`components/zh/inputs/`) | `<input type="tel">` crudo |
| Select simple | `ZhSelect` (`components/zh/inputs/`) | `<select>` crudo |
| Textarea de notas/descripciones | `ZhTextarea` (`components/zh/inputs/`) | `<textarea>` crudo |
| Búsqueda/selección en catálogos grandes (single o multiple con chips) | `ZhSearchSelect<T>` (`components/zh/inputs/`; datasource local `options` o remoto `loadOptions` con debounce + `AbortSignal`, `maxResults` default 30, teclado, clear; `portal` opt-in, default `false`: monta la lista en `document.body` anclada al campo con `useAnchoredOverlayPosition` + `.zh-picker__dropdown--floating` para que `.table-scroll`/`.card` con overflow no la recorten — hoy solo el editor de asiento manual) — sin dominio; wrappers por dominio encima, p. ej. `SupplierSearchSelect` (`modules/masterData/components/`, buscador ÚNICO de proveedores registrados: BP con rol Proveedor por nombre/nombre comercial/RUC, `value` por id o fila, `activeOnly`; su única lógica remota vive en `masterData/utils/supplierSearch.ts`) — ZH-SUPPLIER-SEARCH-REUSABLE-01 / SINGLE-SOURCE-02 | `<select>` / `ZhSelect` con cientos o miles de `<option>`; buscadores por módulo que dupliquen debounce/teclado/chips; `SupplierPicker` y selectores de proveedor propios por módulo (**eliminados**) |
| Botón ícono | `ZHIconButton` (`components/zh/`) | `<button className="...">` con solo un ícono, implementaciones ad-hoc por módulo |
| KPI card | `ReportKpiCard` (`components/ReportPageTemplate.tsx`) | tarjetas de KPI custom por módulo |

Nota: `pf-badge`, `prd-status-badge`, `pg-kpi-badge`, `md-badge` **no** están deprecados — son variantes con semántica propia (status dot de 2 estados, tendencia de KPI) no consolidadas todavía en `Badge`. No copiar su patrón para casos nuevos que sí encajen en `Badge` (etiqueta simple con color semántico).

### Uso y mantenimiento de los estándares existentes

- `showRowNumber` muestra una columna auxiliar «N°» en listados principales donde
  ayude a ubicar registros. No usarla si la primera columna ya es un número funcional
  del negocio, ni en detalles/líneas de documento o previews técnicos. No representa el
  Id y debe mantenerse visualmente secundaria. Adoptarla en nuevas migraciones de
  listados principales salvo excepción justificada; las tablas manuales existentes
  se migran gradualmente, respetando las excepciones del estándar.
- No borrar CSS por prefijo sin verificar consumidores TSX reales.
- No usar inline styles estáticos (`style={{...}}`); la excepción son valores
  dinámicos (dimensiones calculadas, transforms, colores de datos).
- Mantener la apertura en nueva pestaña cuando el flujo existente lo requiera;
  no cambiar `target="_blank"` sin aprobación.
- No modificar flujos auth/session sin auditoría; `authRefreshManager` y
  `fullLogout()` son las puertas únicas de entrada/salida de sesión.

### Agrupación semántica y densidad controlada de tablas (ZH-DS-TABLE-DENSITY-01)

Estándar para listados de `ZHDataTable` nuevos o que se mejoren en cualquier módulo. No obliga a
migrar pantallas existentes; se aplica al tocarlas por una mejora propia.

- **Agrupar por significado.** Cuando reduzca el ancho sin perjudicar la comprensión, varios campos
  relacionados comparten una columna (p. ej. número y tipo; contraparte y empresa; fechas e intentos).
  Los metadatos que acompañan a un dato principal no llevan columna propia.
- **Jerarquía principal/secundaria.** Cada celda agrupada tiene una línea principal y, como máximo
  por regla general, una secundaria: bloques en línea propia con `ZHDataValue` (principal) y
  `ZHDataValue variant="muted"` (secundaria); `variant="code"` para claves e identificadores. Los
  estados usan `Badge`; las acciones, `ZHIconButton`/`ZHBtn`. El encabezado nombra lo agrupado
  (p. ej. «Cliente / Proveedor · Empresa») y la secundaria se autoexplica cuando no es obvia
  (p. ej. «Intentos: 5»).
- **Visibles siempre:** estado, incidencia o último mensaje relevante y la acción de abrir el detalle
  (con teclado y nombre accesible propio). Las filas no se convierten en tarjetas.
- **Información completa accesible.** Una abreviatura (clave de acceso, mensaje en una línea) exige
  un camino alternativo sin hover: detalle/ficha del registro o acción de copiar. Ningún dato queda
  disponible solo en `title`.
- **Densidad.** Preferir filas compactas y legibles con las variantes documentadas
  `table--compact` y `table--align-top` (celdas de dos líneas alineadas arriba). No hay máximo
  rígido de columnas ni de altura de fila.
- **Responsive y accesibilidad.** La página nunca desborda horizontalmente: la tabla se desplaza
  dentro de `.table-scroll`, con la acción de detalle entre las primeras columnas. Se conservan
  `rowKey`, `showRowNumber`, paginación, navegación por teclado y nombres accesibles.
- **Sin paralelos.** Reutilizar `ZHDataTable` y estas primitivas; no crear tablas, adaptadores,
  componentes de celda ni CSS local de densidad.
- **Excepciones:** tablas financieras y contables, Kardex, matrices y cualquier listado cuyo valor
  sea comparar columnas horizontalmente (importes, cantidades, saldos, períodos) conservan una
  columna por dato. La excepción se comenta en el consumidor. Excepción acotada aprobada por el
  propietario: la columna Existencias del Reporte de stock agrupa Física, Reserva y Disponible con
  divisiones internas alineadas a una cabecera común (mismo fondo que las demás cabeceras, título
  con separador inferior y separadores verticales solo en los bordes exteriores del grupo)
  ([Inventario](../functional/inventory.md#reporte-de-stock-actual-inventory-availability-ssot-06));
  no autoriza agrupar cantidades en otros listados.

Referencia: tabla Documentos del Monitor SRI
([contrato](#monitor-de-documentos-electrónicos-sri-sri-monitor-ux-01)).

### Resaltado de fila al pasar el cursor (ZH-DS-ROW-HOVER-01)

Obligatorio en toda tabla de datos nueva o modificada, también si sus filas se maquetan con CSS Grid. Las
tablas históricas se adaptan al modificarlas; no exige una migración masiva.

- **Mecanismo único:** `.table` (y por tanto `ZHDataTable`) lo incluye en `zh-ui.css` con
  `--color-surface-hover`. Si las filas usan CSS Grid, se añade `table--grid-rows`, que pinta la fila completa,
  incluido el espacio entre columnas. Prohibido redefinir el resaltado por módulo, con otro color o con opacidad.
- **Alcance:** se resalta toda la fila lógica en consulta, con todos sus grupos y su detalle si está abierto. Una
  tabla anidada resalta solo la fila señalada.
- **Prioridad:** el resaltado no altera el contenido ni los separadores. En las tablas con `table--grid-rows`,
  los fondos de edición, selección, error y deshabilitado prevalecen sobre él; el estado se declara en la fila con
  un selector más específico (la selección oficial, `.zh-datatable-row--selected`, ya está cubierta).
- **Cursor de mano** solo en filas o elementos realmente clicables (`onRowClick` de `ZHDataTable`). El resaltado
  por sí mismo no indica que la fila sea clicable.

Referencia: [Presentaciones y empaques](../functional/items.md#5-variantes-empaques-y-conversiones).

### Incidencias flotantes de linea (ZH-DS-LINE-ISSUES-01)

Componente unico: `ZHLineIssuesTag`, exportado por `components/zh/notices`. Compone
`ZHNoticeBadge`, `ZHNoticePopover` anclado, `ZHNoticeList` y `ZHBtn`; el posicionamiento
pertenece a `useAnchoredOverlayPosition`. No contiene reglas de Compras ni otros dominios.

- Usar para incidencias pendientes de una linea editable: una sola etiqueta sobre el borde
  superior, sin franja propia, visible con el detalle expandido o colapsado. Sin incidencias
  no renderiza; los estados correctos (`success`) quedan excluidos de etiqueta, contador y panel.
- El consumidor entrega `issues: NoticeVM[]` ordenadas por su prioridad de negocio, con sus
  acciones correctivas. La primera determina severidad y texto principal. `label(primary,
  additionalCount)` y `title(count)` aportan textos localizados; el contador representa las
  incidencias adicionales. El DS no clasifica, ordena ni inventa acciones.
- El contenedor de linea debe ser relativo y permitir overflow visible. `.zh-line-issues`
  gobierna anclaje, fondo opaco y truncamiento; el consumidor reserva espacio entre lineas y
  sobre su cabecera para la mitad exterior/interior de la etiqueta, sin introducir una franja.
- Apertura por click, Enter o Espacio, sin hover. Disclosure con `aria-expanded` y dialogo
  etiquetado; apertura de teclado lleva foco a la primera accion. Escape cierra y devuelve foco;
  click exterior o segundo click cierran. Una accion ejecuta el callback, cierra y devuelve foco.
- Portal y posicionamiento automatico arriba/abajo, limites del viewport, cuerpo con scroll,
  seguimiento de scroll interno/documento, resize, ResizeObserver y visualViewport movil.
- El slot opcional `children` admite detalles compartidos como `ZHCodeConflicts compact`, sin
  insertar alertas adicionales. La apertura por teclado considera botones y enlaces como acciones.
- No usar para estados correctos, estado general del documento, errores de campo (usar `ZHField`),
  avisos de pagina (`ZHPageNotice`), ayuda (`ZHFieldHelp`) ni reemplazar validacion de dominio.

Consumidor vigente: Compras, con adaptador minimo para traducciones. Ventas, Gastos y otros
modulos no se migran en esta entrega. No existen versiones locales del comportamiento o estilo.

### ZH Visual Discipline (principio)

> **ZH tiene la misma disciplina visual de escalas que Tailwind, pero utiliza un Design System propio especializado para ERP.** No se instala Tailwind ni una segunda arquitectura de estilos.

```text
Primitive tokens → Semantic tokens → Contracts → ZH Components → ERP Patterns → Modules
```

- **Escalas oficiales** (`design-tokens.css`, cabecera documenta cada capa): color neutral, estados (soft/border/strong), tipografía (tamaños/pesos), spacing, radius (+ contrato control/card/modal), shadow (xs/sm/md/overlay), border, surface, motion (fast/normal/slow + easing), densidad (default/compact) y foco (contrato único).
- **Regla:** los módulos **no inventan** colores, spacing, radius, sombras, motion, foco, estilo de estados ni presentación numérica cuando existe un contrato compartido; consumen tokens **semánticos** (nunca primitivas `--color-neutral-N`/`--color-white`) o componentes ZH.
- **Consumidores existentes:** los nuevos desarrollos usan los contratos oficiales; las pantallas existentes se migran solo con tarea autorizada o cuando ya se están modificando. Sin migración masiva.

### Patrones visuales ERP (ZH-DS-ERP-PATTERNS-01)

Solo presentación: ningún patrón formatea, redondea ni decide decimales (eso es `formatDecimalDisplay` + `PrecisionPolicy`). El detalle de cada contrato está comentado junto a su CSS.

| Concepto ERP | Usar | Notas |
|---|---|---|
| Número operativo (contrato base) | `ZHMoneyValue` / `ZHNumberValue`; texto suelto: `.zh-num`; celda: `cellClassName: "zh-table-cell--num"` | Cifras tabulares, Inter (no mono), nowrap, color body |
| Dinero | `ZHMoneyValue` + `emphasis` | `default` línea · `muted` secundario · `strong` subtotal · `total` · `grand`. Negativo `$-5.00` **sin** color por signo (no hay regla de producto); `--zero` se atenúa solo en `default`/`muted` |
| Cantidad | `ZHNumberValue precision=… suffix={uom}` | Mismo contrato base; UOM en `__suffix` |
| Porcentaje (IVA, ICE, retención, descuento, margen) | `ZHNumberValue suffix="%"` | Único contrato; sin componente propio |
| Código inline (SKU, barcode, proveedor, interno) | `.zh-code-value.zh-code-value--inline` ≡ `ZHDataValue variant="code"` | Mono 12px secondary — discreto en tablas densas |
| Número de documento / secuencia | `.zh-code-value.zh-code-value--document` | Mono 13px primary, nowrap |
| Código SRI / tributario / clave técnica | `.zh-code-value.zh-code-value--chip` | Pastilla; solo donde separar el código aporta |
| Código contable + descripción | `.zh-account-ref` > `__code` + `__name` | Código inline, descripción principal; la jerarquía contable sigue en la pantalla |
| Estado de documento | `Badge` | Fondo `--*-soft`, borde `--*-border`, texto `--*-strong` |
| Estado de entidad/maestro | `.zh-status--*` (con punto) | Misma escala soft/border/strong |
| KPI | `ReportKpiCard` (`.pg-kpi`) | label · valor tabular · unidad · delta (`--*-strong`) · `Badge` · ícono opcional; denso |
| Tabla densa | `ZHDataTable` / `.table` | Ver contrato en `zh-ui.css` §10: header overline, body 13px, num/código/estado/acciones (`zh-table-cell--actions`), `tfoot` totales, `.zh-datatable-row--selected` |
| Sección de formulario | `ZHCard` (`.card`) / `.pg-section` / `.pf-card` | Mismo contrato visual; descripción `.zh-section-description`; acciones `.zh-form-actions` |
| Acciones | `ZHBtn` primary · secondary · ghost · destructive; icon-only `ZHIconButton` | Una sola primaria por zona; disabled `--opacity-disabled` |
| Loading / empty / sin resultados / error | `LoadingState` / `EmptyState` / `EmptyState` (texto de filtro) / `ErrorState`; en tabla `.zh-table-empty` | Sin familias paralelas |
| Notice / ayuda | `ZHFormAlert`/`ZHPageNotice` (`.zh-form-alert--*`), `zh-notice`, `zh-help` | Escala soft/border/strong; popovers con `--shadow-md` |
| Conflictos de códigos | `ZHCodeConflicts` (sobre `ZHFormAlert` + `ZHLinkButton`) | Código, propietario y «Ver ítem» en otra pestaña; sin consulta ni validación propias ([Ítems](../functional/items.md#2-identidad-y-unicidad)) |

**Mapeo canónico estado → familia** (derivado del uso real; los módulos conservan sus mapas — no se migraron):

| Familia de estados | neutral | info | success | warning | error |
|---|---|---|---|---|---|
| Ciclo de vida del documento | — | `Processing`, `PartiallyPaid` | `Confirmed`, `Authorized`, `Executed`, `Paid`, `Fulfilled`, `Processed` | `Draft`, `Pending` | `Cancelled`, `Reversed`, `Rejected`, `Failed` |
| Estado electrónico SRI | `Pending`, `Discarded`, `Annulled` | `Processing` | `Authorized` | `RequiresReconciliation`, `AnnulmentPending` | `Rejected` |

`attention` existe solo en notices (`.zh-form-alert--attention`); `Badge` no tiene esa variante. Desvíos detectados respecto del mapeo (deuda, no se tocan): `ExpenseDocumentStatusBadge` `Draft`→gray; `adjustmentStatusBadge` `Cancelled`→gray; `cashFundingRequestStatus` `Cancelled`→neutral; `purchaseReceptionLabels` `PENDING`→neutral.

#### Tamaños y alineación de botones (ZH-DS-BUTTON-SIZING-01)

`ZHBtn` tiene una sola escala de tamaños, definida por tokens `--density-control-height*` (`design-tokens.css`) y aplicada en `.zh-btn` / `.zh-btn--{md,sm,xs}` (`zh-ui.css`). El tamaño se elige por **contexto**, no por pantalla:

| Contexto | `size` | Altura | Uso |
|---|---|---|---|
| Formularios, modales, drawers, barras de acciones de página | *(omitido — estándar)* | 36px | Todas las acciones del grupo (primaria, secundaria, ghost, disclosure) con el mismo tamaño |
| Barras densas / toolbars secundarias | `md` | 32px | Acciones agrupadas fuera de un formulario |
| Filas de tabla, líneas de documento, controles inline | `sm` (o `xs` en celdas muy densas) | 26px / 24px | Acciones por fila; `ZHIconButton` para icon-only |

- **Un tamaño por grupo:** los botones de un mismo grupo de acciones (p. ej. el pie de un modal) comparten tamaño; nunca mezclar `sm` con estándar en un pie.
- **Altura y alineación:** cada tamaño fija altura y `min-height` iguales, con contenido centrado (`inline-flex`, `align-items: center`), separación ícono↔etiqueta↔chevrón de 6px y ícono/chevrón a `1.15em` sin alterar la altura. En `.zh-modal-footer`/`.zh-drawer-footer` la altura pasa a ser mínima: una etiqueta que envuelve hace crecer el botón y sus hermanos lo igualan (flex stretch); en móvil (≤640px) cada botón ocupa el ancho completo con la misma altura.
- **Separación entre controles:** la da el contenedor (`gap: var(--space-3)` en pies de modal/drawer); no márgenes por botón.
- **Estados:** jerarquía primaria/secundaria/ghost/destructive, hover, foco (`:focus-visible` global), disabled y `expanded` (disclosure) no cambian la altura ni el ancho del borde — solo color/rotación del chevrón.
- **Prohibido:** CSS local que redefina `height`/`padding`/`font-size` de `.zh-btn` por módulo.
- **Adopción:** validado en el pie de `PurchaseLineBreakdownModal` (Conciliación · Cancelar · Aplicar desglose, todos estándar). Los demás pies se ajustan al tocar el archivo.

#### Acción expandible (disclosure, ZH-DS-DISCLOSURE-01)

Toda acción que muestra/oculta un panel («Ver/Ocultar detalle», «Ver diferencias», «Conciliación», «Impuestos», «Historial» y equivalentes) debe leerse como acción, nunca como texto informativo. Patrón único: `ZHBtn` con `expanded`:

```tsx
<ZHBtn type="button" variant="secondary" icon="compare_arrows"
  expanded={open} aria-controls="panel-id" onClick={() => setOpen(v => !v)}>
  Conciliación (2)
</ZHBtn>
{open && <div id="panel-id">…</div>}
```

- **Visual:** `variant="secondary"` (superficie + borde identificable), ícono opcional a la izquierda, chevrón `expand_more` a la derecha que rota 180° al expandir (`.zh-btn--disclosure` en `zh-ui.css`); hover/focus/disabled heredados de `.zh-btn`. No usar `ghost` ni texto plano para disclosures.
- **Accesibilidad:** `<button>` nativo (Enter/Espacio), `aria-expanded` emitido por el componente, `aria-controls` al id del panel; ícono y chevrón `aria-hidden`, la etiqueta es el nombre accesible.
- **Prohibido:** componentes o CSS locales de toggle/disclosure; pasar `aria-expanded` a mano junto con `expanded`.
- **Adopción:** aplicado al control de conciliación del modal de desglose de Compras (`PurchaseLineBreakdownModal`); los demás disclosures se migran al tocar el archivo.

### Contrato de error accesible de `ZHField` e inputs oficiales

Dentro de un `<ZHField>` con `fieldError`/`error`, los inputs oficiales (`ZhTextInput`, `ZhSelect`, `ZhTextarea`, `ZhNumberInput`, `ZhDecimalInput`, `ZhCurrencyInput`, `ZhDateInput`, `ZhDateTimeInput`, `ZhPhoneInput`, `ZhCheckbox`) reciben automáticamente `aria-invalid="true"` y `aria-describedby` hacia el mensaje visible (id generado con `useId`, contexto en `components/zh/zhFieldContext.ts`). No cambia el estilo (`.zh-field--error`), el texto ni la estructura. Un `aria-invalid`/`aria-describedby` explícito del consumidor tiene prioridad y su `aria-describedby` se conserva (se concatena). Fuera de un `ZHField`, o sin error, no se añade nada.

### Excepciones permitidas al uso de componentes ZH de input

Los siguientes casos **no** requieren envolver el control en un componente ZH — son
HTML nativo o infraestructura especializada ya cubierta por otras reglas:

- `type="radio"` (patrón `.zh-radio-*`, sin componente), `type="file"`, `type="color"`. `email`, `password`, `search` y `checkbox` **ya tienen componente** (`ZhTextInput type=…`, `ZhCheckbox`) y solo quedan crudos como excepción documentada con motivo en `design-system.json` (`nativeControlAllowances`: Ítems FROZEN, Compras CLOSED, formularios de Auth/AdminCore y buscadores/selectores especializados) — el guardrail `F-04-native-*`/`F-04-tabs-manual` impide añadir nuevos.
- Scanner / autocomplete / picker especializado (ej. `ZhWarehouseSelector`, `CustomerPicker`, `SupplierSearchSelect`)
- Tablas editables (celdas con edición inline tienen su propio patrón, no el de formulario)
- Módulos SRI crítico, IAM/permisos, stock/logística crítica — cuando el control tiene semántica de negocio que un input ZH genérico no captura (documentar el motivo puntual en el propio código, no asumir la excepción por el nombre del módulo)

### Reutilización obligatoria — auditoría previa a crear UI

Antes de escribir código de UI para cualquier pantalla, formulario, modal, wizard,
dashboard o componente nuevo, es **obligatorio** seguir este orden y dejar constancia
explícita de haberlo hecho (ver "Regla para IA" abajo):

1. **Revisar la infraestructura existente** — ¿ya existe un componente oficial que
   resuelve el caso? (tabla de arriba + `ZHModal`, `ZHDrawer`, `ZHCard`, `PageShell`,
   `ErpPageTemplate`, `ReportPageTemplate`, `EmptyState`, `LoadingState`, `ErrorState`,
   `TableCard`). Si existe, se reutiliza — no se reimplementa.
2. **Revisar pantallas similares** de otros módulos (Ventas, Compras, Inventario,
   Master Data, Contabilidad, Caja, Logística) — un problema equivalente debe resolverse
   con la misma estructura visual, no una nueva.
3. **Extender antes que duplicar**: si el componente existente cubre ~90-95% del caso,
   se le agrega una prop/variante (ej. `ZHField` → `density="compact"`). **Prohibido**
   crear un componente paralelo (`CompactField`) para evitar tocar el oficial.
4. **Crear un componente nuevo** solo si: (a) representa un patrón realmente nuevo,
   (b) es reutilizable en varios módulos, y (c) no puede resolverse extendiendo uno
   existente. Requiere justificación explícita de las tres condiciones.
5. **Patrón de un solo módulo** (ej. `PurchasesInvoiceTotals`, `InventoryMovementTimeline`,
   `AccountingVoucherSummary`) permanece dentro de `modules/{dominio}/` — no entra al
   Design System aunque esté bien construido.

**Orden de prioridad obligatorio** (nunca al revés): Design System → Templates
oficiales (`ErpPageTemplate`/`ReportPageTemplate`) → Componentes compartidos →
Extender un componente existente → Crear componente nuevo (justificado) → CSS
específico del módulo.

**Prohibido**: botones/campos/modales/badges alternativos a los de la tabla; copiar
JSX entre pantallas en vez de reutilizar el componente; duplicar layouts existentes;
introducir estilos nuevos cuando ya existe un patrón equivalente. En concreto, queda
prohibido crear: otro input de texto/número/decimal/fecha/teléfono custom, otro select
custom, otro textarea custom, otro botón ícono, otro badge, otro KPI card, o CSS local
que reimplemente un estilo ya definido en `zh-ui.css`. CSS local solo se permite para
layout específico del módulo, composición de pantalla, o reglas de dominio visual que
no existan en el Design System. Si falta una capacidad visual común, no se crea dentro
del módulo — se propone primero como extensión del Design System (`zh-ui.css` o
`components/zh/` según corresponda).

**Regla para IA (obligatoria)**: antes de escribir código de UI, indicar explícitamente
en la respuesta — (1) qué plantillas oficiales se revisaron, (2) qué componentes
existentes se reutilizarán, (3) qué se extenderá y cómo (si aplica), (4) justificación
técnica de cualquier componente nuevo, (5) confirmación de que no existe un componente
equivalente. Sin esta auditoría, la implementación se considera incompleta.

### Enforcement (F-04)

`npm run architecture:design-system` (`tools/architecture/check-design-system.mjs`,
incluido en `npm run architecture:check` / CI) detecta los patrones deprecados
de la tabla anterior en `frontend/src/modules/**`, `frontend/src/pages/**`,
`frontend/src/templates/**` y `frontend/src/components/**` (incluye `F-04-btn`,
`F-04-badge` y `F-04-pf-field` para los estándares de botón/badge/campo agregados
en la Fase 3B), además de `F-04-color` (hex fuera de `design-tokens.css`) y
`F-04-token` (`var(--x)` no definido en `design-tokens.css`) sobre todo
`frontend/src/**/*.css`. ZH Visual Discipline agrega, también sobre todo CSS salvo
`design-tokens.css` y sin contar comentarios: `F-04-primitive` (primitiva de color
`--color-neutral-N`/`--color-white` fuera de la capa de tokens), `F-04-rgb` (`rgb()`/`rgba()`
literal) y `F-04-motion` (duración literal en `transition`/`animation`; exentos bucles
`infinite` y el reset `0.01ms` de reduced-motion). La deuda histórica de estas tres reglas se
congela por conteo en `config/design-system.json#cssLiteralAllowances` (ratchet: más
literales → falla; menos → falla hasta bajar el allowance). **Solo documentado, sin guard**
(señal no robusta): font-size fuera de escala (los íconos usan su propia escala), radius en px
(círculos/barras legítimas), ausencia de resaltado de fila (ZH-DS-ROW-HOVER-01; sus colores sí los cubren
`F-04-color`, `F-04-primitive` y `F-04-rgb`), `z-index` (no existe contrato de capas) y sombras con `color-mix`
literal. El mapeo estado → familia es una guía visual, **no** se impone por guard.
Código legacy permitido temporalmente vía
`tools/architecture/architecture-grandfather.json#designSystemGrandfathered`
(`{file, rules}`); archivos/reglas no listados allí bloquean el PR. Además: `F-04-pf-table` (clase y selector
`.pf-table` retirados), `F-04-tabs-manual` y `F-04-native-select/-textarea/-input/-checkbox` (controles nativos
con equivalente oficial; excepciones por archivo en `config/design-system.json#nativeControlAllowances`, con
conteo exacto y motivo, solo pueden bajar) y `F-04-css-reach` (`npm run architecture:css-deps`; línea base vacía
en `config/css-reachability.json`: una pantalla debe cargar por sí sola las hojas de sus clases). Las tablas
editables de varias columnas se envuelven en `.table-scroll` para no desbordar el documento en móvil. Detalle de
reglas: [`pr-rules-catalog.md#f-04`](../architecture/pr-rules-catalog.md#f-04--design-system-único-ui).

### Alineación de datos numéricos (F-05 / NUM-001)

Todo dato numérico (montos, cantidades, porcentajes, stock, impuestos, totales, secuenciales, valores calculados) se alinea a la **derecha** en inputs, tablas, cards, KPIs, labels, dashboards, reportes y cualquier componente reutilizable — nunca centrado ni a la izquierda, salvo excepción documentada y aprobada por arquitectura. Si un componente base no lo soporta, se corrige el componente, nunca una excepción local. Detalle completo, ejemplos y excepciones: [`pr-rules-catalog.md#f-05`](../architecture/pr-rules-catalog.md#f-05--alineación-de-datos-numéricos-num-001).

### Presentación numérica read-only con precisión semántica (ZH-DESIGN-SYSTEM-PRECISION-02)

La pantalla declara **qué** representa el dato; el Design System decide **cómo** mostrarlo; dominio/aplicación deciden **cómo** calcularlo. Una sola cadena, sin caminos paralelos:

| Capa | Pieza única | Responsabilidad |
|------|-------------|-----------------|
| Origen | `EffectivePrecisionPolicyDto` (backend) | ÚNICA respuesta de precisión: 7 configurables por empresa, 4 fijos del sistema (`FiscalPrecision`) y contractuales fijos de dominio (`WarehousePrecision`, `ItemPrecision`), los mismos que usa la columna física |
| Semántica | `PrecisionKind` (`lib/config/precisionPolicy.config.ts`) | `money`, `tax`, `accounting`, `salesUnitPrice`, `purchaseUnitPrice`, `unitCost`, `averageCost`, `quantity`, `percentage`, `fiscalPercentage`, `conversionFactor`, `warehouseCapacity`, `packagingWeight`, `costAllocation`, `exactAmount`, `baseQuantity` (exactas: máximo publicado, mínimo de presentación; ADR-053 §20/§21) |
| Precisión | `resolvePrecisionDecimals` + PrecisionPolicy de la empresa (React: `usePrecisionDecimals`) | semántica → decimales; único mapa `PRECISION_FIELD_BY_KIND` |
| Formato | `formatDecimalDisplay` (`lib/sanitizers.ts`); semánticas exactas: `formatDecimalRangeDisplay`; regla única por semántica `formatSemanticDecimalDisplay` (texto: `usePrecisionFormatter(kind)`) | redondeo Decimal.js `ROUND_HALF_UP`, punto decimal; `locale` explícito solo cambia separadores/agrupación |
| Presentación | `ZHMoneyValue` (con símbolo) / `ZHNumberValue` (sin símbolo; `prefix`/`suffix` opcionales, p. ej. `suffix="%"`) | prop `precision`; `value` número o texto `ExactDecimal`; `null`/`undefined` → `—`; cero con escala; signo visible; `align` end y `tabular-nums` por defecto |
| Layout | `ZHDataTable`, `ReportKpiCard`, `ZHInfoRow` | alojan el nodo de presentación; **nunca** conocen ni resuelven precisión |

Reglas:

- **Cantidades en unidad base (ADR-053 §21).** El cliente nunca multiplica ni divide por el factor de conversión: la cantidad base, el costo por unidad base y la forma de guardado los entrega el servidor (cálculo de Ventas/Pedidos, vistas previas de Compras y Ajustes). Sin presentación (factor 1) la cantidad base es la propia cantidad capturada. Las cantidades exactas (`DecimalText`) se comparan, suman o toman en valor absoluto solo con `compareDecimal`, `sumDecimals` y `absDecimal` de `lib/sanitizers.ts`, y se presentan con la semántica `baseQuantity`.
- **`percentage` ≠ `fiscalPercentage`.** `percentage` = porcentajes operativos configurables por empresa (descuentos, márgenes, reglas). `fiscalPercentage` = porcentajes fiscales de escala FIJA del sistema (p. ej. % de retención SRI), leídos de `FiscalPrecision.Percentage` vía `fiscalPercentageDecimals`; el backend rechaza en validación valores con más escala en vez de redondearlos en silencio.
- **Semántica ≠ símbolo.** `PrecisionKind` define la escala; el componente define la apariencia. El mismo `precision="averageCost"` se usa en `ZHMoneyValue` (con `$`) o en `ZHNumberValue` (columna sin símbolo) y resuelve los mismos decimales. Prohibido crear un kind por apariencia.
- **Tablas:** columna numérica = `align: "right"` (header + celda) + `render` que devuelve `ZHNumberValue`/`ZHMoneyValue` con `precision`. Sin celda numérica propia, sin `text-align` por módulo.
- **KPI:** `ReportKpiCard value={<ZHNumberValue … precision="…" />}`; el valor hereda la tipografía/tono de la tarjeta. Un `string` sigue siendo válido.
- **Label + valor:** `ZHInfoRow label={…} value={<ZHMoneyValue … precision="…" />}`; el label nunca conoce la precisión.
- **Inputs:** `ZhDecimalInput`/`ZhCurrencyInput` exigen `precision` (única API; sin `decimals` público ni default). El input normaliza coma/paste a punto canónico y redondea con el mismo motor; entrar y salir sin editar no reescribe el valor ni emite `onChange`.
- **Commit de negocio (`ZhDecimalInput.onValueCommit`):** `onBlur` es foco/touched/validación y se llama siempre; el dato se confirma con `onValueCommit(value: string)`, que el input emite una sola vez y SOLO tras edición real (teclado, borrado, paste, coma), con el texto canónico final. No se emite por foco/blur sin editar, por un `value` controlado nuevo ni por un cambio de policy — tampoco cuando el dato guardado tiene más escala que la visible (p. ej. 12.34567 mostrado 12.3457). Consumidores nuevos: no usar `onBlur` como commit indiscriminado ni inferir edición comparando el valor redondeado con el persistido.
- **Reactividad a la policy:** los valores read-only (`ZHMoneyValue`/`ZHNumberValue`, o `usePrecisionDecimals` + `formatDecimalDisplay` en textos compuestos) se re-renderizan al instante. Un input montado **no reescribe su texto** sin edición; la nueva escala gobierna el teclado y el blur de la siguiente edición. El cambio de empresa remonta el árbol mediante el gating de `SessionBootstrap`.
- **Prohibido:** `decimals` (no existe en la API pública), lecturas directas de la policy para presentación, literales `2/4/6` como escala, `toFixed`/`Intl.NumberFormat`/formatters por módulo, tabla o KPI. `usePrecisionDecimals` + `formatDecimalDisplay`/`formatMoney(x, decimals)` solo cuando el destino exige un `string` (texto compuesto, atributos, mensajes), nunca para evitar un componente de presentación disponible. Una utilidad pura recibe la escala (o la policy vía `usePrecisionPolicy`, resuelta con `resolvePrecisionDecimals`) desde su caller React.
- **Precisión de cálculo ≠ presentación monetaria (ADR-053 §20):** `exactAmount` presenta los importes exactos de línea de venta (componentes de cálculo comercial de Facturación y Pedidos). Su escala (`exactAmountDecimals` = `FiscalPrecision.ExactAmount`, publicada por backend) es un **máximo**: el valor se muestra con sus decimales significativos, sin redondear a la escala monetaria ni rellenar con ceros, y como mínimo con `moneyDecimals` (`EXACT_PRECISION_MINIMUM_FIELD`, `resolvePrecisionMinimumDecimals`): 0.36522 → `0.36522`, 5.6 → `5.60`. Los totales del documento y todo importe monetario siguen con `money`/`tax`. Los exactos llegan como texto decimal (`DecimalText`, contrato `ExactDecimal`) y `ZHMoneyValue`/`formatDecimalDisplay`/`formatDecimalRangeDisplay` los formatean con Decimal.js desde el texto, sin pasar por `number`. El cliente **nunca** suma importes exactos de línea para obtener totales o desgloses: la factura en consulta usa `totalWithoutTaxes` y `taxSummary` (declarados) del backend.
- **Contrato fijo (ZH-DESIGN-SYSTEM-PRECISION-06):** un dato cuya escala no es configurable por empresa (p. ej. capacidad de bodega `numeric(18,4)`, peso de empaque `numeric(10,3)`) NO se resuelve en frontend: su escala es una constante de dominio backend (usada también por la columna EF), se expone en `EffectivePrecisionPolicyDto` y se declara como `PrecisionKind` (`warehouseCapacity`, `packagingWeight`). Nunca una constante frontend ni un kind por apariencia/unidad.

### Importes fiscales: autoridad del servidor (ADR-053)

El frontend no calcula importes fiscales (bases, descuentos declarados, impuestos, totales). Los obtiene del backend con `useServerCalculation` (`src/hooks`): pausa de edición, sin solicitudes repetidas y sin mostrar resultados obsoletos ni respuestas fuera de orden; sin resultado vigente los importes se muestran vacíos. Los documentos consultados muestran sus importes persistidos. Detalle: [ADR-053 §18](../decisions/ADR-053-sales-fiscal-calculation-engine.md#18-etapa-7-productos-pricing-buscador-y-frontend-2026-12-01).

Los precios por presentación de Ventas y Pedidos llegan del servidor (`presentationUnitPrice`), incluido el
repricing por cambio de cliente: el cliente no multiplica ni divide precios por factores. Ventas bloquea la
emisión durante la resolución de precios y descarta una respuesta si cambió el cliente, la factura o la línea
(incluido su precio manual). Las altas concurrentes de productos conservan claves de línea distintas.
El precio resuelto y su metadata de lista siguen procediendo de Pricing; los cambios de presentación de Pedidos
conservan el precio de origen según [su contrato](../functional/sales-orders.md#4-reglas-de-línea-y-cálculo).

### Precision guard (F-PREC — ZH-DESIGN-SYSTEM-PRECISION-05/06)

Ruta ÚNICA de precisión (06): Backend SSOT → `EffectivePrecisionPolicyDto` → `PrecisionPolicy` → `PrecisionKind` → `resolvePrecisionDecimals` → Design System → consumidor. TypeScript la impone en la API (`precision` obligatorio en `ZHMoneyValue`/`ZHNumberValue`/`ZhDecimalInput`/`ZhCurrencyInput`/`ZHPromptModal type="decimal"`; formatters con escala obligatoria; sin `decimals` público ni default 2). `architecture:check` incluye `frontend-precision` (`tools/architecture/check-frontend-precision.mjs`), que bloquea en código productivo de `frontend/src`:

- componente numérico sin `precision` (F-PREC-implicit-value) y cualquier `decimals` en JSX (F-PREC-decimals);
- `formatMoney(x)`/`formatMoneyWithSymbol(x)` sin escala (F-PREC-implicit-format);
- `toFixed`/`Intl.NumberFormat` locales (F-PREC-toFixed, F-PREC-intl);
- `getPrecisionPolicy()`/`getPrecisionPolicySnapshot()` directos (F-PREC-policy-read): presentación con `precision`/`usePrecisionDecimals`; utilidades puras con la escala o la policy (`usePrecisionPolicy`) entregada por su caller;
- una segunda tabla semántica → campo `…Decimals` (F-PREC-alt-mapping): el único mapeo es `PRECISION_FIELD_BY_KIND`.

Sin deuda legacy tolerada (no hay grandfather de precisión). **Excepción legítima** — solo si NO decide presentación de negocio (cálculo, métrica técnica, payload externo): `tools/architecture/config/frontend-precision.json` → `exceptions` con archivo, regla, conteo exacto y `reason`; nunca wildcard ni carpeta completa. Fuera de alcance: tests, `src/test/**`, internos del Design System (`components/zh/**`) y la infraestructura de precisión (`lib/sanitizers.ts`, `precisionPolicy.config.ts`, `usePrecisionPolicy.ts`).

Un contrato de escala nuevo se agrega en este orden: constante de dominio backend (usada por la columna) → campo de `EffectivePrecisionPolicyDto` → campo de `PrecisionPolicy` + `PrecisionKind` + fila de `PRECISION_FIELD_BY_KIND` → consumidores con `precision`.

### Excepción: barra de guardado de página completa

`.pg-actions-bar` (con `.pg-actions-info` + `.pg-actions-buttons`) se
**mantiene** para barras de guardado a nivel de página completa que incluyen
texto informativo (ej. `BillingSettingsPage`, `CompanyProfileSettingsSection`,
`SriConfigurationSection`). `ZHFormActions` no tiene slot para ese texto y es
exclusivo de footers de modal/formulario contenido.

---

## Formularios de entidad (`zh-form-tabs`)

**Alcance:** catálogos con ficha + listado en `.zh-form-tabs`.

### Tab por defecto

Estado inicial: `'data'` o `'general'` (productos) — **no** `'list'` salvo excepción documentada.

### Orden fijo (dos pestañas)

1. **Datos** — `common.formTab.data`; formulario visible al entrar; dentro del mismo `TableCard`; sin `ZHFormHeader` si `PageShell` basta.
2. **Listado** — i18n **`{módulo}.tabList`** (no `app.nav.*`).

Orden tablist/DOM: Datos → extras → listado.

### PageShell y listado

Barra crear/guardar **solo** en pestaña datos; listado sin acciones globales de alta.

### Más de dos pestañas

Confirmar orden con usuario. Referencia: `ProductsPage` (Datos → Imágenes → `products.tabList`).

---

## Copy UX

**Alcance:** `frontend/src/modules/**/pages/**`, `navConfig.ts`, `AppLayout`, `app.nav.*`, `*.tabList`.

### Checklist `.zh-form-tabs` + `PageShell` + `TableCard`

1. Listado: `{módulo}.tabList` en es/en; no `app.nav.*` en esa pestaña.
2. `PageShell` **`action`**: solo en pestaña datos (`tab === 'data'`, etc.).
3. `ZHDirtyBar`: misma condición; en altas `saveLabel` "Crear".
4. Tras cambio `location.pathname`, cerrar el panel abierto del `ZHAppLauncher`.
5. Listado: `ZHSearchBar`; botón nueva fila alineado a productos/sucursales.
6. No dejar solo "Cancelar" sin primario visible en pie.

### Menú lateral

Nombre módulo **sin** prefijo "Ver"/"View".

### Botones y cabecera

Verbos de dominio en altas; **«Guardar cambios»** en edición (`common.saveChanges`).

---

## Menú principal (ZHAppLauncher)

**Alcance:** `frontend/src/nav/navConfig.ts`, `components/useAppLayoutNavigation.ts`, `components/zh/header/ZHAppLauncher.tsx`, `components/AppLayoutMainMenu.tsx`.

- El menú se construye en backend (`GetSessionMenuQuery` → `GET /api/v1/me/menu`) y se mapea a `NavGroup[]` con `mapSessionMenuToNavGroups`.
- Cada `to` **máximo una vez** entre grupos (excepción: Favoritos en `localStorage`, clave `zh-favorites`).
- Alias de ruta legacy → ruta canónica: `MENU_ROUTE_ALIASES` en `navConfig.ts` (ej. `/logistica/bodegas` → `/inventory/warehouses`).


### Organización visual y datos del Launcher

El panel mantiene las tabs **Módulos** y **Favoritos**. Sus componentes en
`frontend/src/components/zh/header/launcher/` se alimentan de
`GET /api/v1/me/menu` (`NavMenuGroupDto[]`, ya filtrado por permisos).
La organización funcional es Módulo → Categorías → Formularios; las categorías
pueden anidarse recursivamente, sin límite fijo de profundidad funcional.

| Elemento | Componente | Origen del dato |
|----------|------------|----------------|
| Favoritos | `LauncherFavoritesSection` | `NavItem.id` marcados como favorito (`zh-favorites`) |
| Buscador | `LauncherSearchBar` | Filtra recursivamente por `NavItem.label` |
| Módulos | `LauncherModuleGroup` | `MainMenuGroup` (= `NavGroup`, `id` = código de grupo del backend) |
| Categorías | `LauncherCategoryGroup` | `NavItem` con `children`, anidables recursivamente |
| Formularios | `LauncherMenuItem` + `FavoriteButton` | `NavItem` hoja (`to`, `label`, `icon`, `id`) |

La indentación visual de `LauncherMenuItem` cubre depth 0–2
(`zh-launcher__item--depth-{0,1,2}`). Los niveles más profundos siguen siendo
funcionales y reutilizan la indentación de depth 2.

### Identidad estable y preferencias

Todo `NavItem` del backend trae `id: string` (= `NavMenuItemDto.id`, obligatorio).
Es la única clave para el estado persistido: favoritos (`zh-favorites`, `string[]`
de ids) y expansión/contracción (`zh-launcher-expanded`, claves
`module:<groupId>` / `category:<NavItem.id>`). No se usan `to` ni `label` como
identidad; las rutas y traducciones pueden cambiar sin alterar esas preferencias.
Los `NavItem` sintéticos de `navConfig.ts`, como los de `ensureTenantHomeOverview`,
declaran un `id` fijo con prefijo `synthetic-`.

### Helpers existentes y extensión por datos

Los módulos nuevos se incorporan mediante datos de navegación y permisos; los
componentes del Launcher no comparan nombres ni códigos de módulo.
`navConfig.ts` contiene `MAIN_NAV_GROUP_ORDER`, `flattenAccessIntoSecurity`,
`flattenSaaSIntoHome` y `expandPlanCustomRootsToBarGroups`: compatibilidad existente
para grupos específicos (`home`, `access`, `security`, `saas`, `plan-custom`).
Estas adaptaciones no constituyen patrones para nuevas funcionalidades; los
módulos nuevos usan el orden por defecto.

---

## CSS — jerarquía de 3 niveles

```
design-tokens.css    → variables
zh-ui.css            → componentes globales (.table, .badge, .zh-btn…)
page-template.css    → layout (.pg-page, .pg-kpi…)
{pagina}-page.css    → SOLO clases únicas de esa pantalla
```

Antes de CSS local: verificar si existe en `zh-ui.css` o `page-template.css`.
Las utilidades transversales vigentes `pg-*` de `legacy-pages.css` se cargan globalmente,
sin import por página. Su reutilización dentro de los contratos actuales no autoriza introducir
patrones legacy. Un patrón repetido en tres o más pantallas se comparte como utilidad `pg-*`,
respetando los componentes y contratos vigentes.

Los archivos CSS de compatibilidad `frontend/src/styles/shared/legacy-pages.css`,
`frontend/src/styles/shared/erp-form-core.css` y `frontend/src/styles/shared/items-catalog.css`
conservan su restricción: no usarlos en pantallas nuevas salvo autorización técnica explícita.
La reutilización de utilidades globales vigentes y las excepciones aprobadas se mantienen en su
alcance; no equivalen a adoptar nuevos patrones de esos archivos. `page-template.css` conserva
su uso de layout expresamente previsto en la jerarquía anterior y en las plantillas oficiales.

El único punto de entrada global es `frontend/src/index.css`.

Las migraciones exclusivamente visuales se limitan a CSS/clases, sin cambiar handlers, APIs
ni hooks de negocio. No proponer shells, routers ni stores nuevos sin petición explícita.

Prefijos por página: ver [NAMING.md](../architecture/naming.md#prefijos-css-por-página).

Clases frecuentes (no recrear): `.pg-page`, `.table`, `.badge`, `.zh-status`, `.zh-btn`, `.zh-form-tabs`, `.zh-input`, `.pg-kpi-icon--*`.

---

## Diálogos

**Prohibido** `window.prompt`, `window.confirm`, `window.alert` nativos. Usar modales ZH estándar.

---

## i18n

- Locales soportados: **`es`** y **`en`**.
- Recursos por dominio (I18N-BUNDLE-01): `i18n/locales/{es,en}/{dominio}.json`, más `core.json` con las claves comunes (estructura, sesión, componentes compartidos por varios módulos). No hay diccionarios monolíticos.
- Claves nuevas: **siempre** en español e inglés, en el mismo dominio y una sola vez en todo el catálogo. `core` es solo para lo que usa el arranque o comparten varios módulos: pesa en el bundle inicial. El español es la fuente de verdad.
- Dominio nuevo: agregar el nombre a `i18nDomains` (`i18n/domains.ts`, registro único) y sus dos archivos.
- Dependencias: cada ruta declara en `lazyNamedPage(factory, exportName, dominios)` todos los dominios que consume, incluidos los de componentes reutilizados de otros módulos y los de sus ayudas (`HELP_KEYS`). Los textos de ayuda viven en el dominio de su pantalla.
- `architecture:i18n` (`check-i18n-keys.mjs`) valida paridad y parámetros `{{x}}` por dominio, claves repetidas, correspondencia registro ↔ archivos, que ningún dominio entre en el bundle, que el arranque use solo `core` y que cada ruta declare exactamente los dominios que consume (grafo de imports, claves dinámicas por prefijo). Una clave armada sin prefijo literal no es detectable: evitarla.
- `unreferenced` agrupa claves heredadas sin consumidor en el frontend; ninguna ruta lo descarga. Para usar una de ellas, moverla antes a su dominio.
- Carga (P-01): solo `core` en español viaja en el bundle inicial; el resto se descarga bajo demanda por URL con hash (`i18n/dictionaries.ts`), una vez por idioma y dominio, sin repetir solicitudes concurrentes. Se usa `fetch` (`lib/staticResource.ts`) y no `import()` porque Chromium memoriza un `import()` fallido y no permitiría reintentar. `main.tsx` carga el `core` del idioma guardado antes del primer render (un intento).
- Pantallas: la ruta descarga página y dominios en paralelo y no renderiza la página hasta tener sus textos (`useI18nDomains`), también al revisitarla o cambiar de idioma. Si un dominio falla, se reintenta una vez; después se muestra un aviso con «Reintentar». Nunca se muestran claves ni se mezclan idiomas.
- Cambio de idioma: se aplica, y se guarda la preferencia, solo cuando están completos el `core` y los dominios de las pantallas montadas; la página no se desmonta. Si falla, se conserva el idioma actual. Solo la última selección se aplica.
- Si falla el `core` del idioma guardado, la app usa español y conserva la preferencia. Los textos fuera de React (`formatApiError`) usan el idioma que muestra la UI (`getDisplayedLocale`) y solo claves de `core`.
- Tests: `test/setupI18n.ts` precarga todos los dominios; el catálogo completo se importa de `test/localeDictionaries.ts`. Las fixtures de Playwright que montan páginas sin ruta importan `e2e/fixtures/preloadLocales.ts`.
- El Dashboard operativo traduce sus KPIs, conteos, avisos, antigüedad y resumen anual mediante las claves `dashboard.*` del mismo proveedor; cambiar el idioma actualiza los textos conservando la política de precisión de los importes.
- La pantalla Empresa (General, Marca, Fiscal, Operación, Documentos, Precisión, Ventas y Preparación operativa) usa el mismo proveedor para etiquetas, opciones, ayudas, placeholders, acciones y validación local. Los mensajes locales de los schemas se presentan con sus claves `settings.company.validation.*`; cambiar idioma conserva la edición y traduce los errores visibles. Nombres y datos ingresados por el usuario o devueltos por catálogos no se traducen.
- Prohibido texto duro visible al usuario.
- **Terminología monetaria:** en todo texto en español visible para el usuario (pantallas, ayudas, validaciones,
  confirmaciones y mensajes del backend) se usa «Monto», no «Importe»; en inglés, «Amount». No renombra identificadores,
  propiedades, contratos, campos JSON ni etiquetas fiscales externas (p. ej. `importeTotal` del SRI). «Importe» como
  forma del verbo *importar* no es un monto.

---

## Auth refresh (frontend)

Solo `authRefreshManager` (Web Locks + BroadcastChannel). Detalle tokens: [SECURITY.md](../security/security.md).

---

## Validación formularios

Zod + `zodResolver` + react-hook-form. Schema en `schemas/{modulo}/`. Ver [enforcement](../architecture/enforcement.md).

---

## Manejo de errores API

Ningún componente/página interpreta `error.response.data` directamente. Pipeline obligatorio: `normalizeApiError`/`apiError.ts` → `applyServerErrors<T>()` (errores de campo) → `formatApiRequestError()` (fallback general) → `ZHFormAlert`/`ZHToast`/`ZHPageNotice`/modal según contexto (nunca `catch` vacío en una mutación). Reglas E-F1..E-F7 y tabla de canal de presentación: [`error-handling.md`](../integration/error-handling.md) (ADR-027).

---

## CI frontend

Checks según el cambio y distribución CI/E2E: [enforcement](../architecture/enforcement.md#tests-pre-merge)
y [Desarrollo](../development/development.md#e2e-playwright). El workflow frontend no ejecuta Playwright.


### Ayuda general de pantalla y formulario (DS-HELP-01)

Estándar compartido para la ayuda general de una pantalla o formulario. Reutiliza el sistema de
ayuda existente (`HELP_KEYS`/`HELP_REGISTRY` como fuentes oficiales, `resolveHelp`, catálogo i18n
por `i18nPrefix`, `ZHHelpIcon`, `ZHHelpPopover`, `useHelpDisclosure`); no existe otro sistema.

- **API:** `helpKey?: HelpKeyId` en `ErpPageTemplate` → `PageShell` → `ZHScreenHeading`, y en
  `ZHModal`. Con clave, el icono oficial queda inmediatamente junto al título en la misma fila
  (`.zh-screen-heading-title-row` / `.zh-form-title-row`), sin duplicar el título ni añadir filas.
  Sin clave, el render y el comportamiento no cambian.
- **Una ayuda general por pantalla o formulario.** `ZHFieldHelp` y `ZHSectionHelp` conservan su
  finalidad (campo y sección); no repiten la ayuda general.
- **Contenido de la entrada (`title`/`short`/`long`, con `i18nPrefix` y textos es/en):** `title` es
  el nombre de la pantalla o formulario; `short` su finalidad; `long` las acciones disponibles,
  instrucciones de uso, consecuencias de las acciones y precauciones relevantes. Solo describe
  comportamiento implementado.
- **Carga diferida:** los encabezados usan `ZHLazyGeneralHelp` (`React.lazy` + `Suspense` sin
  fallback visible); `ZHGeneralHelp` y el registro se cargan en un chunk propio y no entran en el
  chunk inicial (P-01). `LoadingState` vive en su propio módulo para que el entry no arrastre `PageShell`.
- **Dentro de modales:** el popover (portal, `z-index` 1200) queda sobre `.zh-modal-overlay` (1000) y
  bajo los toasts (2000). Escape se atiende en captura y cierra primero la ayuda sin cerrar el modal;
  el foco vuelve al icono sin reabrirla. El icono no recibe el foco inicial del modal y la ayuda se
  cierra al tocar fuera sin bloquear los campos editables.
- **Estilos:** solo tokens. `zh-help-icon--general` (24 px; área táctil ampliada con `pointer: coarse`
  sin alterar la fila); sobre `.zh-form-header` el icono usa `--color-on-primary`, como el botón cerrar.
- **Consumidores (DS-HELP-02):** cada entrada vive en el dominio i18n que declara la ruta de su pantalla
  (`check-i18n-keys.mjs` lo exige). El `title` da nombre accesible al icono, así que no repite el de un botón del
  mismo formulario. `helpRegistry.i18n.test.tsx` comprueba que cada entrada con `i18nPrefix` esté completa en
  es/en, tenga consumidor y se renderice. Pantallas incorporadas y exclusiones:
  [STATUS](../../STATUS.md#empresas-configuración-navegación-e-interfaz).

### Ayuda fiscal de Empresa

En Empresa → Fiscal / Tributario, comercio exterior, retención de renta y retención
de IVA permanecen visibles y se editan de forma independiente; se conservan los
bindings y el contrato de guardado existentes. `ZHFieldHelp` consume las claves
`COMPANY_FISCAL_*` de `HELP_KEYS`, con contenido español/inglés del catálogo i18n:
régimen, contribuyente especial, resoluciones y vigencias de agente de retención y
gran contribuyente, obligación contable y los tres indicadores. Las ayudas distinguen
las casillas operativas de retención de la designación oficial del SRI. No se agregan
banners informativos; los errores usan `ZHPageNotice` y el guardado un estado accesible.

### Pestañas responsive automáticas (UIUX-GLOBAL-TABS-DEFAULT-01)

`ZHTabBar` admite `variant?: "auto" | "standard"`. **El default es `auto`**: con
exactamente tres pestañas aplica la distribución responsive aprobada en Proveedores y
Clientes; con cualquier otra cantidad conserva el render estándar. La cantidad se evalúa
en cada render: si cambia por permisos o por interacción, la barra alterna de patrón sin
recrear los botones (mismo nodo, foco y `aria-selected`). `fill` mantiene su contrato y se
combina con el patrón. No cambia `ConfigTabsLayout` ni impone tres columnas a otras
cantidades.

`variant="standard"` es la exclusión explícita para barras de tres pestañas
funcionalmente distintas: siempre render estándar. Quien la use documenta el motivo junto
al prop y aquí. Excepciones vigentes: ninguna.

Cada `ZHTab` puede aportar `mobileLabel`. Solo con el patrón activo se renderiza esa
etiqueta visual móvil, manteniendo `label` completo como nombre accesible (`aria-label`)
y ocultando del árbol accesible el texto alternativo y el icono decorativo. Sin
`mobileLabel` se conserva el texto completo y se permite ajustar líneas.

Hasta 480 px, `.prd-tabs--responsive-three` en `zh-ui.css` distribuye tres columnas
iguales, iconos/etiquetas centrados, wrap sin truncamiento y mínimo de 48 px
(`--space-12`, superior al mínimo táctil de 44 px). Desde 481 px conserva el diseño
y las etiquetas completas. El corte y las reglas son exclusivos del modificador;
no cambian tokens, selectores base ni breakpoints globales.

El componente conserva `aria-selected`, botones nativos (Tab/Shift+Tab para foco,
Enter/Espacio para activar), `disabled`, `inert` y callbacks controlados por el
consumidor. El patrón no añade navegación por flechas, roving tabindex
ni asociación tab/panel; esos aspectos existentes requieren un alcance propio antes
de certificar el patrón WAI-ARIA completo. No cambia permisos ni el ciclo de formularios.

Consumidores con tres pestañas: Proveedores y Clientes (`mobileLabel` «Nuevo»,
`masterdata.suppliers.tabs.nuevoShort` / `masterdata.customers.tabs.nuevoShort`), Ítems
(`mobileLabel` «Nuevo», `items.tabs.nuevoShort`, nombre accesible «Nuevo ítem»),
Solicitudes de efectivo (tres pestañas solo con `caja.funding-requests.view` y
`supplier-payments.create`; con una o dos, estándar), Listas de precios (tres sin
editar; seis al editar, estándar; el desborde preexistente de seis pestañas en móvil y
tablet está registrado en STATUS como UIUX-PRICELISTS-TABS-OVERFLOW) y Detalle de sucursal
(`BranchDetailPage`; `mobileLabel` «Establ.» y
«Config.», `branches.detail.tabs.establishmentsShort` / `configurationsShort`, con nombres
accesibles «Establecimientos» y «Configuraciones») y Monitor SRI (`mobileLabel` «Servicios»,
`electronicDocuments.monitor.tabs.servicesShort`, nombre accesible «Servicios SRI»). Ninguno declara `variant`. No quedan reglas locales
equivalentes de pestañas. Los sistemas de pestañas locales con markup propio
(`UserConfigPage` con `aria-controls`, `ConfigTabsLayout`, `md-detail-tabs`, `kdx-tabs`)
conservan su diseño.

### Encabezado compacto predeterminado (UIUX-GLOBAL-HEADER-DEFAULT-01)

`ZHScreenHeading` (`components/zh/ZHLayout.tsx`) admite `variant?: "compact" | "stacked"`;
`PageShell` y `ErpPageTemplate` lo propagan como `headingVariant`. **El default es
`compact`** para todos los consumidores, incluido `NoAccessPage`: no se declara por pantalla.

- El kicker no se renderiza en ninguna variante (ni elemento ni texto en el DOM). La prop
  `kicker` se conserva temporalmente en `ZHScreenHeading`, `PageShell` y `ErpPageTemplate` para no
  modificar consumidores, sin efecto. Ningún kicker vigente aportaba información que no esté ya
  en el menú, el título o la acción «Volver».
- Desde 769 px, título y descripción comparten línea cuando hay espacio; si no cabe, la
  descripción envuelve debajo con el mismo espaciado que en móvil (`--space-1`).
- Hasta 768 px, título y descripción se apilan.
- Las acciones (`action`) quedan a la derecha y bajan de línea cuando falta ancho.
- Conserva un único H1, tipografía, colores, tokens, breakpoints y `document.title`.

Las reglas pertenecen exclusivamente al modificador `.zh-screen-heading--compact` en `zh-ui.css`;
no se admite CSS local del encabezado ni selectores `:has`.

`stacked` (markup sin el modificador; apilado con el espaciado anterior) es solo una excepción
explícita: se usa cuando una pantalla demuestra una regresión real con el compacto, con el motivo
comentado en el consumidor y listado aquí. **Excepciones vigentes: ninguna.**

`ReportPage` también delega su cabecera en `PageShell` y `ZHScreenHeading` compacto, sin
presentar el breadcrumb redundante «ERP › REPORTES». Conserva las acciones, un único H1 y
`document.title` mediante `PageShell`, con un único `.pg-page` para el cuerpo. La plantilla
especializada `ReportPageTemplate` continúa vigente para KPIs, filtros, gráficos y tablas.

Fuera de este contrato y sin cambios: las pantallas que no usan `PageShell`/`ErpPageTemplate`
(autenticación/setup, Carga inicial por entidad, POS y hub de empresas).

### KPI compactos predeterminados (UIUX-GLOBAL-KPI-DEFAULT-01)

`ReportKpiCard` (`components/ReportPageTemplate.tsx`) admite `layout?: "horizontal" | "vertical"`.
**El default es `horizontal`** (`.pg-kpi--h`): ícono a la izquierda, etiqueta y valor a la derecha
y altura según el contenido, sin el `min-height` de 112 px del vertical. No se declara por pantalla.

`vertical` es una excepción explícita de contenido: `badge` solo se renderiza en vertical, y un
grupo con `trend`/`sub` condicionales que debe compartir altura la declara en cada tarjeta.
**Excepciones vigentes:** `DashboardPage` (badge de período, `trend` y `sub` condicionales; motivo
comentado en el consumidor).

El grid oficial `.pg-kpis` (`page-template.css`) adapta sus columnas a la cantidad de hijos
directos mediante `:where(:has(...))`, con la especificidad de `.pg-kpis`:

| Indicadores | Columnas |
|---|---|
| 1 | Todo el ancho, en cualquier ancho |
| 2 | Dos columnas iguales; una hasta 480 px |
| 3 | Tres columnas iguales; una hasta 640 px (sin cuarta columna vacía ni tarjeta huérfana 2+1) |
| 4 | Sin cambio: cuatro; dos hasta 900 px; una hasta 480 px |
| 5 o más | Sin cambio: mismas reglas que 4, en varias filas |

No se admiten overrides locales del grid para replicar estas reglas. Conservan su composición
propia, documentada en su CSS: `.cfg-opreadiness-capabilities` (Preparación operativa, cantidad
variable con `auto-fit`), `.kdx-summary-row` (Kardex, fila flexible) y `.pur-reception-kpis`
(Recepción de compras, junto a la carga de archivos). Sus tarjetas usan igualmente el default horizontal.
Una prop `layout="horizontal"` explícita es redundante y equivale al default.

### Monitor de documentos electrónicos SRI (SRI-MONITOR-UX-01)

`/sri/electronic-documents/monitor` usa `ErpPageTemplate` con «Actualizar» en la acción del
encabezado; debajo, fuera de las pestañas, la salud compacta (`ZHSriServiceHealth`) en su propia
fila —la zona derecha del encabezado no se encoge— y el aviso de emisión pausada. `ZHTabBar` con el
patrón automático de tres pestañas:

- **Resumen:** los diez indicadores de `GET /electronic-documents/dashboard` en tres `ZHCard`
  (Estado actual 4, Hoy 3, Seguimiento 3) con `ZHFieldHelp` y el grid oficial `.pg-kpis`; el tiempo
  promedio se marca «Histórico». Los indicadores con filtro (grupos de estados de
  `ELECTRONIC_DOCUMENT_STATE_GROUPS`, Autorizados, Rechazados, Registrados hoy) lo aplican y abren
  Documentos; el selector Estado muestra el grupo activo. «Requieren atención» lista con la misma API
  los cinco más recientes en Rechazado, Reintentos agotados, Falló la generación y Despachando, y
  «Ver todos» abre Documentos solo con ese filtro.
- **Documentos:** `ZHFilterBar` (campos siempre editables; búsqueda con `useDebounce`) y `ZHDataTable`
  paginada (`table--compact table--align-top`) según
  [ZH-DS-TABLE-DENSITY-01](#agrupación-semántica-y-densidad-controlada-de-tablas-zh-ds-table-density-01):
  N°; Acciones (botón nativo «Ver detalle» con nombre accesible por documento); Documento (número /
  tipo); Estado (badge / ambiente); Cliente / Proveedor · Empresa (la empresa distingue documentos
  cuando no hay contexto de empresa); Fechas e intentos (fecha / actualizado · intentos); SRI /
  Acceso (último mensaje / clave abreviada con copia). Los intentos no se repiten en el badge. Mensaje
  y clave completos están en la ficha del detalle (`ElectronicDocumentDetailPanel`). El número usa
  `.zh-code-value--document`. En escritorio cada fila ocupa dos líneas; en móvil la tabla se desplaza
  dentro de `.table-scroll` y, como en todo `ZHDataTable`, las celdas de texto pueden envolver.
- **Servicios SRI:** `ZHSriServiceHealth variant="detail"` en `ZHCard` con ayuda; «Sin verificar» es
  neutro, nunca caído.

Cada pestaña consulta solo lo que muestra; solo la última respuesta de cada consulta actualiza el
estado. `DeadLetter` se muestra «Reintentos agotados» (único origen en el dominio). La variante
`attention` de `ElectronicDocumentsTable` reutiliza las mismas columnas; no hay CSS local de KPIs.

**Ficha operativa del detalle (SRI-MONITOR-SHEET-01).** Solo el Monitor: `ElectronicDocumentDetailPanel`
(`ZHDrawer`) compone `ElectronicDocumentOperationalSheet` con las piezas oficiales de
`components/zh/electronicDocuments` (badge de estado, mensajes SRI, historial, XML); Ventas y Notas de
crédito siguen con `ElectronicDocumentDiagnosticPanel`. A la vista, en `ZHCard` + `.zh-summary-grid`:
situación ante el SRI (estado, ambiente, significado o incidencia en `ZHPageNotice`, conciliación,
bloqueos y acciones existentes), comprobante (tipo, número, empresa y RUC, contraparte, recepción SRI,
autorización SRI, número y fecha de autorización, clave de acceso completa con copia), última respuesta
del SRI (su detalle largo se expande), fechas e intentos, y archivos (XML según disponibilidad; RIDE y
correo solo en Autorizado). Plegados con `ZHBtn expanded`: todos los mensajes (si hay más de uno),
historial (los 20 eventos más recientes que entrega el backend) y datos de soporte. Recepción y
autorización se derivan solo de datos reales (`utils/sriSituation.ts`): número de autorización, etapa
del rechazo calculada por el backend (`retransmission.rejectionStage`) y eventos auditados; nunca se
toma la clave de acceso como número de autorización. La fecha de emisión del documento de origen no
está en el contrato del detalle y no se muestra.

### Listado de Proveedores

En `/suppliers`, la pestaña Listado conserva `ZHDataTable`, identificación, estado,
paginación y acciones existentes. Solo para proveedores, la razón social es la identidad
principal; el nombre comercial se presenta debajo cuando no está vacío y difiere de la
razón social tras quitar espacios exteriores. Los nombres largos admiten salto de línea.
Las reglas de tabla de proveedores (`.md-supplier-list`) no afectan a Clientes, que tiene
su propio contrato ([Listado de Clientes](#listado-de-clientes)). Hasta 640 px, identificación y estado se integran en la celda de identidad;
se ocultan sus columnas duplicadas y el número auxiliar, manteniendo la tabla y las acciones
visibles sin scroll horizontal a 390 px. Escritorio y tablet conservan las cinco columnas.

La fila presenta «Administrar proveedor» —abre la [ficha por contexto](#ficha-de-business-partner-por-contexto-proveedor--cliente) `/suppliers/:id`,
donde viven la edición y la configuración SRI— y el menú «Más acciones», compuesto con `ZHLineAction` y
`ZHLineActionItem`. Asignar como cliente, revocar el rol de proveedor y activar/desactivar conservan sus condiciones de permisos,
estado, guardado y callbacks de confirmación; sin ítems autorizados no se renderiza el menú.
Cada menú identifica al proveedor por razón social y RUC. El modo opcional `portal` del
menú oficial lo ubica fuera del scroll y dentro del viewport; permite foco inicial,
flechas, Home/End, Tab, Escape con retorno al disparador y cierre por clic fuera.
Los consumidores que no activan este modo conservan su comportamiento existente.

`MasterDataSuppliersPage` declara un único encabezado para Resumen, Listado y Nuevo
proveedor: título «Proveedores», descripción «Administración de proveedores para compras,
pagos y retenciones.», sin categoría visible, con el
[encabezado oficial](#encabezado-compacto-predeterminado-uiux-global-header-default-01) predeterminado.
Cambiar de pestaña conserva el mismo encabezado; solo cambia el contenido inferior.
La clase `.md-suppliers-page` identifica el cuerpo; encabezado y pestañas consumen variantes del DS, sin reglas locales equivalentes.

### Encabezado y pestañas de Clientes

`MasterDataCustomersPage` declara un único encabezado para Resumen, Listado y Nuevo
cliente: título «Clientes» y su descripción, sin categoría visible, con el
[encabezado oficial](#encabezado-compacto-predeterminado-uiux-global-header-default-01) predeterminado. Las pestañas usan `ZHTabBar` con el
[patrón responsive automático](#pestañas-responsive-automáticas-uiux-global-tabs-default-01): etiqueta
visual móvil «Nuevo» con nombre accesible «Nuevo cliente». Navegación, permisos,
Listado, Resumen y formulario de Clientes conservan su comportamiento.

### Listado de Clientes

En `/customers`, `MasterDataCustomerListActions` presenta «Administrar cliente» (abre la
[ficha por contexto](#ficha-de-business-partner-por-contexto-proveedor--cliente) `/customers/:id`, donde viven la edición, la clasificación y la
condición de ventas); las acciones secundarias van en «Más acciones»
(`ZHLineAction kind="menu"` con `portal`, `menuAlign="end"`, `closeOnSelect`, encabezado con
razón social e identificación): Agregar como proveedor (`update`, callback y
`canAssignAsSupplier` del backend, sin inferirlo de otros campos), Revocar rol de cliente (`disable`, activo, tono `danger`, confirmación oficial),
Activar (`update`, inactivo)
y Desactivar (`disable`, activo, tono `danger`). Sin ítems autorizados no se renderiza el menú.
`saving` deshabilita asignar, activar y desactivar; las confirmaciones siguen en los handlers de la
página. Los nombres accesibles de «Administrar cliente» y del disparador incluyen la identidad del cliente.
Tras cerrar el modal o la confirmación abiertos desde el menú, el foco vuelve al disparador
de la fila si quedó en `<body>`, sin modificar `ZHModal` ni el servicio de mensajes.

Las columnas se ocultan por clase de significado (`md-customer-col-*`), no por posición:
hasta 768 px se ocultan N° e identificación y la identificación se integra en la celda de
identidad; hasta 640 px también se integra el estado. Nombre comercial y razón social se
presentan en líneas separadas. En filas inactivas la lista anula la opacidad compartida de
`prd-row--inactive` y atenúa solo el nombre con `--color-text-secondary` (junto al estado
«Inactivo»), de modo que las acciones mantienen el contraste de las filas activas. Con puntero táctil, «Administrar cliente» usa
`--density-control-height`. Sin scroll horizontal de 320 a 1440 px. El valor por defecto de
`portal` y los menús de Proveedores y Compras no cambian.

### Listado de Cuentas por cobrar

`/finance/receivables` agrupa en siete columnas: N°, Factura (número y emisión), Cliente (nombre e identificación),
Sucursal (y usuario emisor), Vencimiento (y estado), Valores (original, cobrado y saldo pendiente, este destacado) y
Acciones. La columna «Valores» es una **excepción acotada a este listado**, aprobada por el propietario, a la regla de
[ZH-DS-TABLE-DENSITY-01](#agrupación-semántica-y-densidad-controlada-de-tablas-zh-ds-table-density-01): las tablas
financieras y contables conservan una columna por dato monetario. No autoriza agrupar montos en otros listados.

Las acciones van en un menú `ZHLineAction kind="menu"` (`portal`, `menuAlign="end"`, `closeOnSelect`) con nombre
accesible por factura: Registrar cobro (saldo mayor que cero y no anulada), Consultar / anular cobro
(`finance.collections.reverse`) y Anticipos (`finance.view`). Sin ítems no se renderiza el menú. Al cerrar el modal
abierto desde el menú, el foco vuelve al disparador de la fila (`hooks/useReturnFocusAfterDialog`); tras una operación
que recarga el listado no hay retorno de foco.

Hasta 900 px se ocultan N°, Factura, Sucursal y Vencimiento y sus datos pasan, con el estado, a la celda del cliente;
quedan Cliente, Valores y Acciones. Hasta 640 px cada monto se muestra bajo su etiqueta y el título «Acciones» se
oculta visualmente. Los estilos son del módulo (`modules/finance/styles/receivables-list.css`).

### Ficha de Business Partner por contexto (Proveedor / Cliente)

`MasterDataBusinessPartnerDetailPage` es una única estructura parametrizada por `context`
(`supplier | customer`) y se monta en dos rutas que identifican inequívocamente el módulo:
`/suppliers/:id` («Administrar proveedor») y `/customers/:id` («Administrar cliente»). Proveedores y
Clientes comparten la entidad Business Partner pero **no** una misma experiencia: cada ficha muestra solo
sus pestañas y los datos de su rol, sin mezclar módulos ni exponer una pestaña «Roles». «Volver» regresa
siempre al listado del contexto (`/suppliers` o `/customers`) y nunca retrocede por las pestañas visitadas.
Si el socio no tiene el rol activo del contexto (enlace cruzado) se muestra un aviso, no la ficha.

- **Pestañas** (`ZHTabBar`; ids, orden y contexto en `bpDetailTabs.ts`): Proveedor = Resumen, Datos
  generales, Configuración SRI, Compras, Retenciones, Subcategorías de gasto, Ubicaciones, Contactos;
  Cliente = Resumen, Datos generales, Clasificación, Condiciones de ventas, Ubicaciones, Contactos.
  `?tab=` permite enlaces profundos; un valor inválido o de otro contexto cae en Resumen y la URL se
  normaliza. Cada pestaña enlaza un `tabpanel` real (`aria-controls`/`aria-labelledby`); su contenido se
  monta al visitarla y se conserva para no perder formularios. El Resumen y la cabecera solo muestran el
  rol del contexto.
- **Un componente por función** (los listados no duplican ninguno): identidad = `MasterDataPartnerWizard`
  embebido (`BpGeneralSection`); `SupplierSriConfigForm`, `SupplierPurchaseDefaultSection`,
  `SupplierRetentionDefaultsSection` y `SupplierExpenseSubcategoriesSection` (vía `BpSupplierSection part`);
  `CustomerClassificationForm` y `CustomerSalesSettingsForm` (vía `BpCustomerSection part`);
  `BpLocationsSection` y `BpContactsSection`. Guardados independientes por pestaña.
- **Roles:** asignar el otro rol («Asignar como cliente/proveedor») y **revocar el rol del módulo**
  («Revocar rol de proveedor/cliente», `disable`, confirmación oficial; `revokeBpContextRole`) viven en el
  menú «Más acciones» del listado correspondiente; el socio no se elimina ni el otro rol se toca.
- **Permisos reales:** `update` → identidad, SRI, clasificación, ubicaciones y contactos;
  `configure-company` → condición de compras, retenciones y condición de ventas; `disable` → revocar rol y
  desactivar. Lo consultable pero no modificable se muestra en solo lectura (aviso, campos deshabilitados,
  sin acciones). Las subcategorías de gasto aplican su propia lectura/edición.
- **Cambios sin guardar:** `useUnsavedChangesGuard` (`useBlocker` sobre el router de datos de `App.tsx` +
  `message.confirm` + `beforeunload`). El cambio de empresa, cerrar sesión y volver al Admin Core consultan
  antes de actuar (`useDiscardConfirmation`); los eventos automáticos de sesión nunca se bloquean y `?tab=` no
  bloquea. Limitaciones vigentes en [STATUS](../../STATUS.md).
- **Datos por empresa:** `useCompanyScopedAsync` vuelve a consultar al cambiar la sesión empresarial y no expone
  los datos de la anterior mientras llega la respuesta nueva. Una caché de módulo se asocia a `companySessionKey`.
- **Códigos con descripción:** la ficha nunca muestra códigos técnicos crudos (p. ej. el tipo de
  identificación SRI `04`): los traduce con el catálogo oficial vigente (`sri_id_type`, sustento tributario,
  categorías de cliente, tipos de entidad legal) mediante `describeCatalogCode`; sin catálogo cargado no
  muestra el código y, si el catálogo no lo contiene, indica «{{code}} (no catalogado)». El código no se
  modifica en API ni persistencia. El formulario de Datos generales sigue el `context`, no los roles del socio.
- **i18n y accesibilidad:** textos `masterdata.bp.detail.*` (es/en); `ZHToggle` nombra su interruptor y
  `ZHConfirmModal` gestiona foco inicial («Cancelar»), Escape, Tab y retorno del foco.
- Las altas/ediciones rápidas de Ventas (POS) y Compras (proveedor desde la factura) usan
  `businessPartnerRegistrationFacade` y no forman parte de la ficha.

### Resumen de Proveedores

Las pestañas de `/suppliers` se distribuyen hasta 480 px en tres columnas iguales,
en una sola fila, con iconos y etiquetas centrados, texto ajustable y altura mínima
de 48 px usando tokens existentes. La etiqueta visual «Nuevo» mantiene el nombre
accesible «Nuevo proveedor» y la misma navegación. Desde 481 px se conserva la
presentación compartida con la etiqueta completa. Usa el
[patrón responsive automático](#pestañas-responsive-automáticas-uiux-global-tabs-default-01) de `ZHTabBar`, sin declarar variante.

`MasterDataPartnerResumenTab` compone, para ambos roles, tres `ReportKpiCard` con el
[KPI compacto predeterminado](#kpi-compactos-predeterminados-uiux-global-kpi-default-01) en el
grid oficial `.pg-kpis`. Solo para `role="supplier"` es exclusivamente de consulta: Actividad
reciente, sin botones ni panel de acciones rápidas. Listado y Nuevo proveedor se
abren desde sus pestañas existentes, con los mismos permisos de la página. Clientes
conserva su panel de actividad y sus acciones rápidas.

Los indicadores mantienen sus cálculos: total devuelto por el servidor y activos e
inactivos de los registros de la página actual. Actividad reciente continúa leyendo
exclusivamente `recentActivity` del store de la sesión, con los mismos eventos,
orden y textos temporales. No se agregan consultas ni eventos. En Proveedores usa
`ZHCard` sin acciones de cabecera, con estado vacío compacto.

Los tres indicadores siguen el grid de `.pg-kpis` (tres columnas iguales; una hasta 640 px),
sin overrides locales de columnas. La altura de los
indicadores sigue su contenido y `.md-supplier-summary` limita la actividad a 56 rem. Los nombres largos de la
actividad admiten saltos de línea sin superponerse con el tipo de evento o el tiempo.

### Presentacion reutilizable de cobros (ZH-COLLECTION-01 C02)

`components/zh/collection/` contiene `ZHCollectionMethods`, `ZHCollectionMethod`,
`ZHCollectionCashCapture` y `ZHCollectionResult`: componentes de presentacion con props
controladas y callbacks, sin dependencias de dominio. Cada metodo admite contenido hijo
para componer su captura. Los estilos base viven en `collection.css`; Ventas conserva
los ajustes de layout del POS, sus calculos y acciones en `PaymentMethodsSection`, y
compone `PaymentConditionSection` y `SalesCustomerAdvancesSection`. El consumidor aporta
montos rapidos, valores, textos, ayuda y eventos de teclado; el contrato financiero sigue
en [Ventas](../functional/sales.md).

`ZHCollectionCashCapture` admite `exactAmount` opcional: «Exacto» delega ese valor en
`onQuickAmount`, sin registrar efectivo al montar. `ZHCollectionResult.showTotal` permite
omitir el total cuando el consumidor ya lo presenta en el resumen del mismo checkout.

`ZHCollectionModal` (C03) compone sobre `ZHModal` la captura, un resumen opcional y las acciones del
pie, todo controlado por el consumidor; no cierra por clic en el fondo y delega Escape y el boton
cerrar en `onClose`, para que el consumidor regrese de una vista interna o cierre. Al abrir y al
cambiar `view` enfoca `[data-collection-autofocus]` o el primer control de la vista.
`ZHCollectionView` define una vista interna (encabezado, contenido y acciones propias) para mostrar
la captura de un metodo dentro del mismo modal: nunca hay dos `ZHModal` abiertos durante el cobro.
Ventas lo consume en `SalesCheckoutModal` con `useSalesCheckout`; `PaymentDetailCapture` y
`CreditSimulatorCapture` son esas vistas internas y conservan sus validaciones y callbacks.
