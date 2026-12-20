using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.API.Integration;
using ERP.Application.Modules.Integration.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ERP.API.Controllers.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — único endpoint de emisión de tokens técnicos <c>IntegrationBearer</c>. Credenciales
/// de cliente (<c>clientId</c> + <c>clientSecret</c>) registradas por el operador del despliegue; no
/// acepta sesiones humanas ni emite refresh tokens. Solo HTTPS.
/// </summary>
[ApiController]
[Route("api/integration/v1/token")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class IntegrationTokenController : ControllerBase
{
    private readonly IMediator _mediator;

    public IntegrationTokenController(IMediator mediator) => _mediator = mediator;

    /// <summary>Emite un token técnico de 10 minutos para un cliente de integración.</summary>
    /// <remarks>
    /// El token lleva el actor técnico (<c>sub</c>), <c>client_id</c>, la versión de credencial
    /// (<c>cver</c>) y un <c>scp</c> por scope concedido. Cada petición autenticada revalida que el
    /// cliente siga habilitado y con la misma versión de credencial. Cualquier fallo de credenciales
    /// (cliente desconocido o deshabilitado, secreto incorrecto o integración deshabilitada) responde
    /// el mismo 401 <c>INTEGRATION_INVALID_CLIENT</c>. Límites por IP y por identidad técnica (429).
    /// La respuesta no se almacena en caché (<c>Cache-Control: no-store</c>).
    /// </remarks>
    /// <param name="request">Credenciales del cliente técnico.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Token emitido.</response>
    /// <response code="401">Credenciales no válidas (<c>INTEGRATION_INVALID_CLIENT</c>).</response>
    /// <response code="403">Petición sin HTTPS (<c>INTEGRATION_HTTPS_REQUIRED</c>).</response>
    [HttpPost]
    [EnableRateLimiting(IntegrationPolicies.TokenIpRateLimit)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationTokenDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Issue(
        [FromBody] IntegrationTokenRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(
            new IssueIntegrationTokenCommand(
                request,
                HttpContext.Connection.RemoteIpAddress?.ToString()
            ),
            cancellationToken
        );
        return this.ToOkOrBadRequest(result);
    }
}
