# Clientes y proveedores — SSOT funcional

## Propósito, alcance y fronteras

Fuente funcional única de los terceros (`BusinessPartner`): identidad, alcance, unicidad,
identificación tributaria, roles Cliente y Proveedor, activación, ubicaciones, contactos y
configuración comercial por empresa. Aplica la [jerarquía global](../../CLAUDE.md#jerarquía-documental)
y la [política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

Fronteras: la ficha laboral y el rol Empleado pertenecen a [Empleados](./employees.md); la
elegibilidad y emisión de retenciones, incluidas las retenciones predeterminadas del proveedor, a
[Retenciones](./retentions.md); el catálogo de condiciones de pago y los cronogramas a
[Backend](../architecture/backend.md#condiciones-de-pago-y-cronogramas); la importación masiva a
[Carga inicial](./initial-load.md); el uso del tercero en documentos a [Ventas](./sales.md),
[Compras](./purchases.md) y [Gastos](./expenses.md). La experiencia de pantallas (listados, ficha por
contexto y pestañas) está en [Frontend](../frontend/frontend.md#ficha-de-business-partner-por-contexto-proveedor--cliente);
aislamiento y permisos transversales, en [security.md](../security/security.md).
Decisión de alcance: [ADR-017](../decisions/ADR-017-business-partner-scope.md).

## Modelo de dominio y alcance

| Agregado | Alcance | Responsabilidad |
|---|---|---|
| `BusinessPartner` | Tenant (`ITenantScopedEntity`), sin `CompanyId` | Identidad fiscal única: identificación, razón social, nombre comercial, tipo de persona, país ISO alpha-2 y estado. |
| `BusinessPartnerRole` | Tenant | Rol del tercero (`Customer`, `Supplier`, `Employee` y demás valores de `RoleType`) con su configuración propia por tipo; un registro por tercero y rol. |
| `BusinessPartnerLocation` / `BusinessPartnerContact` | Tenant | Ubicaciones y contactos compartidos por todas las empresas del tenant. |
| `CompanyBpPurchaseSettings` / `CompanyBpSalesSettings` | Empresa | Condición de pago habitual del proveedor o del cliente en cada empresa. |
| `SupplierRetentionDefault` | Empresa | Códigos de retención predeterminados del proveedor; su efecto pertenece a [Retenciones](./retentions.md#configuración-del-proveedor). |

Se preserva la decisión de ADR-017: la identidad existe una sola vez por tenant y puede operar en
varias empresas; las condiciones comerciales difieren por empresa sin duplicar la identidad, y las
transacciones siguen siendo de empresa. Están prohibidos, salvo nueva ADR, el catálogo global de
terceros, compartirlos o sincronizarlos entre tenants y agregar `CompanyId` a la identidad.
El modelo vigente ya no conserva las entidades `Customer`/`Supplier` heredadas ni correo, teléfono o
representante legal en la identidad: esos datos viven en contactos y ubicaciones.

## Identificación tributaria y unicidad

`TaxIdentification` usa los códigos SRI vigentes: RUC `04` (13 dígitos), cédula `05` (10 dígitos),
pasaporte `06` (3–20), Consumidor Final `07` (número `9999999999999`), exterior `08` (3–20) y placa
`09` (6–10). El tipo de persona se infiere de la identificación cuando es posible y, si se informa,
debe ser compatible con ella y existir activo en su catálogo.

- **Unicidad:** índice único incondicional `uq_mbp_identification` sobre tenant, tipo y número,
  también para terceros inactivos. La comprobación previa del caso de uso solo mejora el mensaje;
  el índice es la barrera real y un duplicado concurrente responde conflicto. El índice se crea por
  SQL en la migración y lo protege `RawSqlDatabaseObjectsSurviveMigrationSquashTests`.
- **Uso por rol:** asignar un rol o cambiar la identificación exige que el tipo esté permitido para
  cada rol activo según el catálogo SRI de usos (`IIdentificationUsageValidator`).
- **Consumidor Final:** el tercero sembrado por el sistema no admite cambiar su identificación ni
  desactivarse (`ISystemSeeded`). Su tratamiento en ventas pertenece a [Ventas](./sales.md).

## Operaciones del tercero

- **Crear** registra identidad activa; el tenant proviene del contexto autenticado, nunca del cuerpo.
- **Actualizar perfil** modifica razón social, nombre comercial, tipo de persona y país; un tercero
  inactivo no se edita.
- **Cambiar identificación** es una operación separada, auditada por evento con valores anterior y
  nuevo, sujeta a unicidad y compatibilidad con los roles activos.
- **Desactivar** (`DELETE`) es baja lógica; nunca elimina el registro. Se rechaza con
  `BP_HAS_ACTIVE_EMPLOYMENT` si el tercero tiene una relación laboral activa, bajo el protocolo
  lock → guardia → escritura en una sola transacción. **Activar** restituye el estado.

## Roles

- **Asignar** exige tercero activo, tipo de identificación permitido para el rol y, para Cliente,
  Proveedor y Empleado, la capacidad comercial contratada correspondiente. Un rol activo duplicado se
  rechaza; un rol revocado se reactiva conservando el mismo registro (índice `uq_bpr_bp_role`).
- **Revocar** marca el rol inactivo con actor e instante, sin tocar el tercero ni sus otros roles.
  Solo el rol Empleado queda protegido por la relación laboral activa
  ([Empleados](./employees.md)); la revocación de Cliente o Proveedor no verifica documentos.
- **Configuración por rol:** cada tipo admite solo su configuración y solo con el rol activo.
  - Proveedor (`SupplierRoleConfig`): sustento tributario por defecto, condiciones textuales, medio
    de pago por defecto, tipo de proveedor para reembolsos, exención de retención y obligación de
    llevar contabilidad. Las preferencias tributarias se consumen según [Retenciones](./retentions.md#elegibilidad)
    y los documentos de origen; esta SSOT no define su efecto fiscal.
  - Cliente (`CustomerRoleConfig`): categoría, segmento, zona, calificación crediticia, nivel de
    fidelidad, formato de factura preferido y clasificación, desde sus catálogos.
  - Transportista (`CarrierRoleConfig`): autorización de transporte y capacidad positiva del vehículo.
  - Notas del rol, hasta 2000 caracteres.
- El resumen del tercero expone roles activos y `CanAssignAsCustomer`/`CanAssignAsSupplier`
  derivados en servidor; la interfaz no los infiere de otros campos.

## Ubicaciones y contactos

Ubicaciones y contactos pertenecen al tercero y se comparten entre empresas del tenant. Se crean,
editan, activan y desactivan sin borrado físico. Hay como máximo una ubicación principal activa
(`uq_bpl_primary`) y un contacto principal activo (`uq_bpc_primary`); marcar uno nuevo desmarca el
anterior y un registro inactivo no puede ser principal. Los tipos `Other` exigen descripción; los
correos se validan por formato y longitud. Una ubicación con contactos activos no se desactiva.
Las ubicaciones declaran tipo y propósitos combinables (facturación, entrega, fiscal, correspondencia).

## Configuración comercial por empresa

`CompanyBpPurchaseSettings` y `CompanyBpSalesSettings` guardan, para la empresa activa, la condición
de pago habitual del proveedor o cliente (`uq_cbps_company_bp`, `uq_cbss_company_bp`). Guardarla exige
tercero activo con el rol correspondiente activo y condición existente y activa; `null` la deja sin
definir. La resolución de la condición en cada documento y la regla de no recalcular documentos
confirmados pertenecen a [Backend](../architecture/backend.md#condiciones-de-pago-y-cronogramas)
y, en ventas, a [sales.md](./sales.md#condición-de-pago-y-liquidación). La empresa proviene del
contexto autenticado; una empresa no ve ni modifica la configuración de otra.

## Seguridad, integridad y concurrencia

El filtro global de tenant es fail-closed para identidad, roles, ubicaciones y contactos; las
configuraciones por empresa aplican además el filtro de empresa. Las claves alternas
`(Id, TenantId)` de identidad y roles impiden referencias cruzadas entre tenants. Los conflictos de
unicidad por concurrencia se traducen a conflicto controlado, sin duplicados. Las reglas transversales
de aislamiento y permisos siguen en [security.md](../security/security.md).

## Permisos, implementación responsable y referencias API

Las rutas orientan; los contratos Application/controllers y OpenAPI son la autoridad de payloads y
respuestas ([registro API](../integration/contracts.md)). Permisos: `masterdata.businesspartners.view`,
`.create`, `.update`, `.disable` y `.configure-company`.

| API y permiso | Responsable |
|---|---|
| `/api/v1/master/business-partners`: GET listado/detalle (`view`), POST (`create`), PUT perfil y PATCH `identification`/`activate` (`update`), DELETE desactivar (`disable`) | [BusinessPartnersController](../../backend/src/ERP.API/Controllers/BusinessPartnersController.cs), [casos de MasterData](../../backend/src/ERP.Application/MasterData/UseCases) |
| `…/{bpId}/roles`: GET (`view`); POST, DELETE `{roleId}`, PATCH `supplier-config`/`carrier-config`/`customer-config`/`notes` (`update`) | [BusinessPartnerRolesController](../../backend/src/ERP.API/Controllers/BusinessPartnerRolesController.cs) |
| `…/{bpId}/locations` y `…/{bpId}/contacts`: GET (`view`); POST, PUT, PATCH `set-primary`/`activate`, DELETE desactivar (`update`) | [BusinessPartnerLocationsController](../../backend/src/ERP.API/Controllers/BusinessPartnerLocationsController.cs), [BusinessPartnerContactsController](../../backend/src/ERP.API/Controllers/BusinessPartnerContactsController.cs) |
| `…/{bpId}/purchase-settings` y `…/{bpId}/sales-settings`: GET (`view`), PUT (`configure-company`) | [CompanyBpPurchaseSettingsController](../../backend/src/ERP.API/Controllers/CompanyBpPurchaseSettingsController.cs), [CompanyBpSalesSettingsController](../../backend/src/ERP.API/Controllers/CompanyBpSalesSettingsController.cs) |
| `…/{bpId}/retention-defaults`: GET (`view`), POST y PATCH `{id}` (`configure-company`) | [SupplierRetentionDefaultsController](../../backend/src/ERP.API/Controllers/SupplierRetentionDefaultsController.cs); regla en [Retenciones](./retentions.md#configuración-del-proveedor) |

## Evidencias y limitaciones

Cobertura existente: [BusinessPartnerValidationTests](../../backend/src/ERP.API.Tests/Integration/BusinessPartnerValidationTests.cs),
[BusinessPartnerRoleConfigHttpContractTests](../../backend/src/ERP.API.Tests/Integration/BusinessPartnerRoleConfigHttpContractTests.cs),
[BusinessPartnerNestedRoutesControllerTests](../../backend/src/ERP.API.Tests/MasterData/BusinessPartnerNestedRoutesControllerTests.cs).
Estado, aceptaciones y limitaciones de entrega: [STATUS](../../STATUS.md#terceros-clientes-y-proveedores-y-empleados).
Cada evidencia conserva su alcance y fecha; esta SSOT no acredita nuevas pruebas funcionales.

No existe eliminación física de terceros, roles, ubicaciones ni contactos. La revocación de Cliente o
Proveedor no comprueba documentos vigentes del tercero. El modelo no ofrece fusión de terceros
duplicados ni sincronización entre tenants.
