# Configuración empresarial — SSOT funcional

## Propósito, alcance y fronteras

Fuente funcional única del perfil de la empresa activa, su identidad visual, la configuración
operativa, las sucursales, los establecimientos, los puntos de emisión y la configuración
organizacional persistida por empresa y scope. Aplica la
[jerarquía global](../../CLAUDE.md#jerarquía-documental) y la
[política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

Esta SSOT no redefine reglas de otras autoridades y las referencia:

| Materia | Autoridad |
|---|---|
| Preparación operativa (checklist, matrices dato → capacidad, emisión física) | [company-readiness.md](../architecture/company-readiness.md) |
| Secuencias documentales y número inicial | [Secuencias Documentales](../architecture/frozen-infrastructure.md#secuencias-documentales) |
| Configuración tributaria, ICE/IRBPNR por empresa y defaults de factura | [Configuración Tributaria](../architecture/frozen-infrastructure.md#configuración-tributaria), [Valores por Defecto de Facturación](../architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación) |
| Precisión numérica y contrato temporal | [data-standards.md](../architecture/data-standards.md) |
| Datos fiscales del emisor en comprobantes, interruptor de emisión electrónica y ciclo SRI | [Backend](../architecture/backend.md#límites-y-finalización), [índice SRI](../sri/README.md) |
| Modo contable y obligación de llevar contabilidad | [Accounting §3](../functional/accounting.md#3-configuración-por-company-fiscal-frente-a-operativa) |
| Aislamiento, permisos y contexto empresa/sucursal | [security.md](../security/security.md) |
| Fecha de apertura y cierre de la carga inicial | [Carga inicial](./initial-load.md#fecha-de-apertura) |
| Alta de empresa y primer administrador | [First Run](../architecture/first-run.md) |

## Modelo de dominio

| Agregado | Responsabilidad |
|---|---|
| `Company` | Identidad (RUC, razón social, nombre comercial, estado), perfil, datos fiscales del emisor, moneda, zona horaria e idioma. |
| `Branch` | Sucursal organizativa de la empresa; no es entidad fiscal. |
| `Establishment` | Establecimiento fiscal SRI con código de tres dígitos; sucursal opcional. |
| `EmissionPoint` | Punto de emisión del establecimiento, con código de tres dígitos y tipo de emisión. |
| `OrgSetting` / `ConfigurationChangeLog` | Configuración persistida por empresa y scope e historial append-only. |

## Identidad de empresa: quién edita qué

La administración empresarial tiene una sola fuente por actor, sin pantallas ni endpoints paralelos:

| Dato | Actor | Endpoint | Autorización | Alcance |
|---|---|---|---|---|
| Razón social, nombre comercial, contacto, representante legal, moneda y zona horaria | Administrador de la empresa activa | `PUT /api/v1/companies/profile` (`UpdateCompanyProfileCommand`) | `perm:erp.companies.update` | Solo la empresa activa del contexto (`RequireCurrentCompanyAsync` + tenant resuelto server-side); el comando no lleva id, RUC ni estado |
| RUC, razón social, nombre comercial, activo/inactivo | Admin Global | `PUT /api/v1/admin-core/companies/{id}` (`UpdateCompanyForAdminCoreCommand`) | policy `PlatformAdmin` (token sin tenant + Admin) + chequeo en el handler | Empresa explícita de cualquier tenant (`GetTrackedByIdForAdminCoreAsync`) |
| Alta de empresa y administrador inicial | Admin Global | `POST /api/v1/companies` | policy `CompanyProvisioning` | Tenant destino explícito |

Una sola implementación de la regla: `CompanyNamesRules` (razón social obligatoria, longitudes) la
incluyen (`Include`) los validators de ambos comandos; `CompanyIdentityRules` suma el RUC oficial
ecuatoriano para Admin Global; la persistencia de nombres es `Company.UpdateAdminIdentity` (el perfil
conserva el estado vigente) y la del RUC `CompanyIdentityUpdate.ApplyAsync` (unicidad global → 409
`COMPANY_RUC_ALREADY_EXISTS`). Nunca Controller → Controller, ni un handler que construye el comando
del otro. El RUC y el estado nunca viajan en el comando empresarial: un cuerpo manipulado con `taxId`,
`isActive` o un id ajeno no los modifica. No existen listado ni detalle de empresas por id para el
operador del tenant: la empresa activa se consulta con `GET /api/v1/companies/current` y el selector
usa `/api/v1/auth/my-companies`.

## Perfil empresarial e identidad visual

Todas las operaciones actúan sobre la empresa activa del contexto; ninguna acepta el id de empresa.

- **Perfil** (`GET/PUT /companies/profile`): datos generales, fiscales, de operación y de documentos.
  La identidad (RUC, razón social, estado) es de solo lectura en esta pantalla.
- Las empresas nuevas inician con `WithholdsRenta` y `WithholdsVat` en `false`; ambas opciones pueden activarse manualmente en Fiscal / Tributario. Los valores guardados de empresas existentes se conservan.
- **Fiscal** (`PUT …/profile/fiscal`): se ejecuta bajo el mismo bloqueo exclusivo de la política
  contable; marcar la empresa obligada a llevar contabilidad exige Contabilidad ya habilitada (422).
  Las designaciones de agente de retención y gran contribuyente son pares número + vigencia y el
  contribuyente especial valida su formato; sus efectos en comprobantes se rigen por
  [Backend](../architecture/backend.md#límites-y-finalización) y el modo contable por
  [Accounting §3](../functional/accounting.md#3-configuración-por-company-fiscal-frente-a-operativa).
- **Operación** (`PUT …/profile/operation`): idioma principal obligatorio entre los soportados.
- **Documentos** (`PUT …/profile/documents`): leyenda adicional de documentos.
- **Identidad visual** (`GET/PUT …/profile/branding`): colores hexadecimales `#RGB`/`#RRGGBB`,
  eslogan y pie de documentos, guardados como configuración `company.branding.*` y resueltos por
  `ICompanyBrandingResolver`, que consume el RIDE. Logos principal y alternativo
  (`POST …/profile/logo`, `…/logo-alt`): PNG, JPG o WEBP de hasta 5 MB y 4000 × 4000 px, con formato
  comprobado por contenido; se reemplazan al subir y se descargan con `GET …/content`, restringidos al tenant.
- **Política fiscal de ventas** (`GET/PUT …/profile/fiscal-policy`): monto máximo de venta a
  Consumidor Final, no negativo, con dos decimales y registrado en el historial de configuración.
- **Responsabilidades tributarias especiales** (`GET/PUT …/profile/special-tax-responsibilities`):
  excepción acotada de ICE/IRBPNR regida por [infraestructura congelada](../architecture/frozen-infrastructure.md#excepción-acotada--companyspecialtaxresponsibility-adr-032).
- **Preparación operativa** (`GET /companies/operational-readiness`): checklist de solo lectura según
  [company-readiness.md](../architecture/company-readiness.md).

## Sucursales

Las sucursales son organizativas, no fiscales. Exigen nombre y dirección, ubicación geográfica
coherente y reciben un código interno automático. La sucursal principal sigue la regla de
[principal y default únicos](#principal-y-default-únicos). Se desactivan y reactivan sin borrado físico, con registro de actividad.
Crear una sucursal activa o reactivar una inactiva respeta el límite cuantitativo comercial de
sucursales ([ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md)); editar sin reactivar no lo consume.

## Establecimientos y puntos de emisión

- **Establecimiento:** código SRI de 1 a 3 dígitos, normalizado a tres con ceros a la izquierda,
  único por empresa; nombre, dirección y teléfono editables; el código no se modifica después de
  crearlo. La sucursal es opcional y, si se indica, debe existir activa. No se desactiva mientras tenga puntos de
  emisión activos.
- **Punto de emisión:** código de 1 a 3 dígitos, normalizado a tres, único por establecimiento; el
  establecimiento debe existir activo. Nombre y tipo de emisión editables, código inmutable. Sus secuencias se
  rigen exclusivamente por [Secuencias Documentales](../architecture/frozen-infrastructure.md#secuencias-documentales).
  Un cambio del tipo de emisión afecta solo ventas nuevas ([Ventas](./sales.md#tipo-de-emisión-de-una-venta-snapshot-inmutable-pos-emission-type-snapshot-01)).
- Ambos se desactivan y reactivan sin borrado físico. Establecimiento principal y punto de emisión
  default siguen la regla de [principal y default únicos](#principal-y-default-únicos).

## Configuración organizacional

Contrato implementado de configuración persistida por empresa y scope. Defaults de factura
de venta: [Valores por Defecto de Facturación](../architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación).
La precisión numérica no es un setting: [CompanyPrecisionPolicy](../architecture/data-standards.md#estándar-de-precisión-numérica).

### Almacenamiento y escritura

- `OrgSetting` (`org_settings`) guarda un valor por `(TenantId, CompanyId, Scope, ScopeId, Key)`
  (`uq_org_settings_scope_key`). `OrgScope` persistido: Company, Branch, Establishment,
  EmissionPoint, Warehouse. La columna de sistema `xmin` es el token de concurrencia optimista.
- `ConfigurationDefinitionCatalog` (Domain) es el registro único de keys: módulo, tipo
  semántico (`ConfigurationDataType` y su tipo persistido), scopes permitidos, scope por
  defecto, `FallbackStrategy`, validador y flags `RequiresAudit`/`IsSensitive`/
  `RequiresSnapshot`/`IsUserEditable`. Falla al construirse ante keys duplicadas, sin scopes
  o con `DefaultScope` fuera de `AllowedScopes`. No existen metadatos de presentación ni de acceso.
- `OrgSettingsRepository.UpsertAsync` es el único punto de escritura: rechaza key desconocida,
  scope no permitido, `DataType` distinto del declarado o valor inválido
  (`ConfigurationDefinitionViolationException`), sin corregir ni guardar parcialmente.
  Null o vacío significa "sin configurar". `FallbackStrategy` declara la estrategia; la aplica
  el resolver tipado que consume la key. `RequiresSnapshot` no tiene consumidor: no hay
  snapshots de configuración en documentos.

### Lectura

Application no depende de `IOrgSettingsRepository` para decidir comportamiento: lee mediante
resolvers tipados (`IInvoiceDefaultsResolver`, `ICompanyBrandingResolver`,
`ICatalogConfigurationResolver`, `ISalesFiscalPolicyResolver`, `IOrgConfigResolver`,
`IOperationalPreferencesResolver`). Solo los handlers administrativos de la configuración
enumerados en `OrgSettingsAccessGuardrailTests` leen o escriben el repositorio; el test falla
si otro tipo de Application lo referencia o si una entrada del allowlist deja de existir.
La marca pertenece a Company (`company.branding.*`, `ICompanyBrandingResolver`); RIDE la consume.

### Diagnóstico de configuración SRI

`ValidateSriConfigurationQueryHandler` diagnostica la configuración de la empresa activa.
Si el certificado está instalado pero falta su contraseña, agrega explícitamente
`certificatePassword=false` y el resultado global es `IsValid=false`; omitir ese control
no equivale a aprobarlo. Conserva los controles existentes para certificados con contraseña
(correcta o incorrecta), vencidos y no instalados. Este diagnóstico no acredita firma ni
autorización de un comprobante. Evidencia y estado de entrega: [STATUS](../../STATUS.md).

`SriWsdlUrl` es la regla única de `SriSettings.WsdlUrl`: formato absoluto http/https y coherencia con el
ambiente. Si el host es uno de los oficiales de la Ficha Técnica (§7.1/§8.1: `celcer.sri.gob.ec` = Pruebas,
`cel.sri.gob.ec` = Producción) debe corresponder al ambiente configurado; un host no oficial (simulador de
pruebas automatizadas, cambio futuro del SRI) no se juzga. Se aplica al guardar (422), en el gate preventivo de
emisión (`electronicEmission.sriWsdlUrl`, antes de capturar el secuencial), en el estado y en este diagnóstico.
El endpoint efectivo sigue saliendo del `WsdlUrl` configurado; los hosts no se usan para transmitir.

### Principal y default únicos

Regla única para las designaciones principal y default. Índices únicos filtrados: una sucursal
principal por empresa (`uq_branches_tenant_company_main`),
un establecimiento principal por empresa (`uq_establishment_tenant_company_main`), un punto de
emisión default por establecimiento (`uq_emission_point_establishment_default`), una bodega
principal por sucursal (`uq_warehouses_tenant_branch_main`) y una lista de precios default por
empresa (`uq_price_lists_tenant_company_default`). Sucursal, establecimiento, punto de emisión
y lista de precios desmarcan el anterior al marcar uno nuevo (la lista, vía `IPriceListDefaultAssigner`:
[Valores por Defecto de Facturación](../architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación)). Ningún caso de uso cambia la
bodega principal; el índice es su protección.

### Historial

`ConfigurationChangeLog` es append-only y se escribe solo por `IConfigurationChangeLogger`.
`UpsertAsync` registra las keys `RequiresAudit=true` cuando el valor cambia; también se
registran los cambios de principal/default anteriores y los campos críticos de `SriSettings`
(sin certificado binario ni contraseña). `ConfigurationChangeLogGuardrailTests` exige que el
repositorio dependa del logger. Consulta de solo lectura: `GET /api/v1/configuration/change-log`
(`erp.companies.update`). No existe UI de historial.

## Permisos, implementación responsable y referencias API

Las rutas orientan; contratos Application/controllers y OpenAPI son la autoridad de payloads y
respuestas ([registro API](../integration/contracts.md)).

| API y permiso | Responsable |
|---|---|
| `/api/v1/companies/profile*`, `operational-readiness`: GET con `erp.companies.view`; PUT/POST con `erp.companies.update` | [CompanyProfileController](../../backend/src/ERP.API/Controllers/CompanyProfileController.cs) |
| `/api/v1/settings/branches`: GET `settings.branches.view`; POST `.create`; PUT y PATCH `enable` `.update`; PATCH `disable` `.delete` | [BranchesController](../../backend/src/ERP.API/Controllers/BranchesController.cs) |
| `/api/v1/settings/establishments` (incluye `lookups`): GET `settings.establishments.view`; POST `.create`; PUT y PATCH `enable` `.update`; PATCH `disable` `.disable` | [EstablishmentsController](../../backend/src/ERP.API/Controllers/EstablishmentsController.cs) |
| `/api/v1/settings/emission-points`: GET `settings.emission-points.view`; POST `.create`; PUT y PATCH `enable` `.update`; PATCH `disable` `.delete` | [EmissionPointsController](../../backend/src/ERP.API/Controllers/EmissionPointsController.cs) |
| `/api/v1/org-config/company/invoice-defaults` y `…/branch/{branchId}/invoice-defaults`: GET `settings.company.view`, PUT `erp.companies.update` | [OrgConfigController](../../backend/src/ERP.API/Controllers/OrgConfigController.cs); reglas en [Valores por Defecto de Facturación](../architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación) |
| `GET /api/v1/configuration/change-log`: `erp.companies.update` | [ConfigurationChangeLogController](../../backend/src/ERP.API/Controllers/ConfigurationChangeLogController.cs) |

## Evidencias y limitaciones

Cobertura existente: [CompanyIdentityUpdateHttpTests](../../backend/src/ERP.API.Tests/Integration/CompanyIdentityUpdateHttpTests.cs),
[CompanyBranchIsolationHttpTests](../../backend/src/ERP.API.Tests/Integration/CompanyBranchIsolationHttpTests.cs),
[CompanyOperationalReadinessBranchHttpTests](../../backend/src/ERP.API.Tests/Integration/CompanyOperationalReadinessBranchHttpTests.cs),
[OrgSettingsAccessGuardrailTests](../../backend/src/ERP.Architecture.Tests/OrgSettingsAccessGuardrailTests.cs),
[ConfigurationChangeLogGuardrailTests](../../backend/src/ERP.Architecture.Tests/ConfigurationChangeLogGuardrailTests.cs).
Estado y aceptaciones: [STATUS](../../STATUS.md). Cada evidencia conserva su alcance y fecha.

No hay listado de empresas para el operador del tenant ni UI del historial de configuración. Las ampliaciones de configuración jerárquica son futuras y no
autorizadas ([ROADMAP](../roadmap.md#configuración-jerárquica)).
