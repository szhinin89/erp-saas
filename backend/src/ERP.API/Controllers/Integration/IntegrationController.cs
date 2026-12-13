using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.API.Integration;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Provisioning;
using ERP.Application.Modules.Integration.UseCases;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ERP.API.Controllers.Integration;

/// <summary>
/// API de integración para sistemas externos (aprovisionamiento de tenants y empresas y catálogo
/// funcional de solo lectura). Ruta propia <c>/api/integration/v1</c>, fuera del patrón <c>/api/v1</c>,
/// solo HTTPS y solo con token técnico <c>IntegrationBearer</c> (ZH-PLATFORM-F2): la política
/// <c>IntegrationApi</c> exige una identidad técnica vigente y cada acción exige además su scope
/// específico. El ámbito de tenants y empresas del cliente se comprueba contra la pertenencia real del
/// recurso; un recurso fuera de ámbito responde 404, igual que uno inexistente. Todas las respuestas
/// usan el envelope estándar <c>ApiResponse&lt;T&gt;</c>; el detalle de error viaja en
/// <c>data.errors</c>.
/// </summary>
[ApiController]
[Route("api/integration/v1")]
[Authorize(Policy = IntegrationPolicies.Api)]
[Produces("application/json")]
public sealed class IntegrationController : ControllerBase
{
    private readonly IMediator _mediator;

    public IntegrationController(IMediator mediator) => _mediator = mediator;

