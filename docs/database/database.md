# Base de datos — PostgreSQL

PostgreSQL **16**, conforme al [stack oficial](../development/development.md#stack-oficial). ORM: **EF Core 10**.
Naming `snake_case`; esquema global y scopes: [Canonical Model Map](../architecture/architecture.md#canonical-model-map).

Relacionado: [system-overview.md](../architecture/system-overview.md), [IDENTITY.md](../security/identity.md), [DEVELOPMENT.md](../development/development.md).

---

## Principios

| Principio | Implementación |
|-----------|----------------|
| Esquemas y scopes | [Canonical Model Map](../architecture/architecture.md#canonical-model-map), incluido `global` |
| Clave Tenant | `tenant_id` |
| Clave ERP | `company_id` |
| Migraciones | Solo EF Core |
| Seguridad fila | Filtros EF (RLS: no implementado — ver sección RLS) |

### EF Core

| Artefacto | Ruta |
|-----------|------|
| DbContext | `ERP.Infrastructure/Persistence/ErpDbContext.cs` |
| Configurations | `Persistence/Configurations/**` |
| Interceptor | `PostgreSqlSessionContextInterceptor` |
| Snapshot | `Migrations/ErpDbContextModelSnapshot.cs` |

Filtros y aislamiento: [security.md](../security/security.md).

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

ZH-LABEL-ENGINE-01 L1 (2026-12-16): ampliación local de la baseline, Designer y
snapshot con cinco tablas Labels. Se conserva íntegro el SQL preexistente; no se
agregan objetos raw ni migraciones incrementales. Ver [contrato Labels](../architecture/label-engine.md#implementación-local-l1).
No aplicada a bases operativas; revisión independiente aprobada; CI remoto y gate del propietario pendientes.

PRICING-PRESENTATIONS-01 F1 (2026-12-29): ampliación de la baseline, Designer y snapshot con `presentation_prices` y
`presentation_price_audit`, y las claves alternativas de `item_packaging_levels`, `price_lists` y `price_list_items` que
exigen sus FK compuestas. Se conserva íntegro el SQL preexistente, sin objetos raw ni migraciones incrementales. No
aplicada a bases operativas.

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
Los catálogos de Ítems por empresa (2026-12-31, [ADR-040](../decisions/ADR-040-item-company-scope-inventory-nature.md)) están incorporados en la misma
baseline, sin migración adicional; una base creada antes requiere adaptación manual, no aplicada a bases operativas.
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
| `Seeding/CompanyBootstrapOrchestrator.cs` + `Seeding/Steps/*BootstrapStep.cs` | Único orquestador del bootstrap por empresa nueva, un step por dominio (13 steps; inventario y atomicidad en [`Seeding/README.md`](../../backend/src/ERP.Infrastructure/Seeding/README.md)) |

### Naming schema

- FK/index: convenciones en [naming.md](../architecture/naming.md#base-de-datos).
- SRI empresa: `billing_settings` (no es billing SaaS)

---

## RLS

Row Level Security de PostgreSQL **no está implementado**. Existe infraestructura
para aplicar contexto de sesión por conexión: `ISessionContext`, `HttpSessionContext`,
`DbSessionContextApplicator` y `PostgreSqlSessionContextInterceptor`. Las variables
`app.tenant_id` y `app.company_id` transportan ese contexto, pero ninguna política
RLS las consume; su existencia no constituye aislamiento mediante RLS.
No se afirma que `app.is_platform_admin` esté operativo: no hay evidencia acreditada
para hacerlo en esta documentación.

Seguridad, filtros EF, guards y contexto tenant/company/branch:
[security.md](../security/security.md). Jobs: [backend.md](../architecture/backend.md#background-processing).

---

## Referencia de tablas

El modelo físico vigente se consulta en [ErpDbContext](../../backend/src/ERP.Infrastructure/Persistence/ErpDbContext.cs),
sus [configuraciones EF](../../backend/src/ERP.Infrastructure/Persistence/Configurations),
el [snapshot](../../backend/src/ERP.Infrastructure/Migrations/ErpDbContextModelSnapshot.cs)
y la baseline única de [Migraciones](#migraciones). Scopes y catálogos:
[Canonical Model Map](../architecture/architecture.md#canonical-model-map).
Estos artefactos sustituyen los inventarios históricos de tablas y columnas no verificados.

### Platform e IAM

Identidad y aislamiento: [security.md](../security/security.md). Estructura: [architecture.md](../architecture/architecture.md).

### Suscripciones y billing SaaS

Fuera del ERP Core. Frontera vigente ERP FIRST:
[architecture.md](../architecture/architecture.md#frontera-erp--platform-bloqueante--ver-adr-erp-002).
Estado oficial de integración: [STATUS](../../STATUS.md).

### ERP — ventas, compras, inventario, contabilidad

Modelo EF y baseline indicados arriba; contratos de dominio en el [índice canónico](../architecture/README.md).

### Configuración

Modelo EF y [Canonical Model Map](../architecture/architecture.md#canonical-model-map).

### Trampas de nombres

`billing_settings` es configuración fiscal de empresa, no billing SaaS. Terminología vigente:
Tenant; convenciones en [naming.md](../architecture/naming.md#base-de-datos).

## Excepción puntual ICE-CAPITALIZADO-TRAZABILIDAD-01 (2026-12-08)

Autorizado por el propietario: `journal_entry_lines.amount_kind integer NULL` se incorpora a la única
baseline `20261101012214_InitialProductionBaseline`, Designer, snapshot y configuración EF.
Una instalación nueva lo crea automáticamente, conservando todos los objetos raw SQL.
El propietario confirma la actualización de `erp_zh_dev` mediante el SQL puntual autorizado:
`amount_kind integer` nullable, sin default; 110 líneas históricas conservadas, cero reclasificadas
e historial de migraciones intacto. Baseline inicial consolidada validada y revalidación PostgreSQL
1/1 PASS. CLOSED técnico autorizado; evidencia completa en
[entrega focal](../evidence/ICE-CAPITALIZADO-TRAZABILIDAD-01.md).
El archivo temporal local `scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql` permanece disponible
exclusivamente para el propietario y excluido del commit mediante `.gitignore`. No es un recurso
versionado ni dependencia de las pruebas: la prueba incorpora SQL equivalente y conserva las
verificaciones de estructura, datos e historial. La excepción no crea un upgrade-path general ni
migraciones incrementales. Las instalaciones nuevas crean el campo desde la baseline sin SQL adicional.
La validación visual manual no está acreditada.
