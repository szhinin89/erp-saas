# Empleados V1 — Evidencias y referencias de aceptación

Empleados V1 CLOSED por el propietario, EMP-E1–EMP-E7 cerradas, CI #1244 SUCCESS (2026-11-26).
La ruta se conserva por referencias de ADR-050 y sus evidencias; no contiene instrucciones de implementación.
Comportamiento único: [Empleados](../../functional/employees.md). Decisiones y restricciones:
[ADR-050](../../decisions/ADR-050-employees-v1-architecture.md). Gates, commits, CI y límites:
[STATUS](../../../STATUS.md). Trabajo abierto: [WORK_QUEUE](../../agent/work-queue.md).

## Verificación de referencia EMP-E1

Autorización del propietario para lectura de código, 2026-11-24. No se ejecutaron suites,
compilaciones ni cambios de base. La tabla acredita los mecanismos examinados a esa fecha;
las brechas de implementación de aquel examen no constituyen pendientes del módulo CLOSED.
La implementación vigente se consulta en la SSOT.

| # | Punto verificado | Mecanismo observado / evidencia |
|---|---|---|
| 1 | Migraciones y baseline | Una sola migración `20261101012214_InitialProductionBaseline` (+ snapshot) como única cadena, sin upgrade-path ([DATABASE](../../database/database.md#migraciones)). Los objetos raw SQL viven al final de `Up` (con su `Down`), con `btree_gist` modelada (`HasPostgresExtension`). Dos commits posteriores la editaron en sitio (`72a9afc3d`, `f4f04c272`). `dotnet ef migrations add` omite el SQL crudo. El registro es doble: diccionario `RequiredRawSqlObjects` y prueba «todo objeto raw está registrado» (`RawSqlDatabaseObjectsSurviveMigrationSquashTests`) y definición física en `RawSqlDatabaseObjectsBaselineIntegrationTests` (ya cubre un `EXCLUDE … daterange(…,'[]')`). `xmin` con `IsRowVersion` confirmado (`AccountingOperationalPolicyConfiguration`). |
| 2 | Nombres e identificadores | [naming](../../architecture/naming.md): `snake_case`, índices `ix_/ux_/uq_`, FK `fk_*` con `_tenant_`. Precedentes: `ex_accounting_periods_company_no_overlap`, `ck_items_nature`, `uq_mbp_identification`; tablas `master_business_partners` e `identity_users` (destinos de FK). Longitudes: motivo en texto libre `HasMaxLength(500)` (`Payment.reverse_reason`, `JournalEntry.reverse_reason`). |
| 3 | Errores y HTTP | `ApiErrorCategory` (10): Validation 422, BusinessRule 400, Duplicate 409, NotFound 404, Authentication 401, Authorization 403, Infrastructure 503, Integration 502, RateLimit 429, InternalError 500 (`ApiErrorStatus`). Los códigos son constantes `SCREAMING_SNAKE_CASE` en clases anidadas de `ApiResponseCodes`, con entrada obligatoria en `MessageCatalog` (prueba «una entrada por código»). Comunes ya existentes: `CONFLICT`, `UNIQUE_VIOLATION`, `CONCURRENCY_CONFLICT` (Duplicate) y `DOMAIN_RULE_VIOLATION` (**Validation, 422**, no 400). |
| 4 | Controllers, rutas y paginación | `[ApiController] [Route("api/v1/…")] [Authorize]` + política por acción `perm:{Const}`; MediatR; `ToOkOrBadRequest`; `PagedResult<T>`. Paginación con **dos convenciones**: `skip/take` (`BusinessPartnersController`) y `page/pageSize` (`ActivityController`). Los controllers deben ser delgados (`ApiControllerGuardrailTests`). `[AppFeature]` en controllers de menú. |
| 5 | Locks | `pg_advisory_xact_lock(int4,int4)` vía `ExecuteSqlInterpolatedAsync`; clave = (hash del namespace UTF-8, hash de `Guid.ToByteArray()`); hash estable `h=17; h=h*31+b` copiado en cada repositorio (`AccountingOperationalPolicy`, `AccountRepository`, `JournalEntry`, `DocumentSequence`); exige transacción activa (lanza si no) y omite en no relacional. Variantes: `hashtext()` (`CompanyRepository`) y `hashtextextended` bigint (`InventoryCostLedger`). |
| 6 | Capas y puerto de BP | `LayerDependencyTests`: Domain sin EF/ASP.NET/Infrastructure; Application sin Infrastructure/EF; Infrastructure sin API. No hay regla que impida a Employees usar interfaces de dominio de MasterData. `IBusinessPartnerRepository` (filtro de tenant) ofrece `GetByIdAsync` y `GetDisplayInfoByIdsAsync` → `BusinessPartnerDisplayInfo(Id, TradeName, LegalName, IdentificationNumber, IdentificationType)`, que coincide con la proyección mínima de P-05. `PlatformQueryAccessor.AsPlatformQuery()` es `internal` de `ERP.Infrastructure`. |
| 7 | Búsqueda de usuarios (Access) | `GET api/v1/admin/iam/memberships/lookup?username=` (exacto, ≤50; clase con `access.company_user_memberships.view`): devuelve `UsernameLookupDto(IdentityUserExists, FullName, Membership)`; una cuenta global o de otro tenant responde como inexistente. `GET …/memberships` lista las de la empresa con `IdentityUserId`, `Username`, `FullName`, `IsActive` (sin búsqueda ni paginación). Puerto de dominio `IAccessRepository`: `GetCompanyUserMembershipAsync(companyId, userId)`, `GetUserByIdAsync`, `GetActiveGlobalUserIdsAsync`. |
| 8 | Wizard de BP | `MasterDataPartnerWizard` declara `type Role = "customer" \|
| 9 | Kernel | Los módulos se descubren por reflexión (`[Module]` en `Kernel/Modules/*Module.cs`, 12 hoy); `KernelRegistryTests` no afirma el total (solo módulos concretos); `Controller_perm_policies_exist_in_KernelRegistry_Permissions` exige que toda policy exista; los permisos se toman de las constantes de `Kernel/Permissions`. |
| 10 | Normalizador | Solo existe `PurchaseLineNormalizer` (local de Compras); no hay normalizador compartido de nombres (confirmado). |
| 11 | Pruebas de arquitectura | `RawSqlDatabaseObjectsSurviveMigrationSquashTests`, `IgnoreQueryFiltersAuditTests`, `KernelControllerPolicyTests`, `ApiControllerGuardrailTests`, `TenantIsolationInvariantTests` (INV-A1..E2: `CompanyId` sin setter público, no anulable, hereda tenant). Las clases nuevas de `ERP.Infrastructure.Tests` deben asignarse en `tools/ci/backend-test-groups.json`. |

**Decisiones aprobadas por el propietario (2026-11-24) sobre los puntos que E1 planteó** (no reabren ADR-050 ni amplían el alcance):
1. Se mantiene la baseline inicial única vigente, **sin migraciones incrementales** (punto 1).
2. Se reutiliza `CONCURRENCY_CONFLICT`; no se crea `EMPLOYEE_CONCURRENT_MODIFICATION` (punto 3).
3. Las fechas inválidas de entrada (`EMPLOYEE_INVALID_DATE`) se tratan como `Validation` (HTTP 422) (punto 3).
4. Paginación `skip/take` (punto 4).
5. `BpEmployment`: clave de bloqueo determinista que combina `TenantId` y `BusinessPartnerId`, conforme al patrón de hash existente (punto 5).
6. Vincular usuarios exige los permisos de Empleados (`employees.link-user`) y el de consulta de membresías (`access.company_user_memberships.view`) (punto 7).
7. No se pueden vincular cuentas globales (punto 7).
8. `IEmployeeDirectory.ListAsync` incluye el filtro `specialtyId`.
9. No se modifica `IgnoreQueryFiltersAuditTests` ni su allowlist si el uso de `AsPlatformQuery()` cumple los controles existentes (punto 6); la entrada prevista para E3 queda sin efecto salvo que la guardia deba llamar `IgnoreQueryFilters()` directamente.
10. Se mantiene el bloqueo preventivo de baja con asignaciones futuras (EMP-BR-23) hasta que el propietario defina el procedimiento de regularización.

## Límites de la aceptación

IEmployeeDirectory está entregado, con PostgreSQL 13/13, resolución DI y Architecture 158/158 PASS,
commit b78edc11a9350f3a148a03c649ccd69e621b4609, CI #1242 SUCCESS (segundo intento).
El primer intento falló por Test8_D/OriginFinalized de Compras; causa raíz no confirmada.
No acredita integración con Spa. EMP-E7: c0e175b1e, CI #1244 SUCCESS; #1243 falló por dos filas
faltantes en el snapshot app-features, corregidas sin ampliar alcance. La aceptación visual/funcional
fue del propietario; T-14 conserva la limitación de no tener prueba automatizada de responsive.
No se reabren decisiones aprobadas ni se autorizan ampliaciones de nómina, clínica o Spa.

<a id="empleados-v1--plan-de-implementación-completado--closed-emp-e1-a-emp-e7"></a>
<a id="reglas-transversales"></a>
<a id="emp-e0--documentación"></a>
<a id="emp-e1--verificaciones-técnicas-solo-lectura"></a>
<a id="resultado-de-la-ejecución-de-emp-e1-2026-11-24-solo-lectura-de-código-verificación-técnica-no-implementación"></a>
<a id="emp-e2--base-entidades-períodos-catálogos-auditoría-y-permisos"></a>
<a id="emp-e3--protección-de-businesspartner-autorización-separada-masterdata-y-allowlist"></a>
<a id="emp-e4--alta-y-edición-de-la-ficha-primera-parte-del-ciclo-laboral"></a>
<a id="emp-e5--asignaciones-laborales-y-ciclo-laboral-completo-baja-y-reincorporación"></a>
<a id="emp-e6--vinculación-y-desvinculación-de-usuarios"></a>
<a id="emp-e6b--contrato-iemployeedirectory-para-spa"></a>
<a id="emp-e7--frontend-kernel-y-launcher"></a>
<a id="condiciones-de-cierre-del-módulo"></a>