    /// <summary>Catálogo funcional del ERP: módulos, categorías, pantallas, capacidades, permisos y operaciones.</summary>
    /// <remarks>
    /// ZH-PLATFORM-F1. Solo lectura y determinista: se deriva del registro del Kernel y de los
    /// endpoints protegidos por permiso, sin consultar datos de tenants, empresas ni usuarios, y sin
    /// depender de ZH Platform. <c>contractVersion</c> identifica el contrato v1 y
    /// <c>fingerprint</c> (<c>sha256:</c>) cambia solo si cambia el contenido. Las capacidades son
    /// metadata: no conceden permisos ni restringen acceso (el cumplimiento comercial es F3). Un
    /// permiso con varias capacidades se marca <c>sharedAcrossCapabilities</c>.
    /// </remarks>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Catálogo vigente.</response>
    /// <response code="401">Sin autenticación.</response>
    /// <response code="403">Token técnico sin el scope <c>integration.catalog.read</c>.</response>
    [HttpGet("catalog")]
    [Authorize(Policy = IntegrationPolicies.CatalogRead)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationCatalogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCatalog(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetIntegrationCatalogQuery(), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Crea un tenant (cliente) activo a partir de nombre y slug.</summary>
    /// <remarks>
    /// El slug se normaliza (trim y minúsculas) para comprobar unicidad global; el tenant nace activo.
    /// El actor de auditoría (<c>CreatedBy</c>) es el actor técnico del cliente. Solo un cliente con
    /// ámbito de tenants comodín puede crear tenants (403 en otro caso). La operación no es
    /// idempotente: repetir el mismo slug devuelve 409.
    /// </remarks>
    /// <param name="request">Nombre y slug obligatorios; idioma preferido opcional (por defecto <c>es</c>).</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="201">Tenant creado.</response>
    /// <response code="403">Scope <c>integration.tenants.create</c> ausente o ámbito de tenants restringido.</response>
    /// <response code="409">Ya existe un tenant con ese slug.</response>
    /// <response code="422">Nombre o slug vacíos.</response>
    [HttpPost("tenants")]
    [Authorize(Policy = IntegrationPolicies.TenantsCreate)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationTenantStatusDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateTenant(
        [FromBody] IntegrationTenantCreateRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(
            new CreateIntegrationTenantCommand(request),
            cancellationToken
        );
        return this.ToCreatedOrBadRequest(result);
    }

    /// <summary>Consulta el estado de un tenant: identidad, indicador de activo e idioma.</summary>
    /// <param name="id">Identificador del tenant.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado del tenant.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpGet("tenants/{id:guid}/status")]
    [Authorize(Policy = IntegrationPolicies.TenantsRead)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationTenantStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTenantStatus(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new GetIntegrationTenantStatusQuery(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Activa un tenant (<c>isActive=true</c>) y devuelve su estado resultante.</summary>
    /// <remarks>
    /// Idempotente: activar un tenant ya activo no falla y devuelve el mismo estado (el handler solo
    /// fija el indicador y la auditoría).
    /// </remarks>
    /// <param name="id">Identificador del tenant.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Tenant activado.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpPut("tenants/{id:guid}/activate")]
    [Authorize(Policy = IntegrationPolicies.TenantsActivate)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationTenantStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ActivateTenant(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new ActivateIntegrationTenantCommand(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Suspende un tenant (<c>isActive=false</c>) y devuelve su estado resultante.</summary>
    /// <remarks>
    /// Idempotente: suspender un tenant ya suspendido no falla. Solo cambia el indicador del tenant;
    /// no modifica el estado de sus empresas.
    /// </remarks>
    /// <param name="id">Identificador del tenant.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Tenant suspendido.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpPut("tenants/{id:guid}/suspend")]
    [Authorize(Policy = IntegrationPolicies.TenantsSuspend)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationTenantStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SuspendTenant(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new SuspendIntegrationTenantCommand(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Aprovisiona una empresa dentro de un tenant existente, lista para operar.</summary>
    /// <remarks>
    /// Alta atómica (todo o nada): crea la empresa, la membresía del usuario creador con el rol indicado
    /// (<c>creatorRole</c>, por defecto Admin), el bootstrap de datos iniciales de la empresa y el
    /// acceso del creador a la sucursal principal. El RUC (<c>taxId</c>) debe ser único en todo el
    /// sistema y ser un RUC ecuatoriano válido de 13 dígitos o un identificador provisional <c>TMP-EC-</c> con el
    /// formato del sistema; no se rellena, trunca ni recorta (un valor inválido responde 422). Valores
    /// por defecto: <c>countryCode</c> ECU, <c>timezone</c> America/Guayaquil, <c>currencyCode</c> USD.
    /// El campo <c>brandingJson</c> se conserva en el contrato v1 pero no está soportado: debe omitirse o
    /// enviarse vacío (un valor no vacío responde 422) y nunca se persiste. La operación no es idempotente.
    /// ZH-PLATFORM-F2: el tenant debe estar en el ámbito del cliente (con comodín de empresas) y activo;
    /// <c>creatorRole</c> solo admite <c>Admin</c>; el usuario creador debe existir, estar activo, no ser
    /// una cuenta global (AdminGlobalCore) y tener una membresía activa en una empresa del mismo tenant.
    /// Cualquier rechazo ocurre antes de aprovisionar y no deja ningún efecto persistente.
    /// </remarks>
    /// <param name="request">Tenant, RUC, razón social, dirección principal y usuario creador obligatorios.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="201">Empresa creada.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    /// <response code="409">Ya existe una empresa con ese RUC (<c>COMPANY_RUC_ALREADY_EXISTS</c>).</response>
    /// <response code="422">RUC vacío, de longitud distinta de 13, con caracteres no numéricos o con dígito verificador incorrecto o con espacios iniciales o finales (salvo provisional <c>TMP-EC-</c> válido), <c>brandingJson</c> no vacío, <c>creatorRole</c> distinto de <c>Admin</c>, tenant inactivo o usuario creador no válido para el tenant.</response>
    [HttpPost("companies")]
    [Authorize(Policy = IntegrationPolicies.CompaniesCreate)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationCompanyStatusDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateCompany(
        [FromBody] IntegrationCompanyCreateRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(
            new CreateIntegrationCompanyCommand(request),
            cancellationToken
        );
        return this.ToCreatedOrBadRequest(result);
    }

    /// <summary>Consulta el estado de una empresa: indicador de activa, onboarding y estado operativo.</summary>
    /// <param name="id">Identificador de la empresa.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado de la empresa.</response>
    /// <response code="404">La empresa no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpGet("companies/{id:guid}/status")]
    [Authorize(Policy = IntegrationPolicies.CompaniesRead)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationCompanyStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCompanyStatus(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new GetIntegrationCompanyStatusQuery(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Reactiva las operaciones de una empresa: estado operativo <c>Operational</c>.</summary>
    /// <remarks>
    /// Idempotente: activar una empresa ya operativa no falla. Solo cambia el estado operativo:
    /// <c>isActive</c> (habilitación administrativa) no se modifica, de modo que una empresa
    /// deshabilitada sigue deshabilitada y sin acceso operativo.
    /// </remarks>
    /// <param name="id">Identificador de la empresa.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Empresa activada.</response>
    /// <response code="404">La empresa no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpPut("companies/{id:guid}/activate")]
    [Authorize(Policy = IntegrationPolicies.CompaniesActivate)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationCompanyStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ActivateCompany(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new ActivateIntegrationCompanyCommand(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Suspende las operaciones de una empresa (estado operativo <c>Suspended</c>).</summary>
    /// <remarks>
    /// Idempotente. Solo cambia el estado operativo: <c>isActive</c> no se modifica, de modo que una
    /// empresa suspendida puede seguir reportando <c>isActive=true</c>; el bloqueo efectivo lo
    /// determina <c>operationalStatus</c>.
    /// </remarks>
    /// <param name="id">Identificador de la empresa.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Empresa suspendida.</response>
    /// <response code="404">La empresa no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpPut("companies/{id:guid}/suspend")]
    [Authorize(Policy = IntegrationPolicies.CompaniesSuspend)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationCompanyStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SuspendCompany(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new SuspendIntegrationCompanyCommand(id),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Publica la proyección de derechos comerciales efectivos de un tenant (ZH-PLATFORM-F3).</summary>
    /// <remarks>
    /// Solo en modalidad ManagedSaaS. Platform es la autoridad: calcula los derechos y los publica; el ERP
    /// los valida contra su catálogo y los aplica localmente, sin consultar a Platform. La versión es
    /// monotónica por tenant: una versión mayor se aplica de forma atómica; la misma versión con el mismo
    /// contenido es un reintento idempotente (<c>duplicate</c>, sin ampliar la vigencia); la misma versión
    /// con otro contenido (409 <c>ENTITLEMENT_VERSION_CONFLICT</c>) o una menor (409
    /// <c>ENTITLEMENT_VERSION_STALE</c>, con <c>currentVersion</c>) se rechazan. <c>capabilities</c>: solo
    /// claves comerciales del catálogo con sus dependencias obligatorias comerciales.
    /// <c>commercialStatus</c>: <c>active</c>, <c>restricted</c> o <c>suspended</c>. Fechas UTC con
    /// <c>Z</c>; vigencia entre 1 y 72 horas (48 h ordinaria); <c>issuedAtUtc</c> admite 5 minutos de
    /// desfase de reloj. <c>contentHash</c> (<c>sha256:</c>) identifica el contenido canónico aplicado; la
    /// autenticidad la garantiza el token técnico, no el hash. Un tenant protegido de ZH nunca está en
    /// ámbito (404).
    /// </remarks>
    /// <param name="tenantId">Identificador del tenant.</param>
    /// <param name="request">Proyección de derechos efectivos.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Proyección aplicada (<c>applied</c>) o reintento idéntico (<c>duplicate</c>).</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    /// <response code="409">Versión anterior, misma versión con otro contenido o instalación Standalone.</response>
    /// <response code="422">Proyección inválida (motivo cerrado en <c>data.errors</c>).</response>
    /// <response code="503">No pudo garantizarse la invalidación de la caché de derechos.</response>
    [HttpPut("tenants/{tenantId:guid}/entitlements")]
    [Authorize(Policy = IntegrationPolicies.EntitlementsWrite)]
    [ProducesResponseType(typeof(ApiResponse<TenantEntitlementsPublishResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> PublishEntitlements(
        Guid tenantId,
        [FromBody] TenantEntitlementsPublishRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(
            new PublishTenantEntitlementsCommand(
                tenantId,
                request,
                ERP.API.Middleware.RequestCorrelationMiddleware.Resolve(HttpContext)
            ),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Consulta la proyección de derechos comerciales de un tenant y su estado efectivo (ZH-PLATFORM-F3).</summary>
    /// <remarks>
    /// Devuelve la modalidad del ERP, si el tenant está comercialmente exento, la última proyección aplicada
    /// (versión, estado, capacidades vigentes e históricas, vigencia, contingencia y hash) y el estado
    /// efectivo evaluado ahora: <c>active</c>, <c>contingency</c>, <c>restricted</c>, <c>suspended</c>,
    /// <c>expired</c>, <c>missing</c> o <c>unrestricted</c>. <c>catalogFingerprintMatches</c> indica si se
    /// publicó con el catálogo vigente del ERP.
    /// </remarks>
    /// <param name="tenantId">Identificador del tenant.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado de la proyección.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpGet("tenants/{tenantId:guid}/entitlements")]
    [Authorize(Policy = IntegrationPolicies.EntitlementsRead)]
    [ProducesResponseType(typeof(ApiResponse<TenantEntitlementsStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEntitlements(Guid tenantId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetTenantEntitlementsQuery(tenantId), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Consulta el consumo de los recursos con límite comercial de un tenant (ZH-PLATFORM-F4-A).</summary>
    /// <remarks>
    /// Por recurso (<c>companies</c>, <c>users</c>, <c>branches</c>, <c>warehouses</c>): consumo real
    /// (<c>used</c>), límite efectivo (<c>limit</c>: entero o <c>"unlimited"</c>; <c>null</c> sin proyección)
    /// y disponibilidad (<c>available</c>: unidades que pueden agregarse o reactivarse ahora; <c>null</c> =
    /// ilimitado). Empresas: administrativamente activas (la suspensión operativa no libera cupo). Usuarios:
    /// identidades distintas con al menos una membresía activa en el tenant, sin globales ni técnicas.
    /// Sucursales y bodegas: activas del tenant. <c>enforced</c> indica si el ERP aplica límites a este
    /// tenant (ManagedSaaS y no exento); <c>allowsIncrease</c>, si el estado comercial efectivo admite
    /// incrementos. Solo agregados: nunca datos operativos individuales. Un tenant protegido de ZH nunca
    /// está en ámbito (404).
    /// </remarks>
    /// <param name="tenantId">Identificador del tenant.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Consumo, límites y disponibilidad por recurso.</response>
    /// <response code="404">El tenant no existe o está fuera del ámbito del cliente técnico.</response>
    [HttpGet("tenants/{tenantId:guid}/usage")]
    [Authorize(Policy = IntegrationPolicies.UsageRead)]
    [ProducesResponseType(typeof(ApiResponse<TenantUsageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUsage(Guid tenantId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetTenantUsageQuery(tenantId), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Registra, recupera o continúa el aprovisionamiento automatizado de un cliente (ZH-PLATFORM-F4-B).</summary>
    /// <remarks>
    /// Solo ManagedSaaS y solo un cliente con ámbito comodín de tenants y de empresas. Etapas confirmadas por
    /// separado (sin transacción global): tenant nuevo creado INACTIVO (acceso operativo bloqueado),
    /// proyección comercial (mismo caso de uso que <c>PUT …/entitlements</c>) y primera empresa con su
    /// bootstrap oficial y el administrador inicial (identidad nueva sin contraseña utilizable), con los
    /// límites comerciales aplicados. <c>idempotencyKey</c>: la misma clave con el mismo contenido canónico
    /// devuelve el estado y continúa desde la última etapa confirmada; con otro contenido responde 409
    /// <c>PROVISIONING_IDEMPOTENCY_CONFLICT</c>. Nunca adopta recursos existentes (slug, RUC, usuario o
    /// correo): 409. Ante un fallo se conservan las etapas confirmadas, el tenant sigue bloqueado y el
    /// fallo queda auditado; repetir la solicitud reanuda. La invitación y la activación tienen contratos
    /// propios. No habilita la facturación electrónica.
    /// </remarks>
    /// <param name="request">Clave idempotente, tenant, primera empresa, administrador y proyección comercial.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado del aprovisionamiento (etapa confirmada <c>administrator_ready</c> o posterior).</response>
    /// <response code="403">Scope ausente, ámbito no comodín o derechos comerciales que no admiten el alta.</response>
    /// <response code="409">Conflicto de idempotencia, recurso existente, sin cupo o instalación Standalone.</response>
    /// <response code="422">Solicitud inválida (motivo cerrado en <c>data.errors</c>).</response>
    /// <response code="503">No pudo garantizarse la invalidación de la caché de derechos (reintentar).</response>
    [HttpPost("provisioning")]
    [Authorize(Policy = IntegrationPolicies.ProvisioningCreate)]
    [ProducesResponseType(typeof(ApiResponse<TenantProvisioningStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> StartProvisioning(
        [FromBody] TenantProvisioningRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(
            new StartTenantProvisioningCommand(
                request,
                ERP.API.Middleware.RequestCorrelationMiddleware.Resolve(HttpContext)
            ),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Consulta el estado de un aprovisionamiento (ZH-PLATFORM-F4-B).</summary>
    /// <remarks>
    /// Etapa confirmada, recursos asociados, intentos, último fallo, estado de la invitación
    /// (<c>none</c>, <c>pending</c>, <c>expired</c>, <c>revoked</c>, <c>accepted</c>) y si el acceso operativo
    /// está habilitado. Nunca devuelve el token de invitación. Solo el cliente técnico que lo registró.
    /// </remarks>
    /// <param name="id">Identificador del aprovisionamiento.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado del aprovisionamiento.</response>
    /// <response code="404">No existe o está fuera del ámbito del cliente técnico.</response>
    [HttpGet("provisioning/{id:guid}")]
    [Authorize(Policy = IntegrationPolicies.ProvisioningRead)]
    [ProducesResponseType(typeof(ApiResponse<TenantProvisioningStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProvisioning(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetTenantProvisioningQuery(id), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Emite (o reemite) la invitación del administrador inicial (ZH-PLATFORM-F4-B).</summary>
    /// <remarks>
    /// Token criptográficamente seguro, de un solo uso, con caducidad de 24 horas; el ERP solo guarda su
    /// hash. Esta respuesta (<c>Cache-Control: no-store</c>) es el ÚNICO lugar donde viaja: Platform lo
    /// entrega al administrador, que establece su contraseña en <c>POST /api/v1/auth/accept-invitation</c>.
    /// Reemitir revoca la invitación anterior. Requiere el administrador preparado y credenciales aún no
    /// establecidas (409 <c>PROVISIONING_STAGE_CONFLICT</c>).
    /// </remarks>
    /// <param name="id">Identificador del aprovisionamiento.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Invitación emitida.</response>
    /// <response code="404">No existe o está fuera del ámbito del cliente técnico.</response>
    /// <response code="409">Etapa que no admite invitación.</response>
    [HttpPost("provisioning/{id:guid}/invitation")]
    [Authorize(Policy = IntegrationPolicies.ProvisioningInvite)]
    [ProducesResponseType(typeof(ApiResponse<TenantProvisioningInvitationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> IssueProvisioningInvitation(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        var result = await _mediator.Send(
            new IssueTenantProvisioningInvitationCommand(
                id,
                ERP.API.Middleware.RequestCorrelationMiddleware.Resolve(HttpContext)
            ),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Valida el aprovisionamiento y habilita el acceso operativo del cliente (ZH-PLATFORM-F4-B).</summary>
    /// <remarks>
    /// Bajo el bloqueo comercial por tenant comprueba: credenciales del administrador establecidas,
    /// administrador activo con membresía Admin activa, empresa activa, derechos comerciales que admiten
    /// operaciones nuevas y consumo dentro de los límites. Solo entonces activa el tenant. Repetir una
    /// activación exitosa devuelve el estado sin modificar el tenant (no rehabilita un tenant suspendido
    /// después). No habilita la facturación electrónica.
    /// </remarks>
    /// <param name="id">Identificador del aprovisionamiento.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Acceso operativo habilitado (o activación previa).</response>
    /// <response code="404">No existe o está fuera del ámbito del cliente técnico.</response>
    /// <response code="409">Etapas pendientes o comprobaciones no superadas (motivo cerrado en <c>data.errors</c>).</response>
    [HttpPost("provisioning/{id:guid}/activate")]
    [Authorize(Policy = IntegrationPolicies.ProvisioningActivate)]
    [ProducesResponseType(typeof(ApiResponse<TenantProvisioningStatusDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ActivateProvisioning(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new ActivateTenantProvisioningCommand(
                id,
                ERP.API.Middleware.RequestCorrelationMiddleware.Resolve(HttpContext)
            ),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }
}
