# Base de datos — PostgreSQL

PostgreSQL **15+**. ORM: **EF Core 10**. Schema único `public`, naming `snake_case`.

Relacionado: [ARCHITECTURE.md](./ARCHITECTURE.md), [IDENTITY.md](./IDENTITY.md), [DEVELOPMENT.md](./DEVELOPMENT.md).

---

## Principios

| Principio | Implementación |
|-----------|----------------|
| Schema | `public` |
| Clave Tenant | `tenant_id` |
| Clave ERP (objetivo) | `company_id` |
| Migraciones | Solo EF Core |
| Seguridad fila | Filtros EF (RLS: futuro, no implementado — ver sección RLS) |

```
tenants
  └── company (1:N)
        ├── company_user_memberships
        └── tablas ERP → company_id
```

> Ramas históricas eliminadas de este diagrama (`subscriber_subscriptions`, `subscriber_billing_accounts`, `saas_billing_*`/`commercial_plan_*`) — no existen en el esquema actual. Ver [Suscripciones y billing SaaS](#suscripciones-y-billing-saas-histórico-eliminado-fase-1) más abajo.

### EF Core

| Artefacto | Ruta |
|-----------|------|
| DbContext | `ERP.Infrastructure/Persistence/ErpDbContext.cs` |
| Configurations | `Persistence/Configurations/**` |
| Interceptor | `PostgreSqlSessionContextInterceptor` |
| Snapshot | `Migrations/ErpDbContextModelSnapshot.cs` |

Filtros globales: `ITenantScopedEntity` (excepto raíz `Tenant`).

Conexión: `ConnectionStrings:DefaultConnection`. En Development, `Database.MigrateAsync()` al arrancar API.

| Entorno | Política |
|---------|----------|
| Development | Instalación inicial con la cadena V1 vigente indicada abajo; recreación solo con autorización expresa |
| Staging / Production | Instalación inicial con la misma cadena V1 vigente; esta entrega no actúa sobre bases persistentes |

---

## Migraciones

### Baseline EF (ERP ZH V1, GREENFIELD)

ZH-CREDIT-TERM-REMOVAL-01 (2026-12-10): la definición inicial, Designer y snapshot
excluyen las dos tablas del catálogo de crédito retirado. Fase 1 PASS del propietario.
En fase 2, por autorización expresa de descarte sin respaldo, ambas tablas y sus
registros se retiraron exclusivamente de `localhost:5435/erp_zh_dev` mediante una
transacción con dependencias verificadas y `DROP TABLE ... RESTRICT`. Se eliminaron
dos NavItems residuales exclusivos; no había AppFeatures residuales. PaymentTerm,
restante navegación, permisos comparados e historial EF conservados. Sin reset ni
migraciones incrementales; la baseline ya aplicada no se volvió a ejecutar.

Migración única: `20261101012214_InitialProductionBaseline`, la definición inicial vigente de todo el esquema,
incluidos los catálogos GLOBAL con todas sus correcciones SRI (`HasData`) y los objetos raw SQL de la tabla siguiente.
La geografía INEC llega aparte, por el único script de `Seeding/InstallData` (CGE 2026). No existe upgrade-path:
una BD creada con una cadena anterior (p. ej. `20261021162651_…`) falla de forma explícita en `MigrateAsync`
(tablas ya existentes) y se recrea con autorización del propietario.

Consolidación del 2026-11-01 (decisión del propietario): sustituye la baseline `20261021162651_…` y sus tres
incrementales del 2026-10-31 (documentos físicos F-1..F-5, designaciones fiscales R21/R22 y retransmisión corregida
R12). Verificada contra un oráculo (PostgreSQL 16 desechable: cadena anterior de 4 migraciones frente a la migración
única): catálogo de PostgreSQL idéntico (2985 columnas, 547 restricciones —PK/FK/CHECK/UNIQUE/EXCLUDE—, 887 índices,
6 triggers, 3 funciones con cuerpo idéntico, extensiones `btree_gist`/`pg_trgm`, 217 tablas) y hash de datos de las
217 tablas idéntico (independiente del orden de filas y columnas). Única diferencia de `pg_dump --schema-only`: orden
físico de las columnas antes añadidas con `AddColumn` en `company` y `electronic_documents`, sin efecto.
`sri_normative_source.introduced_in_migration` conserva el nombre `InitialProductionBaseline`.

ERP ZH V1 utiliza esta migración como única cadena para una instalación nueva (`dotnet ef database update` o
`MigrateAsync` al arrancar la API). El índice `ux_cash_sessions_open_per_company_user` sobre
`(tenant_id, company_id, user_id)`, único y filtrado por `status = 1`, las estructuras de Compras y los objetos raw SQL
se conservan íntegramente. La consolidación no incorpora mecanismos de compatibilidad ni reparaciones de instalaciones
anteriores.

Los archivos de migración se guardan con LF (`.gitattributes`): los raw string literals de C# trasladan el fin de línea al cuerpo de las funciones plpgsql.

#### Objetos raw SQL (fuera del modelo EF)

El model snapshot no los conoce: una baseline regenerada con `dotnet ef migrations add` los omite en silencio. Viven al final del `Up` de la baseline (el `Down` los elimina en orden inverso) y los vigilan `ERP.Architecture.Tests/RawSqlDatabaseObjectsSurviveMigrationSquashTests` (existen en las migraciones, y todo objeto raw —`CREATE …` (incluido `CREATE TABLE`) o `ALTER TABLE … ADD CONSTRAINT`— está registrado) y `ERP.Infrastructure.Tests/Persistence/RawSqlDatabaseObjectsBaselineIntegrationTests` (existen físicamente, con su definición —cuerpo vigente de cada función incluido—, en una BD recién migrada). Al consolidar: copiar la **versión vigente** de cada objeto (la última `CREATE OR REPLACE`), no la de su primera migración.

| Objeto | Tipo | Motivo |
|--------|------|--------|
| `uq_mbp_identification` | Índice único | ADR-BP-03; columna del owner + owned type, EF no lo expresa |
| `enforce_purchase_expense_exclusivity()` | Función plpgsql | Exclusividad Compra↔Gasto por AccessKey (bloquean solo compras Draft/Confirmed y gastos no Cancelled) |
| `tr_expense_purchase_exclusivity` / `tr_purchase_expense_exclusivity` | Triggers | Invocan la función en `expense_documents` / `purchase_invoices` |
| `pg_trgm` | Extensión | `EF.Functions.TrigramsSimilarity` en Item Matching |
| `ix_items_short_name_trgm` / `ix_items_description_trgm` | Índices GIN trigram | Item Matching por similitud |
| `uq_items_tenant_company_sku` | Índice único | A1; SKU único por tenant+empresa (sku vive en el owned type `ItemCode`) |
| `ck_items_nature` | CHECK | A1; `nature IN ('Product','Service')` (string en el modelo) |
| `a1_item_barcode_unique()` + `a1_variant_barcode_unique` / `a1_packaging_barcode_unique` | Función plpgsql + triggers | A1; barcode único por empresa entre variantes y empaques (advisory lock) |
| `a1_inventory_product_scope()` + `a1_stock_product_scope` / `a1_movement_product_scope` | Función plpgsql + triggers | A1; inventario solo acepta Products de la misma empresa |
| `ex_accounting_periods_company_no_overlap` | EXCLUDE gist | ACCOUNTING-07; sin períodos solapados por empresa (`btree_gist` sí está modelada) |
| `background_job_progress` | Tabla | ADR-043; cursor durable de los jobs recurrentes (`BackgroundJobProgress`), sin entidad EF |

Reset local recomendado: `scripts/dev-launcher.ps1` (reset completo: drop + migraciones + first-run
sobre `erp_zh_dev`; la conexión sale de los user-secrets de ERP.API).

### SQL fuera de EF (mapa único)

| Ubicación | Rol |
|-----------|-----|
| `Migrations/*.cs` | Schema oficial (incluye `HasData()` de catálogos SRI globales) |
| `Seeding/Global/GlobalBootstrapOrchestrator.cs` + `Seeding/Global/Steps/*BootstrapStep.cs` | Único orquestador del bootstrap global (una vez por instalación, en cada arranque): `NavigationBootstrapStep` (navegación/permisos del Platform Kernel desde `KernelRegistry.cs`) e `InstallDataBootstrapStep` (geografía INEC CGE 2026, `Seeding/InstallData/001_inec_cge_2026_geography.sql`) |
| `Seeding/CompanyBootstrapOrchestrator.cs` + `Seeding/Steps/*BootstrapStep.cs` | Único orquestador del bootstrap por empresa nueva, un step por dominio (13 steps; inventario y atomicidad en [`Seeding/README.md`](../backend/src/ERP.Infrastructure/Seeding/README.md)) |

### Naming schema

- FK/index: `_tenant_` no `_subscriber_` (índices existentes con `_subscriber_` en su nombre son residuo legacy — la columna real ya es `tenant_id`, ver "Trampas de nombres")
- SRI empresa: `billing_settings` (no es billing SaaS)

---

## RLS

> 🚧 **Futuro / no implementado (verificado 2026-07-23).** Row Level Security a nivel PostgreSQL **no existe** en el código actual: no hay `CREATE POLICY`, no hay `FORCE ROW LEVEL SECURITY`, y la clase `EnterpriseBaselineRowLevelSecurity` mencionada en revisiones anteriores de este documento **no existe** en el repositorio (verificado contra `ErpDbContextModelSnapshot.cs` y `InitialEnterpriseBaseline.cs`). El único mecanismo de aislamiento realmente activo hoy son los filtros globales de EF Core (`ITenantScopedEntity`/`ICompanyOperationalEntity`) — ver secciones "Principios" y "EF Core" arriba.

Lo que sí existe hoy (confirmado en código) es la infraestructura de variables de sesión por conexión, aunque **ninguna política RLS las consume todavía**:

| Variable | Propósito | Estado |
|----------|-----------|--------|
| `app.tenant_id` | Aislamiento tenant | ✅ Seteada en cada conexión (`DbSessionContextApplicator`) |
| `app.company_id` | Aislamiento company | ✅ Seteada en cada conexión (`DbSessionContextApplicator`) |
| `app.is_platform_admin` | Bypass operador platform (`'true'`) | No verificado en esta auditoría — no confirmar como implementado sin revisión adicional |

Componentes reales confirmados: `ISessionContext`, `HttpSessionContext`, `DbSessionContextApplicator`, `PostgreSqlSessionContextInterceptor`.

### Tablas con RLS (diseño futuro, no implementado)

Diseño propuesto para cuando se implemente RLS — **no ejecutar como si existiera**:

| Tabla | Lógica propuesta |
|-------|--------|
| `master_business_partners`, tablas de ventas/inventario | admin OR (`tenant_id` + `company_id` opcional) |
| `sales_invoice` | admin OR `company_id` |

### Jobs Hangfire

Antes de acceso BD: `JobTenantContext`, `JobCompanyContext` (ERP por company).

RLS (una vez implementado) **no reemplazaría** `CompanyScopeBehavior`, filtros EF, guards JWT — estos ya son el mecanismo real vigente.

| Síntoma | Revisar |
|---------|---------|
| Resultado vacío tenant | `ICurrentTenant` / filtros EF (no RLS — aún no existe) |
| Job sin filas | contexto job (`JobTenantContext`/`JobCompanyContext`) |
| Operador platform bloqueado | `IPlatformQueryAccessor` / guards de autorización |

---

## Referencia de tablas

**Scope** = clave hoy. **Target** = post Phase 6.

### Platform e IAM

| Tabla | Propósito | Scope |
|-------|-----------|-------|
| `tenants` | Contenedor multiempresa (raíz) | tenant |
| `company` | Empresa fiscal | `tenant_id` |
| `company_user_memberships` | Usuario ↔ company | `company_id` |
| `identity_users` | Identidad única | platform / hint tenant |
| `refresh_tokens` | Refresh sesión | user |
| `access_profiles` | Perfiles rol | `tenant_id` |
| `user_activity` | Auditoría | `tenant_id` |

### Suscripciones y billing SaaS (histórico, eliminado FASE 1)

Ver [`docs/archive/SAAS-COMMERCIAL.md`](./archive/SAAS-COMMERCIAL.md): `commercial_plans*`, `subscriber_subscriptions`, `saas_billing_*`, `payment_provider_*`. Tablas no presentes en el esquema actual.

### ERP — ventas, compras, inventario, contabilidad

| Área | Tablas (ej.) | Scope hoy | Target |
|------|--------------|-----------|--------|
| Ventas | `master_business_partners`, `sales_bill`, `sales_invoice`, `sales_note` | `tenant_id` | `company_id` |
| Compras | `purchase_order`, `purch_bill`, `suppliers` | `tenant_id` | `company_id` |
| Inventario Wave 1 | items/warehouse/stock (nombres físicos reales no verificados en esta auditoría) | `tenant_id` + `company_id` (Wave 1 completada, ver `STATUS.md`) | `company_id` |
| Contabilidad / caja | `accounts`, `journal_entries`, `bank_account` | `tenant_id` | `company_id` |

### Configuración

| Tabla | Nota |
|-------|------|
| `billing_settings` | SRI RIDE — **no** SaaS billing |
| `tenant_custom_menus` | Menú JSON por tenant |

### Trampas de nombres

| Nombre | Significado |
|--------|-------------|
| `billing_settings` | Config FE empresa |
| `saas_billing_invoices` | Facturas plataforma — **no existe** en el esquema actual (Control Plane SaaS eliminado FASE 1, ver [`docs/archive/SAAS-COMMERCIAL.md`](./archive/SAAS-COMMERCIAL.md)) |
| `tenants` | Contenedor multiempresa vigente — **no** `subscribers` (nombre retirado) |

Detalle columnas: `ErpDbContextModelSnapshot.cs` o `\d table` en psql.

## Excepción puntual ICE-CAPITALIZADO-TRAZABILIDAD-01 (2026-12-08)

Autorizado por el propietario: `journal_entry_lines.amount_kind integer NULL` se incorpora a la única
baseline `20261101012214_InitialProductionBaseline`, Designer, snapshot y configuración EF.
Una instalación nueva lo crea automáticamente, conservando todos los objetos raw SQL.
El propietario confirma la actualización de `erp_zh_dev` mediante el SQL puntual autorizado:
`amount_kind integer` nullable, sin default; 110 líneas históricas conservadas, cero reclasificadas
e historial de migraciones intacto. Baseline inicial consolidada validada y revalidación PostgreSQL
1/1 PASS. CLOSED técnico autorizado; evidencia completa en
[entrega focal](evidence/ICE-CAPITALIZADO-TRAZABILIDAD-01.md).
El archivo temporal local `scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql` permanece disponible
exclusivamente para el propietario y excluido del commit mediante `.gitignore`. No es un recurso
versionado ni dependencia de las pruebas: la prueba incorpora SQL equivalente y conserva las
verificaciones de estructura, datos e historial. La excepción no crea un upgrade-path general ni
migraciones incrementales. Las instalaciones nuevas crean el campo desde la baseline sin SQL adicional.
La validación visual manual no está acreditada.
