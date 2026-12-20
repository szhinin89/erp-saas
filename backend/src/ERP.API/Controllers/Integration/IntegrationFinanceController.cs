using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.API.Integration;
using ERP.Application.Modules.Integration.Finance;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ERP.API.Controllers.Integration;

/// <summary>
/// ZH-PLATFORM-F5-A — frontera financiera de la integración: solo la identidad técnica <c>Financial</c>,
/// sobre el único contexto facturador de ZH declarado en la configuración protegida del despliegue
/// (tenant protegido, empresa facturadora, sucursal, caja y punto de emisión). Solo HTTPS y solo token
/// <c>IntegrationBearer</c>; cada acción exige identidad Financial y su scope. Los encabezados de contexto
/// (<c>X-Company-Id</c>, <c>X-Branch-Id</c>) se ignoran. Facturas (F5-B2) y cobros bancarios (F5-C) usan los motores existentes del ERP.
/// </summary>
[ApiController]
[Route("api/integration/v1/finance")]
[Authorize(Policy = IntegrationPolicies.Api)]
[Produces("application/json")]
public sealed class IntegrationFinanceController : ControllerBase
{
    private readonly IMediator _mediator;

    public IntegrationFinanceController(IMediator mediator) => _mediator = mediator;

    /// <summary>Contexto facturador autorizado y sus precondiciones verificables.</summary>
    /// <remarks>
    /// Solo lectura: no abre cajas, no crea sesiones, no consume secuenciales, no emite documentos ni
    /// escribe. El contexto se resuelve desde la configuración del cliente técnico y se valida contra la
    /// persistencia en cada petición: si no coincide (tenant, empresa, sucursal, caja o punto inexistentes
    /// o no asociados) responde 409 <c>INTEGRATION_FINANCE_CONTEXT_INVALID</c> sin detalle (error de
    /// configuración). Si es coherente responde 200 con <c>availability</c> <c>Available</c> o
    /// <c>Unavailable</c> y los códigos cerrados que lo bloquean (<c>blockingCodes</c>) o advierten
    /// (<c>warningCodes</c>), calculados con company-readiness para esa sucursal y esa caja.
    /// <c>Available</c> no autoriza ninguna factura ni cobro: cada operación futura revalida todo.
    /// </remarks>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Contexto coherente; disponibilidad operativa en <c>availability</c>.</response>
    /// <response code="401">Sin token técnico válido o credencial revocada.</response>
    /// <response code="403">Identidad no financiera, scope <c>integration.finance.context.read</c> ausente o petición sin HTTPS.</response>
    /// <response code="409">Contexto configurado incoherente con la persistencia (<c>INTEGRATION_FINANCE_CONTEXT_INVALID</c>).</response>
    [HttpGet("context")]
    [Authorize(Policy = IntegrationPolicies.FinanceContextRead)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationFinancialContextDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetContext(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetFinancialIntegrationContextQuery(), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Emite (o recupera) la factura electrónica 01 de una obligación comercial.</summary>
    /// <remarks>
    /// ZH-PLATFORM-F5-B2. Idempotente por <c>externalOperationId</c> (único en el ERP): misma obligación y
    /// mismo contenido devuelven la operación existente sin consumir secuenciales; contenido distinto responde
    /// 409 <c>INTEGRATION_FINANCE_INVOICE_CONFLICT</c>; una obligación de otra empresa emisora nunca se
    /// redirige (409 <c>INTEGRATION_FINANCE_INVOICE_ISSUER_MISMATCH</c>); una solicitud concurrente de la
    /// misma obligación responde 409 <c>INTEGRATION_FINANCE_INVOICE_IN_PROGRESS</c>. Tenant, empresa,
    /// sucursal, caja, punto, identidad operativa, impuestos, secuencial y contabilización los resuelve el
    /// ERP. La venta es a crédito (cartera, sin cobros). <c>sriAuthorized</c> solo es true con autorización
    /// definitiva del SRI; mientras tanto <c>electronicStatus</c> informa el estado del comprobante.
    /// </remarks>
    /// <param name="request">Obligación, cliente, fecha, referencia, período, condición de pago y líneas de servicios ERP.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Factura emitida o recuperada (estado de procesamiento, electrónico y cartera).</response>
    /// <response code="401">Sin token técnico válido.</response>
    /// <response code="403">Identidad no financiera, scope <c>integration.finance.invoices.create</c> ausente o sin HTTPS.</response>
    /// <response code="409">Conflicto de contenido, en proceso, otra empresa emisora, contexto inválido o ejecución rechazada.</response>
    /// <response code="422">Solicitud inválida (<c>INTEGRATION_FINANCE_INVOICE_INVALID</c>) o rechazada por el motor de Ventas (<c>INTEGRATION_FINANCE_INVOICE_REJECTED</c>).</response>
    [HttpPost("invoices")]
    [Authorize(Policy = IntegrationPolicies.FinanceInvoicesCreate)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationFinancialInvoiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> IssueInvoice(
        [FromBody] IntegrationFinancialInvoiceRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(new IssueFinancialInvoiceCommand(request), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Consulta el resultado de una obligación ya registrada (solo lectura).</summary>
    /// <remarks>
    /// ZH-PLATFORM-F5-B2. Solo obligaciones de la empresa facturadora vigente; otra empresa o inexistente
    /// responden 404 igual. Revalida identidad, contexto y el permiso operativo de lectura.
    /// </remarks>
    /// <param name="externalOperationId">Identificador externo estable de la obligación.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado de procesamiento, factura, estado electrónico y cartera.</response>
    /// <response code="401">Sin token técnico válido.</response>
    /// <response code="403">Identidad no financiera, scope <c>integration.finance.invoices.read</c> ausente o sin HTTPS.</response>
    /// <response code="404">Obligación inexistente o de otra empresa emisora.</response>
    /// <response code="409">Contexto inválido o ejecución rechazada.</response>
    [HttpGet("invoices/{externalOperationId}")]
    [Authorize(Policy = IntegrationPolicies.FinanceInvoicesRead)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationFinancialInvoiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetInvoice(string externalOperationId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetFinancialInvoiceQuery(externalOperationId), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Registra (o recupera) el cobro bancario de una obligación facturada.</summary>
    /// <remarks>
    /// ZH-PLATFORM-F5-C. Idempotente por <c>externalOperationId</c> (único en el ERP, vinculado a una intención
    /// estable del motor de Finanzas): misma operación y mismo contenido devuelven el cobro existente (también
    /// tras perder la respuesta o rotar credenciales); contenido distinto responde 409
    /// <c>INTEGRATION_FINANCE_COLLECTION_CONFLICT</c>; una operación de otra empresa emisora nunca se redirige
    /// (409 <c>INTEGRATION_FINANCE_COLLECTION_ISSUER_MISMATCH</c>); solicitudes concurrentes producen un solo cobro.
    /// Cliente, empresa, cartera y cuotas los resuelve el ERP desde la obligación facturada por F5-B2. Solo medios
    /// no físicos (transferencia o tarjeta) con cuenta bancaria activa de la empresa: nunca efectivo ni cajas.
    /// Cobro total o parcial (con o sin cuotas explícitas); nunca superior al saldo ni convertido en anticipo. La
    /// transacción, el bloqueo de cartera, los saldos y la contabilización son los del motor existente.
    /// </remarks>
    /// <param name="request">Operación, obligación facturada, importe, fecha, forma de pago, cuenta bancaria, referencia y cuotas.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Cobro registrado o recuperado (cobro, importes, saldo oficial y referencia contable).</response>
    /// <response code="401">Sin token técnico válido.</response>
    /// <response code="403">Identidad no financiera, scope <c>integration.finance.collections.create</c> ausente o sin HTTPS.</response>
    /// <response code="409">Conflicto de contenido, otra empresa emisora, contexto inválido o ejecución rechazada.</response>
    /// <response code="422">Solicitud inválida (<c>INTEGRATION_FINANCE_COLLECTION_INVALID</c>) o rechazada por el motor de Finanzas (<c>INTEGRATION_FINANCE_COLLECTION_REJECTED</c>).</response>
    [HttpPost("collections")]
    [Authorize(Policy = IntegrationPolicies.FinanceCollectionsCreate)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationFinancialCollectionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RegisterCollection(
        [FromBody] IntegrationFinancialCollectionRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await _mediator.Send(new RegisterFinancialCollectionCommand(request), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }

    /// <summary>Consulta el resultado de una operación de cobro ya registrada (solo lectura).</summary>
    /// <remarks>
    /// ZH-PLATFORM-F5-C. Sin efectos financieros. Solo operaciones de la empresa facturadora vigente; otra empresa o
    /// inexistente responden 404 igual. Revalida identidad, contexto y el permiso operativo de lectura.
    /// </remarks>
    /// <param name="externalOperationId">Identificador externo estable de la operación de cobro.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <response code="200">Estado de procesamiento, cobro, importes, saldo oficial de la cartera y referencia contable.</response>
    /// <response code="401">Sin token técnico válido.</response>
    /// <response code="403">Identidad no financiera, scope <c>integration.finance.collections.read</c> ausente o sin HTTPS.</response>
    /// <response code="404">Operación inexistente o de otra empresa emisora.</response>
    /// <response code="409">Contexto inválido o ejecución rechazada.</response>
    [HttpGet("collections/{externalOperationId}")]
    [Authorize(Policy = IntegrationPolicies.FinanceCollectionsRead)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ApiResponse<IntegrationFinancialCollectionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetCollection(string externalOperationId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetFinancialCollectionQuery(externalOperationId), cancellationToken);
        return this.ToOkOrBadRequest(result);
    }
}
