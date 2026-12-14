# Deployment — API + Worker separados

Documento único del stack de aplicación (ensayo local y producción). Backups:
[`docs/operations/BACKUP_RESTORE.md`](../operations/BACKUP_RESTORE.md). Operación diaria:
[`docs/operations/DAILY_RUNBOOK.md`](../operations/DAILY_RUNBOOK.md).

Recorrido secuencial: [Guía de instalación del ERP ZH V1](./installation-guide.md),
con objetivos, procedimientos canónicos, resultados esperados y condiciones de parada por etapa.
Producción [NO-GO](../../STATUS.md#requisitos-previos-a-producción).

## Topología única

`docker-compose.app.yml` (raíz) incluye `infrastructure/docker/compose.app.yml`: API HTTP y Worker
`--worker`, misma imagen/tag `ERP_IMAGE`, una réplica Worker sin HTTP ni migraciones, más el
frontend. API ejecuta HTTP con `Hangfire__Server__Enabled=false`; Worker usa `--worker`,
`Hangfire__Server__Enabled=true` y `restart: unless-stopped`. El entrypoint conserva tini y el mismo
`ERP.API.dll`. API migra/bootstrap; Worker nunca migra. No usar host combinado para despliegue.

`docker-compose.yml` provisiona solo PostgreSQL/Redis locales; no representa otra topología de
Background Processing. La aplicación utiliza servicios PostgreSQL/Redis existentes por la red
Docker externa `ERP_NETWORK`; Compose no crea bases.

El nombre de proyecto `erp-saas-localprod` se conserva a propósito: identifica los volúmenes
existentes (`erp-saas-localprod_erp-api-files`, `erp-saas-localprod_erp-api-logs`). Renombrarlo
crearía volúmenes vacíos y dejaría huérfanos certificados, XML, RIDE y keyring.

## Base de datos por entorno

| Entorno | Base | Origen de la conexión |
|---|---|---|
| Desarrollo (`dotnet run`, dev-launcher) | `erp_zh_dev` | user-secrets de ERP.API |
| Tests / E2E / ensayo local del stack app | `erp_zh_test` | entorno (`run-e2e.ps1`, `.env.app`) |
| Producción | `erp_zh_prod` (solo en su host) | entorno / gestor de secretos |

`appsettings.json` no contiene connection strings; fuera de Development no se leen user-secrets.
El stack app **nunca** usa `erp_zh_dev`: `scripts/app-stack.ps1` lo rechaza. El ensayo local y el
E2E comparten `erp_zh_test` y no deben correr a la vez: ambos se niegan a arrancar si la base tiene
conexiones ajenas. El ensayo usa `Redis__InstanceName=ERP_TEST_` para no mezclar caché con desarrollo
en el Redis local compartido.

## Preparación

1. Inspeccionar `docker ps` y la red con `docker network inspect erp-saas_default`.
2. Copiar `.env.app.example` a `.env.app` (ignorado por Git). En producción, provisionar las mismas
   variables desde el gestor de secretos.
3. Completar secretos, DNS internos, URLs públicas e identificadores de imágenes. `POSTGRES_DB` y la
   base de `Hangfire__StorageConnectionString` deben coincidir (`app-stack.ps1` lo valida).
4. Para el ensayo local, registrar `127.0.0.1 erp.local.test` en hosts. En producción utilizar
   dominio y HTTPS reales. Frontend consume `PUBLIC_API_URL` en build-time; nginx sirve estáticos,
   sin proxy interno `/api`.

Conexiones dentro de contenedores: PostgreSQL DNS `postgreszh`, puerto **5432**; Redis DNS
`erp-saas-redis`, puerto 6379. El puerto publicado 5435 solo sirve a clientes fuera de Docker.
`Hangfire__StorageConnectionString` es obligatoria, explícita y sin fallback; apunta a la misma base
ERP. No usar localhost ni multiplexing. Nunca mostrar la salida interpolada de
`docker compose config` con secretos reales (`app-stack.ps1 -Action Config` usa `--quiet`).

## Redis de autorización (requisito de seguridad, SEC-06)

Todo Redis configurado es el de la caché de permisos. API y worker **no arrancan** si no cumple o si
no se puede verificar (contrato en [security.md](../architecture/security.md)):

- `maxmemory-policy noeviction`, `save ""`, `appendonly no`; nodo primario sin réplicas conectadas.
- El usuario de conexión debe poder ejecutar `CONFIG GET` e `INFO` (la verificación abre una conexión
  efímera en modo admin). Un proveedor que bloquee `CONFIG` necesita una verificación equivalente
  aprobada antes de usarse.
- Con más de una instancia de API: `Redis__Required=true` (caché local solo en instancia única).
- Operación: no restaurar respaldos de Redis ni promover réplicas; no cambiar la configuración en
  caliente; monitorear memoria (`used_memory` frente a `maxmemory`) y alertar por indisponibilidad.
  Con `noeviction`, memoria llena = escrituras rechazadas (cambios de permisos responden 503 sin
  guardar), nunca permisos obsoletos.

El Redis local (`infrastructure/docker/compose.base.yml`) ya declara esa configuración; el contenedor
existente conserva la anterior hasta recrearlo (`docker compose up -d redis`). Redis solo contiene
cachés y contadores efímeros (permisos, consultas, rate limits): perder su contenido es seguro.

## Límites de login (SEC-A01)

Fuera de Development/Testing, `login` y `global-login` responden 503 `LOGIN_THROTTLE_UNAVAILABLE`
si Redis no está configurado o no responde. `LoginThrottle__*` trae valores candidatos (K2 por IP
desactivado). `ForwardedHeaders__KnownProxies__N`/`ForwardedHeaders__KnownNetworks__N` están vacíos:
no declarar proxies sin haber verificado la IP/red real del proxy del despliegue. Contrato y gates:
[Seguridad — Límites de intentos de login](../architecture/security.md#límites-de-intentos-de-login-sec-a01--implementación-v1-closed--verificaciones-de-despliegue-pendientes).

### Variables SEC-A01 (`.env.app`) y obligaciones de despliegue

| Variable | Efecto | Valor |
|---|---|---|
| `ALLOWED_HOSTS` | `AllowedHosts` (obligatoria; se añade `127.0.0.1` para el healthcheck) | Dominio real, separado por `;`; nunca `*` |
| `FORWARDED_KNOWN_PROXY` / `FORWARDED_KNOWN_NETWORK` | `ForwardedHeaders__KnownProxies__0`/`KnownNetworks__0` (IP / CIDR) | Vacío = no se procesan cabeceras forwarded. Más entradas: `__1`, `__2` en el compose |
| `LOGIN_THROTTLE_*` | `LoginThrottle__*` | Aprobados: K1 5, K2 0, K3 30, ventana 15; concurrencia y cola vacías hasta medir BCrypt |
| `REDIS_REQUIRED` | `Redis__Required` | `true` con más de una instancia de API |

Con proxy confiable declarado, `X-Forwarded-Proto=https` hace que la API vea HTTPS (cookie de refresh
`Secure`, sin bucle de redirección). Sin proxy declarado no se procesan cabeceras forwarded: con TLS
terminado en un proxy, declararlo es **obligatorio**. Obligaciones (verificar en el servidor antes de
producción; este repo no las aplica):

- HTTPS público obligatorio; publicar solo 443.
- API y base de datos sin exposición directa innecesaria (los puertos `API_PORT`/`FRONTEND_PORT` del
  compose no deben quedar públicos si hay proxy delante).
- Redis sin puerto público (el `compose.base.yml` local publica 6379 solo para desarrollo).
- `/metrics` inaccesible públicamente (regla del proxy o red interna).
- Proxies confiables configurados antes de habilitar cabeceras reenviadas; nunca un rango amplio.
- `ALLOWED_HOSTS` restringido al dominio real.

## Modalidad de despliegue y derechos comerciales (ZH-PLATFORM-F3)

Configuración protegida del operador de infraestructura (nunca formularios ni perfiles del ERP):

```text
Erp__DeploymentMode=ManagedSaaS            # ausente = Standalone (instalaciones existentes)
CommercialEntitlements__ContingencyHours=72 # 0–168; ausente = 72
CommercialEntitlements__ExemptTenantIds__0=<tenant propio de ZH; debe figurar en Integration__ProtectedTenantIds>
```

- El primer arranque ManagedSaaS (API o worker) escribe la marca `deployment_mode_state`. Después, una
  clave ausente o inválida mantiene ManagedSaaS (log crítico 4313) y `Standalone` explícito impide
  arrancar. Contingencia o exención inválidas en ManagedSaaS también impiden arrancar.
- Liberar la marca (solo el propietario de infraestructura, fuera de línea, con la API detenida):
  `dotnet ERP.API.dll deployment-mode-release` muestra servidor, base y entorno; con `--confirm` deja la
  fila en `Standalone` con quién y cuándo (no borra datos).
- Sin proyección publicada, un tenant ManagedSaaS no tiene derechos comerciales: publicar antes de habilitar
  el acceso. La integración (F2) debe tener los scopes `integration.entitlements.*` y, para consultar el
  consumo (F4-A), `integration.usage.read`.
- **Bases de desarrollo existentes:** las tablas nuevas están en la baseline única
  (`InitialProductionBaseline`); una base ya migrada no las recibe (mismo id de migración). No se ejecuta
  nada sobre bases del propietario; para alinearla, crear una base nueva desde la baseline (instalación
  limpia) o, con autorización expresa y respaldo previo, aplicar solo el SQL aditivo de las tres tablas
  (`dotnet ef migrations script` desde una base vacía, filtrando `deployment_mode_state`,
  `tenant_entitlement_projections` y `tenant_entitlement_projection_changes`). En Standalone el ERP no lee
  esas tablas salvo la marca de modalidad al arrancar.

## Instalación inicial y paso a ManagedSaaS (ZH-PLATFORM-F4-A)

En ManagedSaaS el First Run no tiene excepción comercial ([ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md) §9):
su tenant nuevo no tiene proyección publicada ni puede figurar antes como exento, así que la instalación se
rechaza (`COMMERCIAL_LIMIT_UNAVAILABLE`) y se revierte completa. Procedimiento soportado:

1. Instalar en **Standalone** (sin `Erp__DeploymentMode` o con `Standalone`) y completar el First Run
   manualmente (solo el propietario, [First Run](../architecture/first-run.md)).
2. Registrar el id del tenant creado en `Integration__ProtectedTenantIds` y en
   `CommercialEntitlements__ExemptTenantIds` (decisión D de F3: tenant propio de ZH).
3. Configurar `Erp__DeploymentMode=ManagedSaaS` y arrancar: se escribe la marca `deployment_mode_state`.
4. Publicar la proyección (con sus cuatro `limits`) de cada tenant de cliente antes de habilitar su acceso;
   consultar el consumo con `GET …/usage` (`integration.usage.read`) antes de reducir límites.

**Advertencia:** con la marca ManagedSaaS la base **no vuelve automáticamente a Standalone**: una clave
ausente o inválida sigue en ManagedSaaS y `Standalone` explícito impide arrancar. Solo la libera
`deployment-mode-release --confirm` (fuera de línea, propietario de infraestructura; ver sección anterior).
Las bases de desarrollo existentes no reciben las columnas `max_*` (misma baseline): instalación limpia o,
con autorización y respaldo, el SQL aditivo de esas columnas y sus `CHECK`.

## Aprovisionamiento automatizado de clientes (ZH-PLATFORM-F4-B)

Solo ManagedSaaS ([ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md)). Requisitos y operación:

- El cliente técnico de Platform necesita, de forma explícita, los scopes
  `integration.provisioning.{create,read,invite,activate}` (nunca se conceden automáticamente) y ámbito comodín
  de tenants y de empresas para crear.
- Secuencia: `POST /provisioning` (repetible con la misma solicitud y clave hasta `administrator_ready`) →
  `POST …/invitation` (entregar el token al administrador por un canal seguro; no almacenarlo ni registrarlo) →
  el administrador establece su contraseña en `POST /api/v1/auth/accept-invitation` → `POST …/activate`.
- Un aprovisionamiento fallido nunca se limpia automáticamente: el tenant queda inactivo y se reanuda con la misma
  solicitud. No intervenir la base de datos; consultar `GET /provisioning/{id}` y la tabla de auditoría
  `tenant_provisioning_events` (sin secretos).
- **Bases de desarrollo existentes:** las tablas `tenant_provisionings`, `tenant_provisioning_invitations` y
  `tenant_provisioning_events` están en la baseline única; una base ya migrada no las recibe (instalación limpia o,
  con autorización expresa y respaldo, su SQL aditivo). Standalone no las usa.

## Integración ZH Platform (ZH-PLATFORM-F2)

Deshabilitada por defecto (`Integration:Enabled=false` en `appsettings.json`). Una instalación
independiente no define nada: el ERP arranca y opera sin Platform. Contrato y reglas:
[Seguridad § Identidad técnica de integración](../architecture/security.md#identidad-técnica-de-integración-zh-platform-f2--implementado-pendiente-de-auditoría-y-ci).

Habilitar solo en el despliegue SaaS, con el mecanismo de secretos del despliegue (variables de
entorno o secret store; nunca archivos versionados):

1. Generar material en un equipo del operador: `dotnet ERP.API.dll integration-generate-credentials`
   (no arranca el host ni usa la base). Entregar `clientSecret` a Platform por su canal de secretos;
   al ERP solo va el verificador.
2. Configurar (ejemplo con valores ficticios; `__` = `:`):

```text
Integration__Enabled=true
Integration__SigningKey=<Base64 de 32 bytes, distinta de JWT__SECRETKEY>
Integration__ProtectedTenantIds__0=<id del tenant propio de ZH; obligatorio>
Integration__TokenRequestsPerIpPerMinute=10
Integration__TokenRequestsPerClientPerWindow=10
Integration__TokenFailuresPerClientAndIpPerWindow=5
Integration__TokenClientWindowMinutes=10
Integration__Clients__0__ClientId=zh-platform-admin
Integration__Clients__0__ActorId=<Guid estable del actor técnico>
Integration__Clients__0__Enabled=true
Integration__Clients__0__CredentialVersion=1
Integration__Clients__0__Kind=Administrative
Integration__Clients__0__Scopes__0=integration.catalog.read
Integration__Clients__0__Scopes__1=integration.tenants.create
Integration__Clients__0__Scopes__2=integration.tenants.read
Integration__Clients__0__Scopes__3=integration.tenants.activate
Integration__Clients__0__Scopes__4=integration.tenants.suspend
Integration__Clients__0__Scopes__5=integration.companies.create
Integration__Clients__0__Scopes__6=integration.companies.read
Integration__Clients__0__Scopes__7=integration.companies.activate
Integration__Clients__0__Scopes__8=integration.companies.suspend
Integration__Clients__0__Scopes__9=integration.entitlements.write
Integration__Clients__0__Scopes__10=integration.entitlements.read
Integration__Clients__0__TenantScope__0=*
Integration__Clients__0__CompanyScope__0=*
Integration__Clients__0__SecretHashes__0__Sha256=<verificador SHA-256 hex del secreto>
```

Condiciones de despliegue:

- **HTTPS obligatorio**: `/api/integration` rechaza HTTP (403). Con TLS terminado en un proxy, el
  proxy debe estar declarado en `ForwardedHeaders__KnownProxies__N`/`KnownNetworks__N`; sin él la
  integración responde 403 aunque el proxy envíe `X-Forwarded-Proto=https`.
- **Tenants protegidos obligatorios**: sin `Integration__ProtectedTenantIds__N` (tenant propio de ZH) la
  integración no se habilita.
- **Límites de emisión**: los intentos fallidos se cuentan por identidad técnica + IP
  (`TokenFailuresPerClientAndIpPerWindow`) y las emisiones válidas por identidad
  (`TokenRequestsPerClientPerWindow`), ambos en la ventana `TokenClientWindowMinutes`; credenciales
  incorrectas desde otra IP no consumen la cuota de Platform. La IP es la que ve la API: detrás de un
  proxy, solo es la del cliente si el proxy está declarado en `ForwardedHeaders`.
- **Varias instancias de API**: los límites por identidad son distribuidos solo con Redis
  (`Redis__Required=true`, ya obligatorio con varias instancias); el límite por IP es por instancia.
- **Revocación y rotación** se aplican en cada instancia al cargar la configuración nueva: con
  variables de entorno exige reiniciar **todas** las instancias de API (hasta entonces cada una aplica
  la anterior). Rotar la clave de firma: la actual pasa a `Integration__PreviousSigningKey` con
  `Integration__PreviousSigningKeyNotAfterUtc` (UTC, ≥ 10 min + 30 s después del cambio) y la nueva a
  `Integration__SigningKey`; retirar la anterior al vencer.
- **Configuración inválida** no impide el arranque: deshabilita la integración (o el cliente) y deja un
  aviso `integration.config.invalid setting=<ajuste> problem=<motivo>` sin valores. Indicadores
  (`true`/`false`), versiones y límites deben ser literales válidos; los instantes, UTC con zona
  (`2026-12-12T15:00:00Z`). Una recarga de configuración que introduce un valor inválido revoca de
  inmediato las credenciales afectadas (no conserva las anteriores). Verificar tras cada despliegue y
  cada recarga el evento `integration.config.state enabled=True clients=<n> invalid_clients=0`.

**Auditoría — almacenamiento, retención y consulta.** Los eventos `integration.*` (categoría
`ERP.Integration.Security`, nivel Information/Warning, EventId 4300–4308) van a los sinks Serilog
vigentes de la API: consola del contenedor y archivo diario `logs/erp-AAAAMMDD.txt` en el volumen de
logs de la API, con `retainedFileCountLimit` 14 (≈14 días). Consulta: `.\scripts\app-stack.ps1 -Action Logs`
o el archivo del volumen, filtrando `integration.` y `client_id=`/`correlation`. Una retención mayor o
inmutable exige un agregador externo de logs (decisión de despliegue pendiente; F4 añadirá la
auditoría persistente del aprovisionamiento).

**Identidad financiera (ZH-PLATFORM-F5-A, [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md)).**
Cliente técnico independiente del administrativo (otro `ClientId`, actor y secreto), solo para la empresa
facturadora de ZH. Un único tenant de `ProtectedTenantIds`, una única empresa, sin comodines ni exclusiones, y su
contexto facturador explícito (ejemplo con valores ficticios):

```text
Integration__Clients__1__ClientId=zh-platform-finance
Integration__Clients__1__ActorId=<Guid estable, distinto del administrativo>
Integration__Clients__1__Enabled=true
Integration__Clients__1__CredentialVersion=1
Integration__Clients__1__Kind=Financial
Integration__Clients__1__Scopes__0=integration.finance.context.read
Integration__Clients__1__TenantScope__0=<id del tenant protegido de ZH>
Integration__Clients__1__CompanyScope__0=<id de la empresa facturadora de ZH>
Integration__Clients__1__Finance__BranchId=<sucursal de esa empresa>
Integration__Clients__1__Finance__CashRegisterId=<caja de esa sucursal>
Integration__Clients__1__Finance__EmissionPointId=<punto de emisión asociado a esa caja>
Integration__Clients__1__Finance__OperatorUserId=<identidad operativa de servicio (F5-B1)>
Integration__Clients__1__SecretHashes__0__Sha256=<verificador SHA-256 hex del secreto>
```

**Identidad operativa de servicio (ZH-PLATFORM-F5-B1).** Se aprovisiona una sola vez, fuera de línea, con un actor
humano AdminGlobalCore (el comando muestra servidor, base y entorno y no cambia nada sin `--confirm`; sale sin
iniciar el host):

```text
dotnet ERP.API.dll financial-service-identity-provision --tenant <tenant protegido de ZH> --company <empresa facturadora>
  --branch <sucursal> --username svc-zh-billing --actor <id AdminGlobalCore> [--profile <perfil dedicado>] --confirm
dotnet ERP.API.dll financial-service-identity-deactivate --user <id de servicio> --actor <id AdminGlobalCore> --confirm
```

Crea la identidad `Service` (sin contraseña ni correo), su membresía `User` exclusiva y la autorización de la
sucursal; el id resultante va en `Finance__OperatorUserId`. Usar un perfil dedicado con solo los permisos que
habiliten F5-B2/F5-C (en F5-B1, `caja.open`). El cliente técnico financiero necesita además el scope de cada operación
de escritura (en F5-B1, `integration.finance.invoices.create` para la apertura interna de caja); con solo
`integration.finance.context.read` solo consulta. La revocación desactiva identidad y membresías (no se reactiva: se
aprovisiona otra y se actualiza la configuración). IAM de empresa no puede administrarla.

**Facturación integrada (ZH-PLATFORM-F5-B2).** Requisitos de la empresa facturadora (se validan en cada emisión;
el ERP no crea maestros): punto de emisión **electrónico** en la caja dedicada, configuración SRI y certificado
vigentes, interruptor `electronic_documents.emission_enabled` activo, contabilidad en modo `Enabled`, una forma de cobro
Crédito activa con forma de pago SRI mapeada, condiciones de pago a crédito, clientes con rol Cliente y servicios
(naturaleza Servicio) con IVA de venta. El perfil de la identidad de servicio necesita `caja.open`, `sales.view`,
`sales.create` y `sales.update`; el cliente técnico, `integration.finance.invoices.create` y/o `…invoices.read`. La caja
dedicada se abre en cero y **no se cierra automáticamente**: su cierre es una decisión operativa pendiente.
La tabla `financial_invoice_correlations` está en la baseline única (mismo tratamiento que `identity_users.kind`).

**Cobros integrados (ZH-PLATFORM-F5-C).** Requisitos de la empresa facturadora (se validan en cada cobro; el ERP no
crea maestros): forma de cobro activa no física y no crédito de tipo transferencia o tarjeta, y cuenta bancaria
activa de la empresa cuya cuenta contable esté activa e imputable. El perfil de la identidad de servicio necesita
además `finance.create` y `finance.view`; el cliente técnico, `integration.finance.collections.create` y/o
`…collections.read`. No se usan cajas ni efectivo. La tabla `financial_collection_correlations` está en la baseline
única (en una base de desarrollo ya migrada, instalación limpia o SQL aditivo equivalente con autorización expresa).

**Bases de desarrollo existentes:** la columna `identity_users.kind` (entero, por defecto `0` = humana) está en la
baseline única; una base ya migrada no la recibe y la API falla al leer usuarios. Usar una instalación limpia o, con
autorización expresa y respaldo, su SQL aditivo: `ALTER TABLE identity_users ADD COLUMN kind integer NOT NULL DEFAULT 0;`
(todas las identidades existentes quedan humanas). Igual para el vínculo de F5-B2 (sin datos previos que migrar):
`ALTER TABLE sales_invoices ADD COLUMN financial_correlation_id uuid NULL;` y
`CREATE UNIQUE INDEX ux_sales_invoices_financial_correlation ON sales_invoices (financial_correlation_id) WHERE financial_correlation_id IS NOT NULL;`
(las facturas existentes quedan sin vínculo), además de la tabla `financial_invoice_correlations`.

Verificar con `GET /api/integration/v1/finance/context`: 409 `INTEGRATION_FINANCE_CONTEXT_INVALID` indica que la
configuración no coincide con la base (corregir los ids; el motivo está en `integration.operation.rejected …
reason=finance_context_invalid:<motivo>`); 200 `Unavailable` indica configuración operativa pendiente
(`blockingCodes`). Si la caja cambia de punto de emisión, actualizar `EmissionPointId`. Los scopes de facturas
(F5-B2) y cobros (F5-C) tienen operación vigente.

## Configuración compartida y específica

El anchor común de Compose comparte conexión ERP, `Hangfire__StorageConnectionString`,
`Redis__ConnectionString`, `Redis__InstanceName`, configuración SMTP, entorno Production, URL pública
de recuperación y `FileStorage__BasePath=/app/data/files`. Solo se publican las claves canónicas
(`ConnectionStrings__DefaultConnection`, `Redis__ConnectionString`); no existen alias.

Ambos montan **el mismo** volumen `erp-api-files` en `/app/data/files`: certificados, XML, RIDE y
`dataprotection-keys`. En una transición de Coolify, identificar y montar el volumen real previo; no
crear uno vacío como sustituto. API tiene volumen de logs; Worker Production registra en consola.

API añade JWT, CORS, URL/puerto HTTP y health. Worker añade únicamente su modo y Server ON; no publica
puertos ni tiene sonda HTTP. Catálogo de siete jobs, cron, lotes y workers por cola siguen en
`appsettings.json`, sin copias en Compose: core=1, communications=2, sri=2, maintenance=1.

## Construir y arrancar

Antes de activar una versión, detener cualquier API/worker anterior con Server ON. El arranque
ejecutará migraciones/bootstrap y jobs: usar exclusivamente la base prevista.

```powershell
.\scripts\app-stack.ps1 -Action Config   # valida .env.app e interpolación, sin imprimir secretos
.\scripts\app-stack.ps1 -Action Build    # construye erp-api (imagen de API y Worker) y erp-frontend
.\scripts\app-stack.ps1 -Action Up       # up -d --no-build
```

Equivalente directo: `docker compose -f docker-compose.app.yml --env-file .env.app up -d --no-build`.
En producción, publicar previamente las imágenes con tags inmutables (o digest), ejecutar `pull` y
`up -d --no-build`. PostgreSQL/Redis deben estar disponibles antes del arranque. Al ser recursos
externos, Compose no puede expresar `depends_on` sobre ellos: API verifica BD/Redis en
`/health/ready`; Worker y frontend dependen de API `service_healthy`. Este endpoint solo responde tras
terminar migraciones/bootstrap e iniciar HTTP. La sonda SRI opcional se excluye de esta barrera.
`/health/live` sigue disponible para liveness.

`depends_on` ordena el arranque inicial; no detiene Worker si API enferma después. En
actualizaciones detener Worker antes de reemplazar API, esperar readiness y luego recrear Worker con
**la misma** imagen. Worker no aplica migraciones.

## Verificación y supervisión

```powershell
.\scripts\app-stack.ps1 -Action Health   # ps + /health/ready
.\scripts\app-stack.ps1 -Action Logs
```

Supervisar salida/reinicios del proceso Worker y heartbeat Hangfire en PostgreSQL. Esperar cuatro
servidores activos del hostname/PID del Worker, cada uno con una cola core/communications/sri/
maintenance y workers 1/2/2/1; siete recurring jobs con las colas del SSOT y ninguno en default. El
hostname de API no debe aparecer como servidor. Los registros antiguos pueden persistir hasta
expirar: distinguir heartbeat activo de registros históricos. No existe dashboard Hangfire.

Restart actúa al terminar el proceso; no detecta procesos bloqueados. Alertar por heartbeat vencido y
reinicios repetidos. No usar `curl` contra Worker. Locks por ID existentes limitan concurrencia; no
garantizan ejecución exactamente una vez.

## Apagar, respaldar y rollback

`.\scripts\app-stack.ps1 -Action Down` detiene API/Worker/frontend sin eliminar los volúmenes ni
PostgreSQL/Redis externos. **No usar `down -v`**: destruye los volúmenes de archivos/keyring y logs.

Backup y restore drill: `.\scripts\backup-restore.ps1 -Action Backup|RestoreCheck -Database <DB>`
(detalle en [`BACKUP_RESTORE.md`](../operations/BACKUP_RESTORE.md)).

Rollback de aplicación: detener Worker, seleccionar el tag anterior compatible en `ERP_IMAGE` (ambos
procesos), desplegar API, esperar ready y desplegar Worker. API no revierte migraciones
automáticamente. Revisar esquema y Down antes de un downgrade; si no es seguro, restaurar backup
verificado según el runbook.

## Troubleshooting

- `app-stack.ps1` rechaza el archivo: falta una variable, conserva `CHANGE_ME`, usa `erp_zh_dev` o la
  base de Hangfire no coincide con `POSTGRES_DB`.
- Falla interpolación: falta una variable obligatoria de la plantilla.
- API no healthy: revisar migraciones/bootstrap y conectividad BD/Redis/credenciales.
- Worker termina al inicio: revisar storage Hangfire explícito y configuración estricta.
- Archivos no disponibles: comprobar mismo volumen, ruta y permisos en ambos procesos.
- Frontend no alcanza API: revisar `PUBLIC_API_URL` de build, CORS y dominio público.
- Red inexistente: verificar `ERP_NETWORK` contra la red de PostgreSQL/Redis.

## Transición real de Coolify (pendiente de inspección)

No se inspeccionó ni modificó Coolify activo. Secrets en el gestor de secretos de Coolify, nunca en
Git. TLS/routing público se configura en Coolify. Antes de ejecutar:

1. Inventariar recursos actuales, imágenes/tags, comandos, variables efectivas, redes,
   volúmenes/keyring y procesos con Hangfire Server ON. Respaldar BD/archivos.
2. Preparar la topología Compose canónica en Coolify, misma imagen ERP para API y Worker, una réplica
   Worker. Conectar ambos a la red real de PostgreSQL/Redis; montar el volumen durable real existente
   en ambos, sin sustituirlo por uno vacío. El mismo volumen local exige el mismo host; no separar en
   nodos sin storage compartido.
3. Cargar conexiones externas explícitas (base `erp_zh_prod`) y secretos compartidos. Storage Hangfire
   usa DNS PostgreSQL interno y puerto 5432, sin localhost/5435/multiplexing. Publicar solo
   `Redis__ConnectionString` y el mismo `Redis__InstanceName`. Eliminar variables legacy.
4. Detener todos los workers antiguos y API antiguas con `Server.Enabled=true`. No dejar procesos
   viejos sincronizando recurring jobs durante la transición.
5. Desplegar primero API con `Server.Enabled=false`; confirmar migraciones/bootstrap completos y
   `/health/ready` healthy (BD/Redis). Verificar la tabla `background_job_progress` (baseline
   `20261101012214_InitialProductionBaseline`).
6. Desplegar Worker con `--worker`, `Server.Enabled=true` y exactamente la imagen de API. En Compose
   depende de API healthy; si la plataforma no respeta esa dependencia, ejecutar estos pasos
   secuencialmente antes de habilitar el servicio Worker.
7. Confirmar proceso vivo, sin listener HTTP, cuatro servidores Hangfire activos con colas
   core/communications/sri/maintenance (1/2/2/1 workers), siete recurring jobs y ningún servidor
   perteneciente al hostname API. Revisar heartbeat/logs y ausencia de procesos antiguos activos; un
   registro histórico no equivale a worker vivo.
8. Habilitar alertas de heartbeat/reinicios, verificar archivos/keyring compartidos y realizar smoke
   controlado. En actualizaciones: detener Worker → API ready → Worker.

Los locks existentes evitan concurrencia por ID; no sustituyen la retirada de procesos antiguos ni
garantizan ejecución exactamente una vez. ADR-043 permanece sin cambios.

## SMTP (correo de factura autorizada)

El envío de correo (ej. "factura autorizada") nunca bloquea una venta ni una autorización SRI — el
encolado (`CommunicationOutbox`) está desacoplado del flujo comercial, y si no hay SMTP configurado
el correo simplemente no se envía (queda `Pending`/`Failed` en el outbox, reintentable, sin afectar
la factura ya emitida).

`CommunicationSettingsResolver` (`backend/src/ERP.Infrastructure/Communications/CommunicationSettingsResolver.cs`)
resuelve la configuración SMTP en dos capas, en este orden:

1. **`OrgSettings` por empresa** (claves `communications.email.*` — `OrgSettingKeys.Communications` en
   `backend/src/ERP.Domain/Modules/Configuration/Constants/OrgSettingKeys.cs`). Hoy **no existe un
   endpoint/pantalla de administración** para escribir estas claves vía la app — solo el resolver las
   lee. Exponerlas en un endpoint/pantalla de configuración es trabajo funcional nuevo.
2. **Fallback por variables de entorno** (`Communications:Email:*` en `appsettings`/env vars) — el
   camino recomendado para una instalación de una sola empresa:

   | Variable | Ejemplo (Zoho) |
   |---|---|
   | `Communications__Email__Enabled` | `true` |
   | `Communications__Email__SmtpHost` | `smtp.zoho.com` |
   | `Communications__Email__SmtpPort` | `587` |
   | `Communications__Email__SmtpUsername` | `facturacion@tudominio.com` |
   | `Communications__Email__SmtpPassword` | *(credencial real — nunca en el repo)* |
   | `Communications__Email__SenderEmail` | `facturacion@tudominio.com` |
   | `Communications__Email__SenderName` | `Nombre Comercial` |
   | `Communications__Email__UseSsl` | `true` |
   | `Communications__Email__MaxRetries` | `3` |

   Configurar las variables `SMTP_*` de `.env.app.example`; el bloque común de
   `infrastructure/docker/compose.app.yml` las transmite a API y Worker. **Nunca** comitear la
   contraseña SMTP real en ningún archivo versionado.

**Smoke real de envío pendiente únicamente por la credencial SMTP real** — el flujo ya está
implementado y probado (ERP-CORE-CLOSEOUT-06/07).

## SRI / Certificado electrónico

- **Factura física NO depende del certificado**: `PhysicalSalesInvoiceEmissionStrategy` no tiene ninguna dependencia de `IElectronicDocumentIssuer`/certificado — garantía estructural, no solo de configuración (confirmado en ERP-CORE-CLOSEOUT-07). Una empresa puede operar 100% con facturación física sin ningún dato SRI configurado.
- **Venta electrónica SÍ requiere certificado + settings**: ambiente SRI + WSDL (`SriSettings`) y certificado `.p12` subido vía `PUT`/`POST /api/v1/electronic-invoicing/sri-configuration` y `.../sri-configuration/certificate` (pantalla `/settings/electronic-invoicing`). Sin esto, la emisión electrónica devuelve un error de validación claro ("La empresa no tiene un certificado digital (P12) registrado..." / "no tiene configuración SRI registrada..."), nunca un 500 — confirmado en ERP-CORE-CLOSEOUT-06/07.
- **Readiness**: `GET /api/companies/operational-readiness` indica exactamente qué falta (`sriConfig`, `certificate`, `emissionPoint`) antes de intentar una venta electrónica.
- **Proveedor de sistema en el XML — pendiente de fuente normativa**: `SystemProviderSettings` (RUC/razón social/CIIU de ZH Technologies como proveedor de sistema, ERP-CORE-CLOSEOUT-09) ya tiene configuración dinámica lista (`GET`/`PUT /api/v1/system/provider-settings`), pero **todavía no se inyecta en ningún XML de comprobante** — falta el texto de la Resolución NAC-DGERCGC26-00000027 o la ficha técnica SRI que confirme el campo/elemento exacto antes de tocar `InvoiceXmlBuilder`/`CreditNoteXmlBuilder`. No inventar esa estructura sin esa fuente.

## Dominio / SSL

**Pendiente externo, no resuelto en este repo.** `docker-compose.app.yml` publica los puertos
API/frontend sin terminación TLS integrada. Para producción falta: dominio registrado, terminación SSL
(reverse proxy tipo Caddy/Traefik/nginx+certbot delante de `erp-frontend`) y actualizar
`PUBLIC_FRONTEND_URL`/`PUBLIC_API_URL` al dominio real. No inventar aquí una configuración de SSL sin
el dominio real confirmado.

## Pendientes externos (resumen)

- SMTP real (Zoho u otro) — falta la credencial real para completar el smoke de envío.
- Impresora térmica física — falta hardware para la prueba física del Print Agent (ver `print-agent/README.md`).
- Dominio y SSL (ver sección anterior).
- Certificado `.p12` SRI real y confirmación de ambiente (pruebas/producción) por empresa.
- Confirmación normativa de la Resolución NAC-DGERCGC26-00000027 (proveedor de sistema) antes de tocar el XML electrónico.
- Backups con periodicidad automatizada: `backup-restore.ps1` ya existe; falta agendarlo y copiar
  `backups/<DB>/` fuera del host.
