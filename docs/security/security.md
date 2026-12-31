# Seguridad — auth, tokens y multi-tenant

Canónico para identidad y aislamiento. Detalle descriptivo: `docs/security/identity.md`, `docs/security/auth/refresh-rotation.md`. Reglas PR: [PR-RULES-CATALOG.md](../architecture/pr-rules-catalog.md).

---

## Multi-tenant (innegociable)

- `TenantId` desde **JWT/contexto**, nunca como autoridad desde body/query en operaciones tenant-scoped.
- Filtros globales EF por tenant en lecturas.
- Índices únicos con `TenantId` cuando la unicidad es por empresa.
- Cross-tenant solo en flujos plataforma / operador platform autorizados.
- Frontend: no enviar `tenantId` en formularios tenant-scoped.
- URLs: no UUID tenant en query — ver [SaaS — IDs sensibles fuera de la URL](#saas--ids-sensibles-fuera-de-la-url) más abajo.

### Aislamiento entre empresas del mismo tenant

Una empresa no consulta, modifica, usa ni afecta datos operativos de otra, aunque compartan tenant. Solo se comparten los datos TENANT (p. ej. BusinessPartner, `ITenantScopedRequest`) y GLOBAL/plataforma expresamente definidos.

- La empresa activa llega en `X-Company-Id` (`ICurrentCompany`) y **no es autoridad por sí sola**: la valida `CompanyScopeBehavior` vía `ICompanyAccessGuard` (empresa del tenant, operativa y con membership activa del usuario, o operador autorizado) para todo request `ICompanyScopedRequest` / `IRequiresCompanyContext` / `IBranchScopedRequest`. Rechazo: 403 `COMPANY_SCOPE_FORBIDDEN`. Un `ExplicitCompanyId` del cliente debe coincidir con la empresa activa.
- Los filtros globales EF por empresa (`ICompanyOperationalEntity`, `ICompanyScopedEntity`) usan esa misma empresa activa, fail-closed sin contexto; no reemplazan la validación de membership.
- La autorización `perm:*` (`RuntimePermissionAuthorizer`, vía `CompanyContextProvider`) evalúa la membership y el perfil del usuario **en la empresa operativa** (SEC-04):
  - Con `X-Company-Id` presente, solo vale una membership activa del usuario en esa empresa y del tenant del JWT; si no existe, el request se rechaza con 403 `COMPANY_SCOPE_FORBIDDEN` (mismo contrato que `CompanyScopeBehavior`), **sin fallback** a otra empresa del usuario. Sin header, la empresa operativa es la única membership activa del usuario en el tenant; con varias, no hay empresa operativa y se niega.
  - El bypass Admin (`*`) corresponde solo al rol `Admin` **de la membership de la empresa operativa**: ser Admin en A no concede privilegios en B. El rol del JWT (emitido para la empresa de apertura de sesión) nunca es autoridad de permisos. La única excepción transversal es el administrador global en modo operador, validado por `IOperatorCompanyAccessPolicy` (`operator_mode` + `GlobalUserRole` Admin activa).
  - `GetMyPermissions`, el contexto de sesión (roles/permisos), la navegación y la regla anti-escalamiento de `UpsertProfilePermissions` aplican la misma regla (`OperationalCompanyContext.HasAdminBypass`).
  - `perm:*` no reemplaza la validación de scope: **toda operación COMPANY expuesta por la API declara su marcador** o, como única alternativa existente, valida con el guard explícito en el handler (`RequireCurrentCompanyAsync` / `RequireMembershipAsync`, p. ej. perfil de empresa). Excepción conocida: `CreateCompanyUserPreferences`, consumidor interno sin endpoint propio (riesgo registrado en [STATUS](../../STATUS.md#riesgos-y-limitaciones-vigentes)).
  - Una escritura sobre una empresa pedida por id (`RequireMembershipAsync`), que puede no ser la del `X-Company-Id`, exige además el permiso de la operación en esa empresa (Admin de su membership, operador autorizado o perfil con el permiso): `perm:*` solo lo evaluó en la empresa operativa. La identidad de empresa no se edita por id desde el contexto del tenant: el administrador de la empresa edita razón social y nombre comercial solo de la empresa activa (`PUT /companies/profile`, sin id en el contrato) y el RUC y el estado solo los edita Admin Global (`PUT /admin-core/companies/{id}`).
- **Perfiles de acceso por empresa (SEC-05).** `AccessProfile` es una entidad operativa de empresa (`TenantId + CompanyId`, `ICompanyOperationalEntity`, filtro EF fail-closed). Cada empresa tiene perfiles propios: dos empresas pueden usar el mismo nombre (único por `tenant_id + company_id + name`) sin compartir identidad ni permisos.
  - Consultar, crear, editar, desactivar y asignar permisos a un perfil exige empresa activa validada (`IRequiresCompanyContext`) y resuelve el perfil con tenant + empresa activa; un perfil de otra empresa no existe para la operación. Los cambios solo invalidan cachés de permisos y navegación de esa empresa.
  - Una membership solo recibe perfiles de su misma empresa: lo valida `UpsertCompanyUserMembership` (perfil existente, activo y de la empresa) y lo garantiza en base de datos la FK compuesta `company_user_memberships (company_id, profile_id) → access_profiles (company_id, id)`.
  - Un perfil desactivado no concede permisos efectivos: la resolución runtime (`IEffectivePermissionKeysProvider`) solo carga permisos de un perfil activo de la empresa de la membership. La revocación frente a la caché de permisos sigue el contrato SEC-06 (siguiente punto).
- **Revocación de permisos con caché (SEC-06).** Una revocación confirmada no sigue autorizando por una entrada obsoleta de la caché de permisos efectivos (`IEffectivePermissionKeysProvider` → `IPermissionsCacheService`, TTL 300 s); un fallo de infraestructura nunca se convierte en concesión.
  - Membership revocada o inactiva y administrador global en modo operador no dependen de la caché: `RuntimePermissionAuthorizer` resuelve membership y operador desde BD en cada request (SEC-04) antes de consultar permisos.
  - Una entrada solo es válida si coincide con el perfil vigente de la membership y con las versiones actuales de tenant, empresa y usuario, sin invalidación en curso. Se publica con las versiones observadas **antes** de cargar la BD (nunca con las vigentes al escribir) y solo si ese sello tiene menos de 60 s: una carga iniciada antes de una invalidación nace obsoleta.
  - Toda mutación que cambia permisos efectivos (permisos o estado de un perfil → alcance empresa; asignación, rol, perfil o revocación de membership → alcance usuario) persiste dentro del protocolo de `IPermissionsCacheInvalidator`, vía `PermissionsCacheInvalidation.RunAsync`: (1) marcar el alcance como "invalidación en curso" **antes** de persistir — si no se puede, no se persiste nada y se responde 503 `PERMISSIONS_INVALIDATION_UNAVAILABLE`; (2) persistir; (3) incrementar la versión y retirar la marca. Si (3) falla, la marca permanece: mientras exista, ninguna instancia usa ni publica entradas de ese alcance (resuelve desde BD), y se responde 503 `PERMISSIONS_INVALIDATION_INCOMPLETE` (cambio guardado, propagación en modo protegido). La marca expira a los 900 s, cuando ya no puede quedar ninguna entrada publicada con datos anteriores (60 s de sello + 300 s de TTL).
  - Versiones y marcas son atómicas: con Redis, scripts Lua sobre el `IConnectionMultiplexer` único del host (claves `{erp:permissions}:*`, sin expiración las versiones; una versión perdida se re-inicializa por encima de la anterior); sin Redis, contadores del proceso.
  - Fallo de lectura de caché → se resuelve desde BD sin publicar; fallo de escritura → se ignora (no publicar nunca concede); fallo de invalidación → `false` visible (log Error + métrica) con el efecto anterior.
  - **Despliegue:** con más de una instancia de API, Redis es obligatorio y el despliegue declara `Redis:Required=true` (el host no arranca sin conexión Redis); la caché en memoria solo se admite en un despliegue de instancia única. La cantidad real de instancias es configuración del entorno, fuera del repositorio.
  - **Contrato del Redis de autorización (opción A).** PostgreSQL es la autoridad; Redis nunca recupera un estado anterior ni expulsa marcas o versiones: `maxmemory-policy noeviction`, `save ""` (sin RDB), `appendonly no` (sin AOF), nodo primario sin réplicas conectadas (sin réplica asíncrona que pueda promoverse atrasada). Todo Redis configurado es el de autorización.
    - **Impide el arranque** (API y worker, `PermissionsCacheRedisStartupValidator` → `PermissionsCacheRedisGuarantee`, conexión efímera en modo admin con `CONFIG GET` + `INFO replication`): cualquier propiedad incompatible, Redis inaccesible, o `CONFIG`/`INFO` no disponibles (no verificable = no conforme). Un Redis gestionado que bloquee `CONFIG` no es compatible tal cual: requiere una verificación equivalente aprobada por el propietario.
    - **En ejecución**: Redis caído → lecturas desde BD, invalidación que no puede iniciarse → 503 sin persistir; memoria llena con `noeviction` → las escrituras fallan (mismo efecto fail-closed), nunca se expulsa una marca. Un reinicio sin persistencia vacía Redis: todo se lee de BD.
    - **Solo operativo** (configuración y supervisión, fuera del alcance del arranque): que nadie cambie la configuración después de arrancar (`CONFIG SET`), que no se restaure un respaldo de Redis ni se promueva una réplica, monitoreo de memoria (`used_memory` frente a `maxmemory`) y alertas de disponibilidad de Redis.
  - `UpsertCompanyUserMembership` valida todo (incluidas las sucursales) antes de persistir y persiste membership, sucursales y preferencias en una transacción (la ambiente si existe, p. ej. alta de usuario): un fallo de preferencias revierte el cambio de rol/perfil.
  - Anti-escalamiento en memberships (mismo bypass `OperationalCompanyContext.HasAdminBypass` y mismo criterio de alcance que `UpsertProfilePermissions`): solo un Admin de la empresa o el administrador global en modo operador asigna, modifica o retira el rol Admin (incluida la revocación de una membership Admin); un usuario no Admin con permisos delegados no modifica su propia membership ni asigna un perfil con permisos que él no tiene efectivos en esa empresa.
- **Identidades globales y alcance IAM empresarial (IAM-V1-F1).** Única regla en `IamIdentityScope` (Application/Access); identidad global = `GlobalUserRole` activo, nunca por username, email o perfil. Las identidades no guardan tenant: su pertenencia sale de sus memberships.
  - Desde cualquier sesión de empresa (incluido el modo operador) una cuenta global es invisible y no administrable: listado de usuarios, búsqueda por username, vinculación, cambio de rol/perfil, revocación, contraseña temporal, sucursales, preferencias, sesiones (listado, estadísticas, cierre). Su membership (p. ej. Admin de la primera empresa de First Run) y su autorización operativa no cambian; se administra solo desde Admin Core.
  - Administrable = membership en la empresa operativa y no global. Vinculable (agregar un usuario existente) = alguna membership en una empresa del mismo tenant y no global; una identidad de otro tenant nunca es visible ni vinculable.
  - Fuera de alcance responde exactamente igual que «no existe» en cada endpoint: lookup `identityUserExists=false`; vincular, revocar y contraseña temporal 404 «Usuario no encontrado.»; sucursales/preferencias y cierre de sesión su 404 habitual. Crear usuario con username o email ocupado (únicos en todo el sistema) responde 409 con un mensaje genérico único; ese conflicto es el único indicio residual de existencia.
  - Sesiones administrativas: siempre la empresa operativa; un `companyId` de la query no amplía el alcance.
  - Actividad por entidad (`GET /admin/activity/entity`, `IRequiresCompanyContext`): `UserActivity` solo guarda `TenantId`, así que la entidad consultada debe pertenecer a la empresa operativa, verificada con los repositorios de alcance de empresa existentes: `Branch`/`Warehouse` por `GetByIdForCompanyAsync`; `BusinessPartner` es dato TENANT compartido; `IdentityUser`/`CompanyUserMembership` deben ser administrables (nunca una cuenta global); cualquier otro tipo es fail-closed. Fuera de alcance responde lista vacía, igual que una entidad sin actividad. Los registros hechos por una cuenta global se muestran con actor neutro «Administración del sistema». El registro de auditoría se conserva íntegro en base.
  - `CompanyAdministratorInvariant`: el administrador global no cuenta como administrador propio. Una empresa administrada solo por el global puede recibir su primer Admin; desde entonces no se puede retirar al último Admin no global activo (además de la regla base de no quedar sin ningún Admin).
  - **Administrador inicial de empresa y credenciales temporales (IAM-V1-F3).** Al crear una empresa desde Admin Core (`POST /api/v1/companies`, política `CompanyProvisioning`) se puede registrar un administrador inicial (usuario, nombres, apellidos, correo; sin contraseña): empresa, bootstrap, `IdentityUser` con `RequirePasswordReset`, membresía `Admin` sin perfil y acceso a la sucursal principal se confirman en una sola transacción (`CompanyProvisioningService.CreateManagedCompanyAsync`). La contraseña temporal la genera el backend (`TemporaryPasswordGenerator`, CSPRNG); solo su hash se persiste y el texto plano existe únicamente en la respuesta de creación (`Cache-Control: no-store`), nunca en consultas posteriores, almacenamiento del navegador, logs ni auditoría. El primer ingreso reutiliza el flujo `RequiresPasswordReset` / `complete-password-reset`. Usuario y correo duplicados responden 409 genérico (comprobación previa, dentro de la transacción y violación de índice único ante concurrencia). Sin administrador inicial el contrato de integración/E2E no cambia. Las altas de empresa de un mismo tenant se serializan con el lock de aprovisionamiento por tenant (`pg_advisory_xact_lock`, el mismo de `EnsureDefaultCompanyAsync`) para que no se interbloqueen al sembrar datos de nivel tenant. Recuperación: `GET/POST /api/v1/admin-core/companies/{id}/administrators[...]/temporary-password` (política `PlatformAdmin`, solo administradores no globales con membresía `Admin` activa de esa empresa; cualquier otro caso es 404 uniforme): nueva contraseña, `RequirePasswordReset`, revocación de refresh tokens y sesiones (`IUserAccessRevocationService`) y auditoría (`UserActivity` `company.admin.password-regenerate`, sin contraseña ni hash) en una sola transacción; se muestra una sola vez.
  - Pruebas: `IamIdentityIsolationHttpTests` (PostgreSQL: dos tenants, varias empresas, global, Admin empresarial, operativos) y `AdminUserSessionIntegrationTests`.
- **Administración de usuarios y perfiles (IAM-V1-F2).**
  - «Administrador de empresa» es la presentación de `Role = Admin` (acceso total por su función, `HasAdminBypass`); «Usuario operativo» es `Role = User` (acceso según su perfil). Única presentación: `modules/access/roleLabels.ts`. No existe un perfil «Administrador de empresa» ni otra fuente de privilegios administrativos; un perfil con todos los permisos asignado a un `User` no equivale a la función (no puede asignar ni retirar el rol Admin).
  - Toda asignación operativa nueva exige perfil — alta, vinculación, reactivación o paso de Administrador de empresa a operativo (`UpsertCompanyUserMembershipHandler.OperationalProfileRequiredMessage`, 422). Un operativo activo existente sin perfil se conserva y puede editarse; la UI lo señala «sin acceso».
  - Contraseña temporal: `POST /admin/iam/users/{username}/assign-temporary-password` exige solo `access.identity_users.assign_temporary_password` (la clase `IdentityUsersController` exige únicamente sesión; `access.identity_users.create` es exclusivo de `POST /admin/iam/users`).
  - Asignación de permisos: marcar todo el catálogo pide confirmación y guardar un perfil con más de la mitad de los permisos muestra un aviso explícito, además de las diferencias respecto de lo guardado. El resumen «Este perfil concede» (pantallas y acciones por módulo) se deriva del mismo catálogo del Kernel.
  - Pruebas: `IamIdentityIsolationHttpTests` (contraseña temporal sin permiso de crear; alta y vinculación sin perfil), `UpsertCompanyUserMembershipHandlerTests`, `GetPermissionCatalogHandlerTests` y las pruebas frontend de `modules/access`.
- `ITenantScopedRequest` valida solo el tenant: no se usa para leer ni escribir datos de una empresa. `UpdateCustomerRoleConfigValidator` comprueba códigos en catálogos de la empresa del contexto sin revelar los de otra: el permiso del endpoint (SEC-04) rechaza un `X-Company-Id` sin membership activa antes del validator, y sin header la consulta no devuelve filas.
- **Catálogo de sucursales y bodegas (BRANCH-ADMIN-CATALOG-ACCESS-REVIEW-01).** Listar y editar sucursales (`settings.branches.*`) y listar, crear y editar bodegas (`inventory.warehouses.view/create/update`) es administración **company-wide**: lo autoriza el permiso en la empresa operativa (Admin de la membership, operador autorizado o perfil con el permiso), no la asignación de sucursales del usuario (`CompanyUserBranch`). La sucursal destino de una bodega debe ser de la empresa activa (422 si no). Habilitar y deshabilitar una bodega son branch-scoped: solo sobre bodegas de la sucursal activa (404 en otra). Una sucursal o bodega de otra empresa no existe para la operación. La configuración por sucursal (bodega por defecto) sigue exigiendo la sucursal de la ruta vía `IBranchAccessGuard`. Pruebas: `BranchWarehouseCatalogAccessHttpTests`.
- Guardrail: `INV_E2` (`TenantIsolationInvariantTests`) exige marcador explícito, de cualquier scope, en los namespaces COMPANY que enumera; no cubre todos los módulos ni distingue un marcador TENANT puesto por error.

### Prohibiciones backend (resumen)

- `IgnoreQueryFilters()` sin `PlatformQueryReason`
- `company_id` del body como autoridad de tenant
- Rutas con `tenantId` para operaciones del tenant autenticado

---

## Tokens

| Token | Almacenamiento | Rotación |
|-------|----------------|----------|
| Access JWT | Memoria SPA (+ espejo Zustand no persistido) | Corta (config JWT) |
| Refresh opaco | Cookie **httpOnly** `Path=/api` | Cada uso (family chain) |

### Prohibido

- Refresh token en `localStorage` / `sessionStorage`
- Revocar todos los tokens del usuario en replay de una sola familia

---

## Identidad técnica de integración (ZH-PLATFORM-F2 — IMPLEMENTADO)

Autenticación entre aplicaciones para `/api/integration/v1/*` ([F0-D03](../platform/erp-platform-integration-architecture.md#f0-d03--seguridad-de-integración)).
Separada de la autenticación humana: no usa usuarios, sesiones, `AdminGlobalCore` ni RBAC `perm:*`, y
no los modifica. Contrato HTTP: [contracts.md § Integration API](../integration/contracts.md#integration-api--apiintegrationv1).

**Esquema `IntegrationBearer`** (`ERP.API/Integration/IntegrationAuthentication.cs`), JWT HS256 con la
biblioteca existente:

| Elemento | Valor |
|---|---|
| Clave | `Integration:SigningKey` (Base64, ≥ 32 bytes), exclusiva; si coincide con `Jwt:SecretKey` la integración se deshabilita |
| Emisor / audiencia | `zh-erp-integration` / `zh-erp-integration-api` (distintos de los humanos) |
| Vigencia | 10 minutos fijos; tolerancia de reloj 30 s; firma, algoritmo (`HS256` únicamente), emisor, audiencia y expiración obligatorios |
| Claims | `sub` = actor técnico (Guid), `client_id`, `cver` (versión de credencial), un `scp` por scope, `jti`, `iat`/`nbf`/`exp`; sin `tenant_id` ni rol |

- El esquema por defecto sigue siendo el humano. Un token técnico responde 401 en la API funcional
  ordinaria y en Admin Core; un token humano responde 401 en la integración, aunque traiga claims de
  integración (`integration_api`, `client_id`, `scp`). El claim `integration_api` ya no concede nada.
- **Revalidación por petición** (`OnTokenValidated` → `IntegrationClientRegistry.Check`): el cliente
  debe existir, estar habilitado y conservar la misma `cver` y el mismo actor. El scope efectivo es el
  del token **y** de la configuración vigente.
- **Emisión** (`POST /api/integration/v1/token`, `IntegrationTokenService`): credenciales de cliente
  (`clientId` + `clientSecret`); sin refresh tokens. El ERP solo guarda el verificador SHA-256 del
  secreto (secretos de 256 bits generados con CSPRNG, comparación en tiempo constante; un cliente
  desconocido recorre la misma comparación). Todo rechazo (cliente desconocido o deshabilitado, secreto
  incorrecto, integración deshabilitada) responde el mismo 401 `INTEGRATION_INVALID_CLIENT`. Límites
  (429 `RATE_LIMITED`; ventana atómica distribuida existente, Redis entre instancias, con el patrón
  reserva/devolución de SEC-A01):
  - por IP (`integration-token-ip`, por instancia);
  - **intentos fallidos por par identidad técnica + IP** (`TokenFailuresPerClientAndIpPerWindow`, 5):
    se reserva antes de verificar y se devuelve si las credenciales son válidas; cuenta igual exista o
    no el cliente. Agotado, ese par recibe 429 incluso con el secreto correcto; otras IP de la misma
    identidad no se ven afectadas, de modo que un tercero sin el secreto no bloquea a la identidad
    legítima;
  - **emisiones por identidad técnica** (`TokenRequestsPerClientPerWindow`, 10): solo cuentan tras
    credenciales válidas.
- **Clientes por configuración** (sin tablas): `Integration:Clients:n` con `ClientId`, `ActorId`,
  `Enabled` (false por defecto), `CredentialVersion` (≥ 1), `Kind`, `Scopes`, `TenantScope`,
  `ExcludedTenantIds`, `CompanyScope`, `SecretHashes:m` (`Sha256`, `NotAfterUtc` opcional) y, solo para
  `Financial`, `Finance` (F5-A). Generación
  de material: `dotnet ERP.API.dll integration-generate-credentials` (no arranca el host ni usa la base;
  imprime secreto, verificador y una clave de firma una sola vez).
- **Fail-closed sin impedir el arranque**: sección ausente, `Enabled` distinto de `true`/`false` o
  `false`, clave ausente, corta, no Base64 o igual a la humana, clave anterior sin límite, límite no
  entero positivo, instante no convertible o sin zona, `ProtectedTenantIds` ausente o inválido →
  integración deshabilitada. Un cliente inválido (formato de `ClientId`, actor, `Enabled` o
  `CredentialVersion` no convertibles, `Kind` no exacto, scope no admitido para su `Kind`, ámbito
  inválido o contradictorio, verificador inválido o ausente, `ClientId`/actor duplicados) se descarta sin
  afectar a los demás. Se registra el ajuste y el problema, nunca su valor.
- **Recarga** (`IntegrationClientRegistry`): enlaza la sección `Integration` de nuevo en cada recarga de
  la configuración, bajo su propio control de errores, y **siempre** sustituye la instantánea: una
  configuración que pasa a ser inválida revoca de inmediato las credenciales anteriores y una válida las
  restablece. No usa `IOptionsMonitor`: con él, un valor no convertible lanza dentro del callback de
  recarga antes de notificar (quedarían vigentes las credenciales anteriores) y, dentro de una lista, el
  binder descarta en silencio el elemento; el registro detecta ese descarte y lo registra.

**Rotación y revocación** (efectivas en cada instancia cuando esa instancia carga la configuración
nueva: recarga en caliente de archivos de configuración o reinicio si llega por variables de entorno;
hasta entonces esa instancia aplica la anterior. No es una revocación instantánea global):

| Acción | Cómo | Efecto |
|---|---|---|
| Revocar un cliente | `Enabled=false` o incrementar `CredentialVersion` | Tokens ya emitidos rechazados en la siguiente petición (401); no se emiten nuevos con la versión anterior |
| Retirar un scope | Quitarlo de `Scopes` | 403 inmediato aunque el token lo incluya |
| Rotar el secreto | Añadir un verificador nuevo, cambiar el secreto en Platform, retirar el anterior (o fijar su `NotAfterUtc`) | Transición sin corte |
| Rotar la clave de firma | Clave actual → `PreviousSigningKey` con `PreviousSigningKeyNotAfterUtc` obligatorio (≥ 10 min + tolerancia); clave nueva en `SigningKey` | La anterior solo valida hasta su límite; solo la vigente firma |
| Cerrar toda la integración | `Integration:Enabled=false` | Todo 401 |

**Scopes**: uno por operación (`IntegrationScopes`): `integration.catalog.read`, `integration.tenants.{create,read,activate,suspend}`,
`integration.companies.{create,read,activate,suspend}` (F3 añade `integration.entitlements.{write,read}`, F4-A
`integration.usage.read` y F4-B `integration.provisioning.{create,read,invite,activate}`). Cada acción declara la política general
`IntegrationApi` (identidad técnica vigente, nunca suficiente por sí sola) y la de su scope
(`integration-scope:<scope>`); leer no autoriza escribir y crear no autoriza activar ni suspender.
Familia financiera `integration.finance.*` exclusiva de la identidad `Financial` (F5-A:
`context.read` con operación; `invoices.*` y `collections.*` reservados, sin endpoint): ver
[Frontera financiera](#frontera-financiera-zh-platform-f5-a).

**Ámbito tenant/empresa** (`IntegrationAccessScope`, comprobado en los handlers con el tenant real del
recurso leído de la base de datos, nunca con datos de la petición):

- `TenantScope` `["*"]` o lista de ids; `CompanyScope` `["*"]` o lista de ids. El tenant global
  (`Guid.Empty`), `Integration:ProtectedTenantIds` (tenants propios de ZH) y `ExcludedTenantIds` nunca
  entran en el ámbito, ni con comodín. Sin `ProtectedTenantIds` la integración no se habilita (ni con
  listas explícitas). Una identidad administrativa no puede listar un tenant protegido ni permitir y
  excluir a la vez el mismo tenant (cliente inválido). Una empresa listada se evalúa siempre por su
  tenant real: nombrar la empresa de ZH en `CompanyScope` no concede acceso.
- Crear tenants exige comodín de tenants (403 en otro caso). Crear empresas exige el tenant en ámbito
  y comodín de empresas. Fuera de ámbito responde 404, igual que inexistente (sin enumeración).
- **Alta de empresa (D2)**: tenant activo; `creatorRole` exactamente `Admin`; creador existente,
  activo, sin `GlobalUserRole` activo (AdminGlobalCore) y con membresía activa en una empresa del mismo
  tenant. Todo rechazo ocurre antes de aprovisionar (422 uniforme, sin revelar la causa) y no deja
  efectos. El aprovisionamiento (`CompanyProvisioningService`) no cambia; la invitación del
  administrador y el alta de la primera empresa de un tenant nuevo las resuelve F4-B
  ([Aprovisionamiento automatizado](#aprovisionamiento-automatizado-zh-platform-f4-b)).
- **Separación administrativa/financiera**: `Kind` `Administrative` solo admite scopes
  administrativos y no admite sección `Finance`; `Financial` solo financieros, con un único tenant que
  debe ser protegido (ZH), una única empresa explícita (la facturadora), sin comodines ni exclusiones, y
  su contexto facturador en `Finance` (F5-A). Una identidad financiera no tiene ámbito administrativo.

**Transporte**: `IntegrationTransportGuardMiddleware` rechaza HTTP en `/api/integration` con 403
`INTEGRATION_HTTPS_REQUIRED` antes de autenticar, leer el cuerpo o redirigir. `IsHttps` solo refleja
`X-Forwarded-Proto` de proxies declarados en `ForwardedHeaders` (sin proxy declarado se ignora). El
comportamiento HTTPS de las rutas humanas no cambia.

**Auditoría (D1)**: logs estructurados de la categoría `ERP.Integration.Security` (EventId 4300–4308):
token emitido/denegado, autenticación rechazada, scope denegado, operación rechazada (fuera de ámbito,
inexistente, creador o tenant inválido) y completada, configuración inválida y transporte rechazado,
con `client_id`, actor técnico, operación, tenant, empresa, resultado/motivo cerrado, instante UTC y la
correlación del `LogContext`. Nunca secretos, verificadores, claves ni tokens. El actor técnico se
persiste en `Tenant.CreatedBy/UpdatedBy` y `Company.UpdatedBy` (activar/suspender); `Company.CreatedBy`
sigue siendo el usuario creador. Sin tabla nueva en F2: la auditoría persistente del aprovisionamiento es `tenant_provisioning_events` (F4-B).
Almacenamiento y consulta: [despliegue](../deployment/README.md#integración-zh-platform-zh-platform-f2).

**ERP autónomo**: sin la sección `Integration` el ERP arranca y opera igual; no hay llamadas salientes
a Platform ni servicios nuevos. Pruebas: `IntegrationSecurityHttpTests` (PostgreSQL),
`IntegrationClientRegistryTests`, `IntegrationTokenServiceTests`, `IntegrationCompanyCreationSecurityTests`,
`IntegrationAccessScopeTests`.

## Cumplimiento comercial por tenant (ZH-PLATFORM-F3)

Implementado. Decisión: [ADR-055](../decisions/ADR-055-commercial-entitlements-local-enforcement.md)
(decisiones A–E del propietario). Contrato: [contracts.md](../integration/contracts.md#derechos-comerciales--apiintegrationv1tenantstenantidentitlements-zh-platform-f3);
despliegue: [deployment](../deployment/README.md#modalidad-de-despliegue-y-derechos-comerciales-zh-platform-f3).

**Modalidad.** `Erp:DeploymentMode` (`Standalone` por defecto, `ManagedSaaS`) + marca persistente
`deployment_mode_state` (`DeploymentModeGuard`, API y worker tras las migraciones). Con la marca: clave ausente
o inválida → ManagedSaaS (log crítico 4313); `Standalone` explícito → no arranca. Sin marca: inválida → no
arranca. Solo `deployment-mode-release --confirm` (fuera de línea) la libera, conservando la fila.
Standalone: `IExternalEntitlementService` sin restricciones y sin lecturas; nada de lo siguiente aplica.

**Proyección local** (`tenant_entitlement_projections`, una fila por tenant, FK a `tenants`; historial
`tenant_entitlement_projection_changes` de solo inserción con cambios efectivos). Publicación por
`PUT …/entitlements` (`integration.entitlements.write`, identidad técnica F2, ámbito de tenant: los protegidos
nunca están en ámbito). Transacción única: `SELECT … FOR UPDATE`, inserción `ON CONFLICT DO NOTHING` o
`UPDATE … WHERE version < nueva`; menor → stale; igual y mismo hash → duplicate (no amplía vigencia); igual
con otro hash → conflict. `historical_capabilities` acumula toda capacidad publicada (consulta histórica).
Integridad: autenticidad = canal `IntegrationBearer`; `content_hash` SHA-256 canónico solo identifica el
contenido. Auditoría: EventId 4309 (publicación), 4304 (rechazos con motivo cerrado), 4310 (acceso denegado),
4311 (acceso limitado), 4312/4313/4316 (modalidad), 4314 (contingencia), 4315 (caché no verificable).

**Estado efectivo** (`CommercialEntitlementSnapshot.Evaluate`, reloj en cada evaluación): `Suspended`/
`Restricted` expresos prevalecen siempre; `Active` vigente → active; vencida ≤ contingencia → contingency
(mismos derechos); después → expired (alcance de Restricted); sin proyección → missing (ningún derecho
comercial). Tenants en `CommercialEntitlements:ExemptTenantIds` (⊆ `Integration:ProtectedTenantIds`, decisión D)
y el tenant global: sin techo.

**Acceso por capacidad:** dependencias operativas y procesos internos siempre completos. Comercial:
completo si está contratada y el tenant admite operaciones nuevas; **limitado** si se retiró (está en el
histórico) o el tenant está restricted/suspended/expired; ninguno en otro caso. Con acceso limitado solo
pasan las acciones declaradas en `HistoryHandlersCsv` (consulta/exportación histórica real, decisión B),
`ContinuityHandlersCsv` (procesos iniciados) y `CorrectionHandlersCsv` (correcciones vinculadas a un
documento original, decisión A; nunca ventas o compras nuevas). Decisión C: la suspensión tiene ese alcance y
conserva inicio de sesión, seguridad y auditoría; no equivale a desactivar identidad, tenant ni empresa.

**Política canónica** (`CommercialOperationPolicy`, derivada del catálogo F1): acreditada → su capacidad;
inferida → techo del permiso exclusivo; compartida → cualquiera de sus capacidades compartidas declaradas;
con una dependencia operativa entre sus gobernantes → siempre disponible; ambigua → todas sus candidatas
(ninguna vigente); sin `perm:` → `SessionHandlersCsv` o `CommercialEnforcementExemptions` (sistema), y si no,
denegada. Roles del maestro compartido: asignar Cliente/Proveedor/Empleado exige su capacidad con acceso
completo. Indicadores del Dashboard: bloques sin acceso omitidos (`hiddenSections`).

**Puntos de cumplimiento:** `CommercialEntitlementMiddleware` (toda acción de controlador, tras autenticar y
antes de RBAC y del cuerpo; 403 `COMMERCIAL_CAPABILITY_UNAVAILABLE` o `COMMERCIAL_ACCESS_RESTRICTED`) y
`RuntimePermissionAuthorizer` (techo de permiso ANTES del bypass Admin: el Admin del tenant y el operador
global quedan sujetos). El techo de permiso de una capacidad limitada incluye solo los permisos de sus
acciones de excepción; la acción concreta la restringe el middleware. La excepción nunca concede: RBAC sigue
siendo obligatorio. Procesos internos (worker, cadenas de casos de uso) no cruzan la frontera HTTP.

**RBAC y UI:** asignaciones conservadas; una concesión nueva fuera del techo (también para Admin) no se guarda
(`rejected`, `commercial_capability_unavailable`); revocar siempre se permite; recuperar la capacidad no
concede permisos. Sesión, permisos propios y menú aplican el techo (el Admin recibe la lista concreta en vez
de `*`); la sesión expone `commercial`; el catálogo de permisos marca `commercialAccess` y
`commerciallyAssignable`; la auditoría de perfil marca `CommerciallyRestricted`.

**Caché y coherencia:** proyección en memoria del proceso por versión del alcance `entitlements:{tenant}`
(`PermissionsCacheVersionStore`, Redis entre instancias); una lectura de versión por petición y memo por
petición (`ICommercialAccessEvaluator`). Publicación con el protocolo SEC-06 (`PermissionsCacheInvalidation`):
Begin antes del commit (si falla, no se aplica: 503); Complete después; si Complete falla (Redis tras el
commit) la marca persiste hasta 15 min y todos los lectores leen PostgreSQL (503 `PERMISSIONS_INVALIDATION_INCOMPLETE`
informa que sí se aplicó). Un fallo al leer la versión también lleva a PostgreSQL. TTL 60 s solo como cota.
El menú guarda el estado comercial con el que se construyó y se descarta si cambia.

**Pruebas:** `CommercialEntitlementsHttpTests` (PostgreSQL real propio, 12), `CommercialEntitlementPolicyTests` (12),
`LocalProjectionEntitlementServiceTests` (4), `KernelCapabilityCatalogTests` (F3), regresiones de sesión, perfiles,
menú, catálogo e integración.

## Límites comerciales por tenant (ZH-PLATFORM-F4-A)

**IMPLEMENTADO, pendiente de auditoría independiente y aceptación.** Decisión: [ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md).
Contrato: [contracts.md](../integration/contracts.md#consumo-comercial--apiintegrationv1tenantstenantidusage-zh-platform-f4-a);
despliegue: [deployment](../deployment/README.md#instalación-inicial-y-paso-a-managedsaas-zh-platform-f4-a). Solo
ManagedSaaS y tenants no exentos; Standalone, el tenant global y los exentos (decisión D de F3) no se controlan.

**Fuente única.** Los límites viajan en la proyección F3 (`limits`: `companies`, `users`, `branches`,
`warehouses`; entero ≥ 0 o `"unlimited"`; los cuatro obligatorios, nunca se infiere ilimitado) y se
persisten en `max_*` (`NULL` = ilimitado) de la proyección y de su historial; entran en el hash canónico y en
el hash efectivo (un cambio de límites genera historial e invalidación).

**Consumo real (por tenant):** empresas con `is_active` (la suspensión operativa no libera cupo); identidades
distintas con al menos una membresía activa en una empresa del tenant, sin globales (rol global activo) ni
técnicas (`ActorId` de un cliente de integración); sucursales y bodegas activas. Los recursos obligatorios
del aprovisionamiento consumen cupo.

**Control** (`ICommercialLimitGuard`, único; persistencia y bloqueo en `CommercialUsageStore`): solo crear o
reactivar exige cupo; editar sin incrementar no. Exige transacción activa; toma el `pg_advisory_xact_lock` por
tenant de `AcquireDefaultProvisioningLockAsync` y lee proyección y consumo de PostgreSQL bajo ese bloqueo en la
transacción que confirma la escritura (nunca la caché). Estado sin incrementos (proyección ausente,
`restricted`, `suspended` o vencida tras la contingencia) → 403 `COMMERCIAL_LIMIT_UNAVAILABLE`; consumo + 1 >
límite → 409 `COMMERCIAL_LIMIT_EXCEEDED`. La excepción (`CommercialLimitExceededException`) revierte la
transacción; `DomainRuleBehavior` la convierte en el código. La publicación toma el mismo bloqueo antes del
`FOR UPDATE` (orden advisory → fila) y rechaza un límite inferior al consumo (422 `limit_below_usage`) sin
aplicar nada (D12): una reducción concurrente con una creación nunca deja el consumo sobre el límite.

**Puntos:** `CompanyProvisioningService` (empresa administrada y automática, incluida la auto-sanación del
login; membresía del creador; administrador inicial), `OrganizationBootstrapStep` (sucursal y bodega
principales solo al crearlas, sin duplicar consumo), `UpdateCompanyForAdminCoreHandler` (reactivación),
`UpsertCompanyUserMembershipHandler` (alta y reactivación, también desde `CreateSystemUserHandler`),
`CreateBranch`/`UpdateBranch`/`EnableBranch` y `CreateWarehouse`/`EnableWarehouse` (envoltura
`CommercialLimitGuardExtensions.IncreaseAsync`). Validaciones operativas, RBAC, aislamiento y bootstrap sin
cambios; un rechazo revierte el aprovisionamiento completo.

**First Run en ManagedSaaS:** sin bypass ni exención implícita. El tenant que crea no tiene proyección ni puede
estar exento de antemano: responde `COMMERCIAL_LIMIT_UNAVAILABLE` y revierte la instalación completa (el token
sigue vigente). Instalar en Standalone y pasar después a ManagedSaaS ([deployment](../deployment/README.md#instalación-inicial-y-paso-a-managedsaas-zh-platform-f4-a)).

**Pruebas:** `CommercialLimitsHttpTests` (PostgreSQL desechable, 16), `FirstRunCommercialLimitsPostgreSqlTests`,
`CommercialLimitGuardTests` (Application) y regresiones de F3, integración, OpenAPI y matriz de errores.

## Aprovisionamiento automatizado (ZH-PLATFORM-F4-B)

**IMPLEMENTADO, pendiente de auditoría independiente y aceptación.** Decisión: [ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md).
Contrato: [contracts.md](../integration/contracts.md#aprovisionamiento--apiintegrationv1provisioning-zh-platform-f4-b). Solo ManagedSaaS;
Standalone responde `PROVISIONING_NOT_APPLICABLE` y conserva First Run y el aprovisionamiento manual.

**Etapas** (`tenant_provisionings`, única por `(client_id, idempotency_key)`; transacción propia por etapa bajo
`SELECT … FOR UPDATE` de la fila, sin transacción global): solicitud → tenant (creado **inactivo**) → proyección
(mismo `PublishTenantEntitlementsCommand` F3, protocolo SEC-06) → empresa + bootstrap + administrador
(`CompanyProvisioningService`, H-16/H-25, límites F4-A) → invitación → credenciales → activación. Ante un fallo se
conservan las etapas confirmadas, nada se elimina y el tenant sigue bloqueado. Orden de bloqueos: fila del
aprovisionamiento → bloqueo comercial por tenant → proyección/invitación.

**Vencimiento y recuperación (F4B-01):** forma y hash canónico sin reloj; la vigencia de los derechos de la
solicitud solo se exige al registrar y al publicar su proyección. Completada → resultado idempotente sin cambios;
incompleta → conserva sus etapas y, sin la etapa 3 confirmada, la satisface solo una proyección posterior no vencida
publicada por F3 (si no, 409 `PROVISIONING_STAGE_CONFLICT` `entitlements_expired`). Etapa 4 y activación siguen
sujetas a la proyección vigente (F4-A).

**Bloqueo de acceso operativo:** el tenant inactivo (estado administrativo existente) impide login, refresh,
reautenticación, modo operador, recuperación de contraseña y `POST /companies`; `PUT …/tenants/{id}/activate`
rechaza un tenant con aprovisionamiento sin activar (409 `PROVISIONING_STAGE_CONFLICT`). Solo la activación del
aprovisionamiento lo habilita.

**Administrador inicial:** identidad nueva (nunca global, técnica ni adoptada por usuario o correo), creador de la
primera empresa (membresía `Admin`, sucursal principal); hash de un secreto aleatorio descartado hasta aceptar la
invitación. D2 se mantiene para `POST /companies`.

**Invitación** (`tenant_provisioning_invitations`): finalidad propia (no es recuperación de contraseña); token de 256
bits de un solo uso, 24 h, solo hash persistido (único), una viva por aprovisionamiento; solo en la respuesta de
emisión con `Cache-Control: no-store`; reemitir revoca. `POST /api/v1/auth/accept-invitation` (anónimo, límite por
IP `auth-refresh-ip`): consumo condicional y contraseña (política vigente) en una transacción, sin sesión; respuesta
uniforme `PROVISIONING_INVITATION_INVALID`. El flujo de contraseña temporal de Admin Core y Standalone no cambia.

**Activación:** bajo la fila y el bloqueo comercial F4-A: credenciales establecidas, administrador activo no global
con membresía `Admin` activa, empresa activa del tenant, derechos que admiten operaciones nuevas y consumo ≤ límites
(PostgreSQL). Repetirla no toca el tenant (nunca rehabilita una suspensión posterior). No habilita facturación
electrónica.

**Integración:** scopes `integration.provisioning.{create,read,invite,activate}`; crear exige comodín de tenants y de
empresas; las demás exigen el mismo cliente técnico y el tenant en ámbito (404 uniforme). Ese ámbito (protegidos y
excluidos incluidos) se comprueba antes de responder, registrar reintentos o ejecutar etapas de una solicitud existente
(también en `POST /provisioning`) y se revalida bajo el bloqueo de la fila en cada frontera; el rechazo no deja efectos
(F4B-02).

**Auditoría:** `tenant_provisioning_events` (solo inserción): solicitudes, reintentos, etapas, fallos, invitaciones
emitidas/revocadas/aceptadas/rechazadas y activación, con actor, tenant, empresa, correlación, motivo cerrado y
fecha; los fallos se escriben tras el rollback. Además, logs `ERP.Integration.Security` por operación. Nunca
contraseñas, tokens ni hashes.

**Pruebas:** `TenantProvisioningHttpTests` (PostgreSQL desechable, 23), `TenantProvisioningStandaloneTests`
(Application, 2) y regresiones de F2, F3, F4-A, identidad, OpenAPI y matriz de errores.

---

## Frontera financiera (ZH-PLATFORM-F5-A)

Estado: F5-A, F5-B1, F5-B2 y F5-C **implementadas, pendientes de auditoría**; F5 no completada (auditoría de F5-B2/F5-C
y F6 pendientes).
Decisión: [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). Contrato:
[contracts.md § Frontera financiera](../integration/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a).

- **Identidad `Financial`** (configuración protegida del despliegue, sin tablas): `TenantScope` con un único tenant
  de `ProtectedTenantIds`, `CompanyScope` con una única empresa explícita, sin comodines ni `ExcludedTenantIds`, y
  `Finance:BranchId`, `Finance:CashRegisterId`, `Finance:EmissionPointId` y `Finance:OperatorUserId` (F5-B1)
  explícitos, no vacíos, distintos entre sí y el operador distinto del actor técnico. Otra
  forma invalida el cliente al cargar (nunca autentica). Un cliente `Administrative` con `Finance` es inválido. La
  protección de los tenants de ZH frente a identidades administrativas no cambia.
- **Scopes**: `integration.finance.context.read` (F5-A), `integration.finance.invoices.{create,read}` (F5-B2: emisión y
  consulta de facturas; `invoices.create` autoriza además las operaciones internas de emisión del ejecutor, incluida
  la apertura de la caja dedicada) e `integration.finance.collections.{create,read}` (F5-C: registro y consulta de
  cobros bancarios; `collections.create` autoriza además el cobro interno del ejecutor). `HasScope` exige además que el
  scope sea de la familia del tipo de identidad.
- **Autorización por petición**: la política del scope financiero exige `IntegrationBearer`, identidad `Financial`
  vigente con contexto (`IntegrationFinancialIdentityRequirement`) y el scope; credencial, versión, actor y scopes
  se revalidan en cada petición. Identidad administrativa → 403 (evento 4317 `integration.finance.identity_denied`);
  token humano → 401; credencial revocada → 401.
- **Contexto**: solo desde la configuración vigente del cliente (`IIntegrationCallerContext.Financial`), validado en
  cada consulta contra la persistencia con consultas explícitas por tenant/empresa/sucursal. `X-Company-Id` y
  `X-Branch-Id` se descartan en `/api/integration/v1/finance` (`FinancialIntegrationContextIsolationMiddleware`).
  Company-readiness se evalúa dentro de `JobExecutionContext` con el tenant y la empresa del ámbito, abortando si
  el contexto ambiente no coincide; `ICurrentTenant`, `ICurrentCompany` e `ICurrentUser` no se sustituyen
  globalmente. No se simulan usuarios, JWT humanos, sesiones, roles AdminGlobal ni membresías.
- **Rechazo uniforme**: contexto incoherente con la persistencia (empresa de otro tenant, sucursal de otra empresa,
  caja de otra sucursal, punto no asociado) → 409 `INTEGRATION_FINANCE_CONTEXT_INVALID` sin motivo; el motivo
  cerrado queda en `integration.operation.rejected … reason=finance_context_invalid:<motivo>`.
- **Endpoints ordinarios**: el token financiero no autentica en la API humana (401) ni accede a operaciones
  administrativas de integración (403).
- **Pruebas:** `FinancialIntegrationContextHttpTests` (PostgreSQL desechable, 17), `FinancialIntegrationContextHandlerTests`
  (Application, 4), `IntegrationClientRegistryTests` (identidad financiera) y el guardrail de un scope por operación
  de `IntegrationSecurityHttpTests`.

### Identidad operativa de servicio y contexto de ejecución (ZH-PLATFORM-F5-B1)

Principio en F5-D13 ([contrato F0](../platform/erp-platform-integration-architecture.md#decisiones-complementarias-f5-f5-decisions-01));
modelo de identidad en [IDENTITY.md](identity.md#modelo-backend-identity_users).

- **Identidad de servicio** (`IdentityUserKind.Service`): persistente, auditable, sin credenciales interactivas ni
  rol global; excluida de login, login global, refresh, reautenticación, recuperación/asignación/cambio de
  contraseña, invitaciones, tokens humanos, `UserSession` y de la administración IAM (puntos centrales en
  [IDENTITY.md](identity.md#modelo-backend-identity_users)). La crea y revoca solo el comando protegido
  `financial-service-identity-provision`/`-deactivate` (tenant protegido, actor humano AdminGlobalCore, `--confirm`).
- **Revalidación por ejecución** (`FinancialContextValidator`, compartido con la consulta F5-A): identidad técnica
  `Financial` vigente; contexto F5-A coherente; identidad operativa existente, de servicio, sin rol global, con
  membresía `User` (nunca Admin) exclusiva en la empresa facturadora → si no, configuración inválida (409
  `INTEGRATION_FINANCE_CONTEXT_INVALID`). Identidad o membresía inactivas, perfil ausente, inactivo o ajeno al
  tenant/empresa configurados (F5B1-02, consulta acotada por id, tenant y empresa), sucursal no autorizada,
  sesión de caja incompatible o caja ocupada → indisponibilidad (`finance.operator*`, `finance.cashSessionIncompatible`,
  `finance.cashRegisterInUse`) y la ejecución se rechaza (`INTEGRATION_FINANCE_EXECUTION_REJECTED`).
- **Contexto de ejecución** (`IFinancialOperationExecutor`, `FinancialExecutionContext`): `AsyncLocal` acotado, sin
  anidamiento, que `CurrentUserService`/`CurrentTenantService`/`CurrentCompanyService`/`CurrentBranchService` leen
  con prioridad sobre claims, encabezados y contextos de job; se cierra al terminar y no contamina ejecuciones
  concurrentes. Cada solicitud corre en un ámbito de DI propio por el pipeline MediatR (CompanyScope/BranchScope con
  `CompanyAccessGuard`/`BranchAccessGuard`), solo si figura en la **lista cerrada** (`FinancialAutomationOperation`),
  la identidad técnica concede su **scope** (F5B1-01: `IIntegrationCallerContext.HasScope`, misma validación que
  F2/F5-A — token y configuración vigente) y la identidad operativa tiene su permiso `perm:*`
  (`IRuntimePermissionAuthorizer`, sin bypass Admin). Un cliente con solo `context.read` no ejecuta escrituras. No modifica
  el principal técnico, no emite JWT humanos ni crea `UserSession`; actor técnico y operativo se auditan por separado
  (evento 4318 `integration.finance.execution`). En F5-B1 ningún endpoint usa el ejecutor.
- **Caja dedicada**: caja y punto solo de la configuración; solo cuenta una sesión abierta de la identidad operativa
  en esa caja, sucursal y punto (`OpenCompatible`, verificada con `CurrentCashSessionService`); nunca se usa una
  sesión de otro usuario. Lista cerrada F5-B1: `OpenCashSessionCommand` sobre la caja configurada con importe **cero**
  (sin efectivo físico), scope `integration.finance.invoices.create` y permiso `caja.open`. El ciclo de
  apertura/cierre y su coordinación con operaciones reales quedan para F5-B2.
- **Pruebas:** `FinancialServiceIdentityHttpTests` (PostgreSQL desechable, 20), `IdentityUserKindTests` (Domain, 4),
  `AccessTokenServiceTests`, `IntegrationClientRegistryTests` y las regresiones de F2, F5-A, IAM, Auth y jobs.

### Facturación electrónica integrada (ZH-PLATFORM-F5-B2)

Decisión: [ADR-058 § F5-B2](../decisions/ADR-058-financial-integration-security-boundary.md); contrato en
[contracts.md § Frontera financiera](../integration/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a).

- **Autorización:** política del scope (`invoices.create`/`invoices.read`) + identidad `Financial`; cada operación
  interna pasa por el ejecutor (scope técnico, revalidación de contexto e identidad operativa, permiso `perm:*` de la
  identidad operativa, guards de empresa/sucursal). Los endpoints ordinarios de Ventas siguen sin aceptar tokens técnicos.
- **Sin sustituciones:** el emisor, el contexto, el comprobante 01, el IVA (del ítem), la forma de cobro Crédito y su
  forma de pago SRI los resuelve el ERP. Cliente (activo, rol cliente del tenant), servicios (naturaleza Servicio,
  activos, vendibles, de la empresa facturadora), condición de pago crédito y punto electrónico se validan con
  consultas acotadas; un incumplimiento responde 422 `INTEGRATION_FINANCE_INVOICE_INVALID` con motivo cerrado.
- **Idempotencia y aislamiento:** correlación única por obligación en la instalación; nunca se redirige a otra empresa
  emisora (409 `…_ISSUER_MISMATCH`; la consulta responde 404); contenido distinto 409 `…_CONFLICT`; concurrencia 409
  `…_IN_PROGRESS`. Rechazos del motor de Ventas: 422 `INTEGRATION_FINANCE_INVOICE_REJECTED`.
- **Vínculo borrador ↔ obligación (F5B2-01/02/03):** `sales_invoices.financial_correlation_id`, inmutable y con índice
  único parcial, se fija solo en el servidor dentro del `INSERT` del borrador a partir de la correlación que el
  ejecutor validó (mismo tenant/empresa, no autorizada); ningún body ni endpoint ordinario de Ventas lo fija. La base
  impide un segundo borrador aunque venza el arrendamiento; notas y referencias comerciales nunca son autoridad. Un
  rechazo con borrador vinculado conserva su huella: solo se recupera esa operación y el contenido distinto es 409.
- **Alcance V1:** solo solicitudes individuales confirmadas por un operador de Platform (F5-D10); la recuperación
  idempotente no autoriza nuevas facturas.
- **Sin efectivo ni cobros:** venta a crédito con la forma de cobro Crédito como marcador de cartera; sin `TenderedAmount`
  ni detalles de cobro (lista cerrada). La caja dedicada se abre en cero y no se cierra automáticamente.
- **Auditoría:** eventos 4304/4305 (`finance.invoices.create`/`read`) y 4318 por operación interna, con actor técnico y
  operativo separados; la correlación conserva ambos.
- **Pruebas:** `FinancialInvoiceIntegrationHttpTests` (PostgreSQL desechable, 17).

### Cobros integrados (ZH-PLATFORM-F5-C)

Decisión: [ADR-058 § F5-C](../decisions/ADR-058-financial-integration-security-boundary.md); contrato en
[contracts.md § Frontera financiera](../integration/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a).

- **Autorización:** política del scope (`collections.create`/`collections.read`) + identidad `Financial`. El cobro y la
  lectura del resultado pasan por el ejecutor: lista cerrada ampliada solo con `RegisterCollectionCommand` (scope
  `collections.create`, permiso `finance.create`) y `ReadFinancialCollectionResultQuery` (scope `collections.read`,
  permiso `finance.view`), con revalidación de contexto e identidad operativa y guard de empresa. Los endpoints
  ordinarios de Finanzas siguen sin aceptar tokens técnicos.
- **Sin sustituciones:** cliente, empresa, factura, cartera e identificadores de cuota se resuelven server-side desde
  la obligación facturada por F5-B2 en la empresa facturadora vigente (consultas acotadas por tenant y empresa); la
  solicitud nunca los aporta como autoridad.
- **Destino bancario:** forma de cobro activa, no física (`AffectsPhysicalCash=false`), no crédito y de detalle
  transferencia o tarjeta; cuenta bancaria activa de la empresa facturadora con cuenta contable imputable y activa. La
  lista cerrada rechaza cualquier `CashRegisterId` (efectivo/cajas humanas) y exige cuenta bancaria, forma de pago e
  intención. No se abren ni cierran sesiones de caja.
- **Idempotencia (sin arrendamientos):** `financial_collection_correlations` (única por operación externa) fija al
  registrarse un `ClientRequestId` estable y la empresa original; la barrera definitiva es la idempotencia existente
  del motor (`uq_payments_tenant_client_request_id` en el mismo SaveChanges que cobro, CxC, asiento y outbox). Misma
  operación y contenido → el cobro existente (reintento, concurrencia, respuesta perdida, rotación de credenciales);
  contenido distinto → 409 `…_CONFLICT`; otra empresa → 409 `…_ISSUER_MISMATCH` (la consulta responde 404).
- **Cartera:** total, parcial o por cuotas; nunca superior al saldo ni excedente convertido en anticipo. La
  concurrencia sobre la misma CxC la resuelve el bloqueo existente del motor.
- **Auditoría:** `finance.collections.create`/`read` (4304/4305) y 4318 por operación interna, con actor técnico y
  operativo separados; la correlación conserva ambos y el último motivo de rechazo.
- **Pendientes (fuera de F5-C):** reversas, anticipos, retenciones, conciliación bancaria y lista de cuentas bancarias
  autorizadas por cliente técnico; se tratan con los procedimientos ordinarios del ERP.
- **Pruebas:** `FinancialCollectionIntegrationHttpTests` (PostgreSQL desechable, 12) y
  `FinancialCollectionIntegrationTests` (Application, 5).

---

## Refresh rotation

- Rotación atómica en PostgreSQL: `RefreshTokenRepository.TryRotateAsync` bloquea la fila del
  predecesor con `FOR UPDATE` dentro de la transacción y recarga la entidad seguida por EF antes
  de validar su estado. Revocación e inserción del sucesor se confirman juntas: dos consumidores
  del mismo token solo pueden crear un sucesor, incluso con contextos precargados o instancias
  distintas de API. Los semáforos del proceso no sustituyen esta garantía de persistencia.
- **FamilyId** por sesión/dispositivo
- Reuso benigno (< grace) → 401 sin revocar familia
- Reuso sospechoso → `RevokeFamilyAsync` (no logout global)
- Multi-tab: Web Locks `erp-refresh` + BroadcastChannel `erp.auth`
- Frontend: solo `authRefreshManager`
- El interceptor HTTP consulta `frontend/src/modules/lib/authRefreshPolicy.ts`: las rutas
  públicas, incluidas `global-login` y `complete-password-reset`, propagan su 401 sin
  refresh automático, reintento ni limpieza de sesión. Un 429 directo tampoco inicia
  refresh ni logout. Los 401 de solicitudes protegidas conservan el refresh y un único reintento.

---

## Login

- Login unificado tenant vía `/api/v1/auth/login` (incluye operador platform cuando aplica).
- Logout: `fullLogout()` — stores, sessionStorage, BC `logout`, cookie vía API.

Detalle endpoints y claims: `docs/security/identity.md`.

### Límites de intentos de login (SEC-A01 — IMPLEMENTACIÓN V1 CLOSED / VERIFICACIONES DE DESPLIEGUE PENDIENTES)

`POST /api/v1/auth/login` y `POST /api/v1/auth/global-login` pasan por `ILoginAttemptThrottle`
(`LoginAttemptThrottle`) en el controller **antes** del handler; handlers, BCrypt, JWT, refresh y
sesiones no cambian. Ambas rutas comparten contadores (prefijo `erp:auth:login:`, claves con
SHA-256 del usuario normalizado y de la IP, nunca en claro) y configuración (`LoginThrottle`).

- **Contadores** (ventana fija alineada de `WindowMinutes`, el número de ventana forma parte de la
  clave): K1 cuenta + IP (`AccountIpLimit`, siempre activo), K2 IP (`IpLimit`, 0 = desactivado),
  K3 cuenta (`AccountLimit`, 0 = desactivado).
- **Admisión atómica**: `DistributedFixedWindowRateLimit.TryReserveAllAsync` comprueba todos los
  contadores y solo entonces reserva uno en cada uno (Lua con Redis; lock único en el respaldo en
  memoria). Un rechazo no modifica ni crea ningún contador.
- **Concurrencia**: `ConcurrencyLimiter` único por instancia (`MaxConcurrentVerifications`,
  `QueueLimit`, `MaxQueueWaitMilliseconds`), pedido después de la reserva; sin permiso se devuelve la
  reserva.
- **Liberación**: solo un login exitoso devuelve la reserva (`ReleaseAllAsync`, nunca negativo; una
  liberación tardía no toca la ventana siguiente). Credenciales inválidas, otros fallos, excepciones
  o cancelación durante el handler la conservan hasta que vence la ventana. No hay bloqueo
  permanente.
- **Respuestas**: límite excedido o sin capacidad → 429 `RATE_LIMITED`; Redis configurado pero
  inaccesible → 503 `LOGIN_THROTTLE_UNAVAILABLE` sin verificar la contraseña. Sin Redis
  configurado, el respaldo en memoria solo se usa en Development/Testing; en otro entorno → 503.
- **IP y esquema del cliente**: `Connection.RemoteIpAddress` y el esquema de la conexión.
  `X-Forwarded-For` y `X-Forwarded-Proto` solo se procesan desde `ForwardedHeaders:KnownProxies`
  (IPs)/`KnownNetworks` (CIDR); vacío por defecto = no se procesan (entradas en blanco se ignoran);
  sin loopback implícito; `ForwardLimit = 1`. El middleware va primero del pipeline, antes de
  HTTPS, autenticación y rate limiting. Con TLS terminado en el proxy, `X-Forwarded-Proto=https`
  mantiene `Request.IsHttps` (cookie de refresh `Secure`, sin bucle de `UseHttpsRedirection`); un
  origen no declarado no puede falsificar IP ni esquema.
- **Riesgo residual aceptado**: sin cookie de dispositivo, un atacante que conoce un usuario puede
  bloquearlo temporalmente desde cualquier origen al llenar K3, y desde la misma IP al llenar K1.

**Código preparado y probado (SEC-A01-INFRA-01):** procesamiento de `X-Forwarded-Proto` y
parametrización Compose de `ForwardedHeaders__*`, `LoginThrottle__*`, `Redis__Required` y
`AllowedHosts`.

**Gates pendientes antes de producción (verificación en el servidor):** valores definitivos de
concurrencia y cola (`t_bcrypt` medido en el hardware real); IP real del cliente verificada detrás
del proxy y `KnownProxies`/`KnownNetworks` reales antes de activar K2; Redis disponible y
`Redis:Required` acorde al número de instancias; `AllowedHosts` con el dominio real. **Obligaciones de
despliegue:** HTTPS público, API y base de datos sin exposición directa innecesaria, Redis sin
puerto público, `/metrics` inaccesible públicamente, y proxies confiables configurados antes de
confiar en cabeceras reenviadas.

---

## Roles — fuente única (`SecurityRoles` / `isAdminRole`)

| Capa | Fuente única | Uso |
|------|---------------|-----|
| Backend | `ERP.Domain.Kernel.Security.SecurityRoles` (`Admin`, `User`) | Claim `ClaimTypes.Role` del JWT. Bypass de permisos (`*`) cuando `role == SecurityRoles.Admin` |
| Frontend | `frontend/src/access/permissionUi.ts` → `ADMIN_ROLES` / `isAdminRole(role)` | Único helper para gates de página por rol Admin |

**Prohibido**: comparaciones ad-hoc (`role === 'Admin'`, `role.toLowerCase() === 'admin'`, literal `"Admin"`/`"User"` fuera de `SecurityRoles`) en backend o frontend. Cualquier check de rol Admin pasa por `SecurityRoles.Admin` (backend) o `isAdminRole()` (frontend).

Excepción documentada: `Platform.Contracts/Integration/Dtos/CompanyProvisionRequest.cs` (`CreatorRole = "Admin"`) — DTO de integración cross-boundary sin referencia a `ERP.Domain`, fuera del alcance de `SecurityRoles` (ver `erp-core-freeze.md`).

No confundir con perfiles de acceso asignables (ej. `"Facturador"` y `"Contador"`, perfiles iniciales de cada empresa NUEVA que el Admin de la empresa puede editar; ni el bootstrap ni la auto-sanación los restauran después), que pertenecen a cada empresa (SEC-05, ver [Aislamiento entre empresas del mismo tenant](#aislamiento-entre-empresas-del-mismo-tenant)) y no forman parte de `SecurityRoles`.

---

## Permisos vs. política de flujo documental (DOCUMENT-FLOW-POLICY-01)

Distinción conceptual obligatoria, nunca debe mezclarse:

- **Los permisos** (`ExpensePermissions`, `SettingsPermissions`, etc., `[Authorize(Policy = "perm:...")]`) definen **QUIÉN** puede ejecutar una acción. Se conceden por rol de la membership o por el perfil de acceso de cada empresa (SEC-05); el catálogo de permisos (`KernelRegistry`) es el mismo para todas las companies.
- **`DocumentFlowPolicy`** (tabla `document_flow_policy`, `IDocumentFlowPolicyService`) define **CÓMO** se comporta cada tipo de documento (`DocType`) por company: modo de creación/confirmación/autorización/anulación, y qué efectos dispara (CxP, asiento, inventario, notificaciones).
- **Los estados del documento** (`ExpenseStatus`, etc.) definen **EN QUÉ ETAPA** está un documento concreto.
- **Los eventos de dominio** (`ExpenseDocumentConfirmedEvent`, etc.) definen **QUÉ EFECTOS** genera un documento al avanzar de etapa.

**Regla dura**: `DocumentFlowPolicy` nunca se usa como permiso — no tiene (ni debe tener) campos `Can*`/`Allow*`. Un handler que consulta `IDocumentFlowPolicyService` para decidir el comportamiento del flujo **no reemplaza** la validación de permiso de la acción (`[Authorize(Policy = "perm:...")]` en el controller) — ambos gates son independientes y ambos deben pasar. Ver `CancelExpenseDocumentHandler`/`ConfirmExpenseDocumentHandler` (Expenses) como referencia de integración: el permiso se valida en el controller, la política se valida dentro del handler.

**`AuthorizationMode`** (`None`/`SingleStep`/`MultiStep`) se guarda por tipo de documento y la pantalla permite elegir cualquiera. Solo la confirmación de Gastos lo evalúa (`EnsureConfirmationFlowAsync`): un valor distinto de `None` rechaza la confirmación con `document_flow_policy.authorization_required`. No existen estados, comandos ni pantallas de aprobación o rechazo. Riesgo vigente: [STATUS](../../STATUS.md#riesgos-y-limitaciones-vigentes).

Pantalla de administración: Configuración → Documentos → Políticas de documentos (`/settings/document-flows`, permisos `settings.documentFlows.view`/`.update`) — administra únicamente el acceso a esa pantalla de configuración, nunca los permisos de acción de cada módulo.

---

## Security & Access Contract V1 — LOCKED

Modelo de autorización UI vigente, congelado para esta pasada (Security & Access Governance V1). Cambios a la lista ❌ requieren discusión explícita + actualización de esta sección.

**Modelo actual:**
- **Menú/navegación**: 100% server-driven vía `GET /api/v1/me/menu` (`NavigationBuilder`, filtra por rol + `IEffectivePermissionKeysProvider`; Admin ve todo sin filtro).
- **Gates de página por rol**: único mecanismo permitido es `isAdminRole(user?.role)` (ej. `ConfigContext` para lectura de config de tenant).
- **`usePermissionsUi().canShow` / `.has`**: visibilidad de UI según `SessionContext.authorization.permissions` (Admin y `*` = todo). **Fail-closed** (IAM-V1-F2): sin sesión cargada devuelve `false` y con la lista vacía solo concede lo que contenga. No es autorización: la API decide con `perm:*`.
- **`RouteAccessGuard`** (IAM-V1-F2): no monta ninguna página hasta resolver el menú de la sesión actual (ligado a usuario + tenant + empresa) y los permisos; si la sesión no pudo cargarse, un usuario no Admin no ve pantallas. Una URL se permite si es una pantalla del menú del usuario, su detalle/alta/edición (`/:param`, `/new`, `/:param/edit`), una hija declarada en `INHERITED_CHILD_ROUTES` (solo las que comparten exactamente el permiso del padre), un redirect registrado o `/dashboard`. Una hija con permiso propio (p. ej. `/suppliers/credits`) nunca hereda: necesita su ítem de menú. Los patrones salen de los mismos arreglos de rutas de `App.tsx` (`routes/protectedRoutePaths.ts`); una prueba de inventario exige que toda ruta registrada sea alcanzable con el menú completo.
- **Deny-by-default**: sin sesión / rol no-Admin en páginas con gate → `NoAccessPage` (`common.noAccess`). No hay acceso implícito.

✅ **Permitido** (no requiere revisión arquitectónica):
- Agregar nuevas páginas con gate `isAdminRole(user?.role)`.
- Agregar nuevos permission keys al catálogo backend (`ERP.Domain/Kernel/Permissions/*.cs`) y al menú server-driven (`UiNavItems.PermissionKey`/`PermissionKeysAnyJson`).
- Agregar tests de acceso (admin / no-admin / sin sesión) siguiendo `AdminUserSessionsPage.test.tsx`.

❌ **Restringido** (requiere revisión arquitectónica explícita):
- Cambiar la semántica fail-closed de `canShow`/`has` o las reglas de herencia de `RouteAccessGuard` sin actualizar esta sección + tests de regresión.
- Crear una segunda fuente de verdad para "es Admin" (nuevo helper, nueva constante, nueva comparación de string).
- Bypasses temporales de autorización (flags, `if (true)`, roles hardcodeados fuera de `SecurityRoles`/`ADMIN_ROLES`).
- Mover el filtrado de menú del backend al frontend.

---

## Guardrails CI

`tools/architecture/check-identity-guardrails.ps1` — ver [ENFORCEMENT.md](../architecture/enforcement.md).

---

## SaaS — IDs sensibles fuera de la URL

Producto multi-tenant. Los planes y la facturación de suscripciones no pertenecen al ERP Core ([frontera](../../erp-core-freeze.md)).

**Regla de producto:** no colocar UUID de tenant, company ni tokens en `location.search` ni en enlaces compartibles.

### Implementación de referencia

`frontend/src/lib/session/sessionStorageKeys.ts`:

- Prefijo de claves de contexto de navegación: **`erp.saas.`** (`SAAS_SESSION_STORAGE_PREFIX`).
- `fullLogout` limpia todas las claves `erp.saas.*` al cerrar sesión.

### Al extender el producto

- Nueva clave con prefijo **`erp.saas.`** o store existente.
- **No** `?tenantId=`, `?companyId=`, `?data=<uuid>`.
- Migrar URLs legacy: persistir en sessionStorage, quitar query con `replace`.

Cursor hint operativo: `.cursor/rules/saas-navigation-no-sensitive-url.mdc`.

Tarifas SRI: ver [backend.md#tarifas-sri](../architecture/backend.md).

### Items: alcance Tenant + Company (A1)

Item exige empresa del contexto autenticado y no tiene BranchId. Sin empresa válida, root y colecciones hijas no son visibles. Variantes, atributos, barcodes, imágenes, conversiones, sustitutos, packaging, códigos de proveedor, impuestos especiales y auditoría heredan aislamiento del Item. Sustitutos exigen ambos Items dentro del scope. Pricing y las operaciones resuelven el mismo Item de la empresa actual. BusinessPartner permanece tenant-wide. Los catálogos de clasificación (marcas, categorías, tipos de ítem, grupos y definiciones de atributos) tienen el mismo alcance Tenant + Company. Constraints PostgreSQL respaldan las unicidades por empresa y, con claves foráneas compuestas, impiden referenciar catálogos de otra empresa. Véase [ADR-040](../decisions/ADR-040-item-company-scope-inventory-nature.md).

## First Run

Instalación inicial (token de un solo uso, propietario exclusivo por base, alta inicial, launcher y reset local): SSOT en [first-run.md](../architecture/first-run.md).
