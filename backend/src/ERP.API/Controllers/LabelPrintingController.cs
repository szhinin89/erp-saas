using System.Globalization;
using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.Application.Modules.Labels;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ERP.API.Controllers;

/// <summary>
/// Generación operativa de etiquetas (contextos Central e Items). Separada de la administración
/// (<c>labels.manage</c>): solo expone plantillas publicadas vigentes y formatos activos.
/// </summary>
[ApiController]
[Route("api/v1/labels/printing")]
[Authorize(Policy = "perm:" + LabelsPermissions.Generate)]
[Produces("application/json")]
public sealed class LabelPrintingController(IMediator mediator) : ControllerBase
{
    public const string CountHeader = "X-Label-Count";
    public const string PagesHeader = "X-Label-Pages";
    public const string ResolvedAtHeader = "X-Label-Resolved-At";
    public const string NoticeCountHeader = "X-Label-Notice-Count";

    /// <summary>Lista las plantillas activas con versión publicada vigente de la empresa operativa.</summary>
    /// <remarks>No expone borradores, versiones históricas ni definiciones; requiere labels.generate.</remarks>
    /// <param name="skip">Registros a omitir; mínimo cero.</param>
    /// <param name="take">Registros a devolver, entre 1 y 200; por defecto 50.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Plantillas con identidad, número y dimensiones de la versión publicada vigente.</response>
    /// <response code="422">Paginación inválida.</response>
    [HttpGet("templates")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelPrintTemplateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Templates([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelPrintTemplatesQuery(skip, take), ct));

    /// <summary>Lista los formatos de papel activos de la empresa operativa.</summary>
    /// <remarks>Sin tokens administrativos; requiere labels.generate.</remarks>
    /// <param name="skip">Registros a omitir; mínimo cero.</param>
    /// <param name="take">Registros a devolver, entre 1 y 200; por defecto 50.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Formatos activos con su geometría en milímetros.</response>
    /// <response code="422">Paginación inválida.</response>
    [HttpGet("paper-formats")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelPrintPaperDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Papers([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelPrintPapersQuery(skip, take), ct));

    /// <summary>Consulta la configuración predeterminada operativa de un contexto y su validez actual.</summary>
    /// <remarks>Solo Central e Items. Un default inválido conserva sus referencias, no se reasigna y exige selección explícita.</remarks>
    /// <param name="context">Contexto operativo: Central o Items.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Referencias, perfil PDF, versión publicada vigente si es válido e isValid.</response>
    /// <response code="404">El contexto no tiene un default en la empresa operativa.</response>
    /// <response code="422">Contexto no admitido para generación operativa.</response>
    [HttpGet("defaults/{context}")]
    [ProducesResponseType(typeof(ApiResponse<LabelPrintDefaultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Default(LabelContext context, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new GetLabelPrintDefaultQuery(context), ct));

    /// <summary>Prepara un trabajo de etiquetas: resuelve configuración y datos comerciales autorizados y compone sin generar PDF.</summary>
    /// <remarks>Precedencia: selección explícita válida, default válido del contexto, selección requerida; una selección
    /// explícita inválida se rechaza. Tenant, empresa y usuario provienen de la sesión. Permisos: labels.generate e
    /// items.view, más pricing.view si la plantilla usa precio. Límites: 200 filas, 1.000 copias, dos trabajos activos
    /// por usuario/empresa y 30 segundos. Devuelve la huella SHA-256 que generate exige; no persiste nada.</remarks>
    /// <param name="request">Contexto, filas (selectionId, itemId, variantId, packagingLevelId, copies) y referencias
    /// opcionales de plantilla/versión, formato, perfil (profileName y dpi juntos) y lista de precios.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Configuración efectiva, filas con datos usados, recuentos, avisos, momento UTC y huella.</response>
    /// <response code="403">Sin permiso de generación o de lectura comercial requerida.</response>
    /// <response code="422">Solicitud, configuración, filas, datos comerciales, geometría o límite inválidos.</response>
    [HttpPost("prepare")]
    [ProducesResponseType(typeof(ApiResponse<LabelPreparationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Prepare(LabelPrintRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new PrepareLabelPrintCommand(request), ct));

    /// <summary>Genera el PDF definitivo de una solicitud preparada, volviendo a autorizar, resolver y componer.</summary>
    /// <remarks>Si cambió cualquier dato material desde prepare (configuración, plantilla, papel, perfil, precios,
    /// barcode, logo, filas o copias) responde 409 LABEL_PREPARATION_STALE sin PDF. Éxito: application/pdf binario,
    /// Cache-Control: no-store, sin envelope ni almacenamiento. Headers expuestos por CORS: X-Label-Count (etiquetas),
    /// X-Label-Pages (páginas), X-Label-Resolved-At (instante UTC ISO 8601) y X-Label-Notice-Count (avisos; el detalle
    /// se obtiene en prepare). Errores con envelope JSON oficial.</remarks>
    /// <param name="request">Huella de preparación (fingerprint) y la misma solicitud enviada a prepare.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">PDF binario con los metadatos en headers.</response>
    /// <response code="403">Sin permiso de generación o de lectura comercial requerida.</response>
    /// <response code="409">La información material cambió desde la preparación; prepare nuevamente.</response>
    /// <response code="422">Solicitud, huella, configuración, datos, geometría o límite inválidos.</response>
    [HttpPost("generate")]
    [Produces("application/pdf", "application/json")]
    [ProducesResponseType(typeof(byte[]), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Generate(LabelGenerateRequest request, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await mediator.Send(new GenerateLabelPrintCommand(request.Request, request.Fingerprint), ct);
        if (!result.IsSuccess) return this.ApiFailure(result);
        var document = result.Value!;
        Response.Headers[CountHeader] = document.LabelCount.ToString(CultureInfo.InvariantCulture);
        Response.Headers[PagesHeader] = document.PageCount.ToString(CultureInfo.InvariantCulture);
        Response.Headers[ResolvedAtHeader] = document.ResolvedAtUtc.ToString("O", CultureInfo.InvariantCulture);
        Response.Headers[NoticeCountHeader] = document.NoticeCount.ToString(CultureInfo.InvariantCulture);
        Response.Headers["Access-Control-Expose-Headers"] = string.Join(", ", CountHeader, PagesHeader, ResolvedAtHeader, NoticeCountHeader);
        return File(document.Content, "application/pdf");
    }
}

/// <summary>Cuerpo de generate: la huella devuelta por prepare y la misma solicitud.</summary>
public sealed record LabelGenerateRequest(string Fingerprint, LabelPrintRequest Request);
