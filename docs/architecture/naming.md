# Convenciones de nombres

---

## Nomenclatura documental

Esta sección regula únicamente archivos y directorios documentales; no modifica las convenciones de
código, base de datos, permisos, frontend ni i18n de este documento. Aplicar la
[política anti-drift](./enforcement.md#no-duplicar-reglas) para su mantenimiento.

- Usar inglés técnico para nombres de archivos y directorios; español profesional para el contenido,
  salvo contratos técnicos y términos propios del código.
- Usar minúsculas y `kebab-case` en documentos permanentes. La carpeta identifica la categoría y el
  nombre la materia; evitar repetir la categoría o codificar una etapa temporal en el nombre.
- Mantener nombres convencionales de entrada, como `README.md`, `AGENTS.md` y `CLAUDE.md`.
- Mantener identificadores estables de ADR y evidencias para conservar referencias y trazabilidad.
- No usar `final`, `new`, `latest`, `corrected`, `copia` ni sufijos de fases en documentos normativos
  permanentes. El versionado y el historial de cambios se gestionan mediante Git.
- Cada familia documental principal dispone de un `README.md` como índice, con enlaces a sus fuentes.
- Identificar claramente propósito, dominio, autoridad y alcance de cada documento mediante su
  introducción y referencias canónicas, sin copiar normativa de otras fuentes.
- Justificar y documentar en la fuente pertinente las excepciones necesarias para consumidores
  automatizados o contratos existentes; verificar sus dependencias antes de cambiar un nombre.

Estas convenciones no autorizan una migración general ni renombrados, movimientos o eliminaciones
por sí solas; cualquier intervención requiere su propio alcance autorizado.

---

## Base de datos

| Elemento | Convención |
|----------|------------|
| Tablas / columnas | `snake_case` |
| Índices | `ix_*`, `ux_*`, `uq_*` |
| Foreign keys | `fk_*` con `_tenant_` (no `_subscriber_`) |
| Retirado | `Subscriber`, `subscriber_id` → usar `Tenant`/`tenant_id` (consolidación FASE 4, ver [`docs/architecture/system-overview.md`](system-overview.md#jerarquía-multiempresa)) |

Tipos dominio: PascalCase; mapeo EF en `IEntityTypeConfiguration`.

Antes de crear tablas: declarar scope — `docs/architecture/system-overview.md#scopes`.

---

## Backend (.NET)

| Elemento | Convención |
|----------|------------|
| Módulos | `ERP.*/Modules/{Nombre}/` PascalCase |
| Commands/Queries | `{Verbo}{Entidad}Command` / `{Verbo}{Entidad}Query` |
| Validators | `{Command/Query}Validator` |
| DTOs | Sufijo `Dto` |
| Permisos | `modulo.recurso.accion` (minúsculas, puntos) |

---

## Frontend

| Elemento | Convención |
|----------|------------|
| Módulos | `frontend/src/modules/{dominio}/` kebab o camel según carpeta existente |
| Schemas Zod | `schemas/{modulo}/{entidad}Schema.ts` |
| i18n claves | `{modulo}.{contexto}.{clave}`; menú `app.nav.*`; tabs listado `{modulo}.tabList` |
| sessionStorage SaaS | prefijo `erp.saas.` |
| Rutas páginas wrapper | `frontend/src/pages/` (≤15 líneas) |
| Implementación | `modules/{dominio}/pages/` |
| Contrato público cross-módulo | `modules/{owner}/[{área}/]facades/{concepto}{Propósito}Facade.ts` (camelCase; objeto exportado con el mismo nombre del archivo). Propósitos en uso: `Lookup` (lecturas), `Registration` (altas desde otro módulo), `Picker` (selector UI), `Navigation` (abrir pantalla del owner), `Admin`/`Access`/específico del flujo. Prohibidos nombres genéricos (`lookupFacade`, `publicFacade`, `index`) — ver [frontend.md § Contratos públicos](../frontend/frontend.md#contratos-públicos-entre-módulos-owner--subscriber) |

---

## Prefijos CSS por página

| Página | Prefijo |
|--------|---------|
| Utilidades transversales | `pg-*` |
| ZH Form / UI global | `zh-*` |
| Ventas facturas | `vf-*` |
| Perfiles / RBAC modal | `prf-*` |
| Configuración SRI | `sri-*` |
| Sucursales | `br-*` |
| Facturación | `bill-*` |
| Transportistas | `crt-*` |
| Bodegas | `bod-*` |
| Proveedores | `prv-*` |
| Clientes | `cls-*` |
| Productos | `prd-*` |
| Dashboard | `dsh-*` |
| Reportes | `rpt-*` |
| Platform Planes (shell) | `sap-*` |
| Platform overview/suscriptores | `sa-*` |
| SaaS overview/billing | `saas-*` |
| Inventario | `inv-*` |
| Compras | `pur-*` |
| Contabilidad | `acc-*` |

Jerarquía CSS: [FRONTEND-RULES.md](../frontend/frontend.md#css--jerarquía-de-3-niveles).

---

## i18n locales

| Código | Archivo | Notas |
|--------|---------|-------|
| `es` | `es/{dominio}.json` | Español |
| `en` | `en/{dominio}.json` | Inglés |

Toda clave nueva en **ambos** idiomas, en el mismo dominio ([i18n](../frontend/frontend.md#i18n)).
