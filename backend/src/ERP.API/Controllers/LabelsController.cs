using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.Application.Modules.Labels;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ERP.API.Controllers;

[ApiController]
[Route("api/v1/labels")]
[Authorize(Policy = "perm:" + LabelsPermissions.Manage)]
[Produces("application/json")]
public sealed class LabelsController(IMediator mediator) : ControllerBase
{
    /// <summary>Familias tipográficas autorizadas del runtime, en orden ordinal.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Catálogo oficial; requiere labels.manage y empresa operativa.</response>
    [HttpGet("fonts")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<string>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Fonts(CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new LabelFontsQuery(), ct));

    /// <summary>Preview PDF de una etiqueta con datos ficticios del servidor; no guarda ni publica.</summary>
    /// <remarks>Una fila y copia, papel de dimensiones exactas, sin márgenes. DPI: 203 o 300.
    /// Código ficticio sampleBarcodeType: EAN13 (predeterminado), EAN8 o Code128; sampleBarcodeValue opcional solo para
    /// Code128, validado por el codificador oficial y nunca persistido. Los rechazos nombran el elemento.
    /// Avisos JSON en X-Label-Notices (code, elementId, selectionId); sin logo de muestra se informa MissingLogo.
    /// Cache-Control: no-store. Máximo dos previews activos por usuario/empresa; límites del renderer vigentes.</remarks>
    /// <param name="request">Definición declarativa JSON, DPI objetivo (203 o 300), tipo y código de ejemplo.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">PDF binario; los avisos viajan en X-Label-Notices.</response>
    /// <response code="422">Definición, fuente, geometría, DPI o límite de concurrencia inválidos.</response>
    [HttpPost("designer/preview")]
    [Produces("application/pdf", "application/json")]
    [ProducesResponseType(typeof(byte[]), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Preview(LabelDesignerPreviewCommand request, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await mediator.Send(request, ct);
        if (!result.IsSuccess) return this.ApiFailure(result);
        Response.Headers["X-Label-Notices"] = System.Text.Json.JsonSerializer.Serialize(result.Value!.Notices,
            HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<JsonOptions>>().Value.JsonSerializerOptions);
        Response.Headers["Access-Control-Expose-Headers"] = "X-Label-Notices";
        return File(result.Value.Content, "application/pdf");
    }

    /// <summary>Compatibilidad de los códigos de barras y textos del borrador con el motor de etiquetas.</summary>
    /// <remarks>Por elemento Barcode: caja actual, caja mínima del motor (símbolo, zonas de silencio, módulo entero y
    /// texto legible, redondeada hacia arriba al centésimo de mm), compatibilidad y ajuste al tamaño mínimo validado con
    /// las reglas de la plantilla. Mismas reglas que el preview y la generación; sin PDF, escrituras ni datos reales.
    /// Por elemento Text (texts): resultado de LabelTextLayout con los datos de muestra y las métricas del servidor (Fits,
    /// Truncated, Overflow, Unsupported, Empty), caja actual, medida del texto completo, líneas y alto de línea.</remarks>
    /// <param name="request">Definición declarativa JSON, DPI (203 o 300), tipo de código de ejemplo (EAN13, EAN8, Code128) y
    /// código de ejemplo opcional, solo para Code128 (1 a 100 caracteres admitidos por el codificador oficial).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Resultado por código de barras y por texto, y cajas mínimas con y sin texto legible.</response>
    /// <response code="422">Definición, fuente, DPI, tipo o código de ejemplo inválidos.</response>
    [HttpPost("designer/barcode-check")]
    [ProducesResponseType(typeof(ApiResponse<LabelDesignerBarcodeCheckDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> BarcodeCheck(LabelDesignerBarcodeCheckCommand request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(request, ct));

    /// <summary>Lista las plantillas de etiquetas de la empresa operativa.</summary>
    /// <param name="skip">Registros a omitir; mínimo cero.</param>
    /// <param name="take">Registros a devolver, entre 1 y 200; por defecto 50.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Lista de plantillas con estado, versión publicada y token de concurrencia.</response>
    /// <response code="422">Paginación inválida.</response>
    [HttpGet("templates")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelTemplateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Templates([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelTemplatesQuery(skip, take), ct));
    /// <summary>Consulta las versiones de una plantilla de la empresa operativa.</summary>
    /// <param name="id">Identificador de la plantilla.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Versiones ordenadas por número descendente, con definición y token de concurrencia.</response>
    /// <response code="404">Plantilla inexistente o fuera del ámbito autorizado.</response>
    [HttpGet("templates/{id:guid}/versions")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelVersionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Versions(Guid id, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelVersionsQuery(id), ct));
    /// <summary>Guarda una plantilla nueva: la crea y publica su primera versión en una única transacción.</summary>
    /// <param name="request">Nombre único normalizado y definición declarativa JSON de esquema V1 con al menos un elemento.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Plantilla creada y publicada (versión 1), con su token de concurrencia.</response>
    /// <response code="409">Nombre normalizado ya registrado en la empresa.</response>
    /// <response code="422">Nombre o definición inválidos, o plantilla sin elementos.</response>
    [HttpPost("templates")]
    [ProducesResponseType(typeof(ApiResponse<LabelTemplateDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateLabelTemplateCommand request, CancellationToken ct) =>
        this.ToCreatedOrBadRequest(await mediator.Send(request, ct));
    /// <summary>Guarda una plantilla existente: nombre y, si la definición cambió, una versión nueva publicada, en una única transacción.</summary>
    /// <param name="id">Identificador de la plantilla.</param>
    /// <param name="request">RowVersion leído, nombre y definición completa. draftId y draftRowVersion son obligatorios si la plantilla tiene un borrador previo, que se reemplaza.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Plantilla resultante con su token actualizado; sin cambios no escribe.</response>
    /// <response code="404">Plantilla inexistente o fuera del ámbito autorizado.</response>
    /// <response code="409">Token de plantilla o de borrador obsoleto, o nombre duplicado.</response>
    /// <response code="422">Nombre o definición inválidos, plantilla sin elementos o inactiva.</response>
    [HttpPut("templates/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LabelTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save(Guid id, SaveLabelTemplateRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SaveLabelTemplateCommand(id, request.RowVersion, request.Name,
            request.DefinitionJson, request.DraftId, request.DraftRowVersion), ct));
    /// <summary>Activa o desactiva una plantilla; no modifica sus versiones.</summary>
    /// <param name="id">Identificador de la plantilla.</param>
    /// <param name="request">Acción (Activate o Deactivate) y rowVersion de la plantilla.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Plantilla resultante y token actualizado.</response>
    /// <response code="404">Plantilla inexistente o fuera del ámbito autorizado.</response>
    /// <response code="409">Token obsoleto.</response>
    /// <response code="422">Acción o transición de estado inválida.</response>
    [HttpPost("templates/{id:guid}/changes")]
    [ProducesResponseType(typeof(ApiResponse<LabelTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Change(Guid id, ChangeLabelTemplateRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new ChangeLabelTemplateCommand(id, request.RowVersion, request.Action), ct));
    /// <summary>Lista los formatos de papel de la empresa operativa.</summary>
    /// <param name="skip">Registros a omitir; mínimo cero.</param>
    /// <param name="take">Registros a devolver, entre 1 y 200; por defecto 50.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Formatos con geometría, estado y token de concurrencia.</response>
    /// <response code="422">Paginación inválida.</response>
    [HttpGet("paper-formats")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelPaperDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Papers([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelPapersQuery(skip, take), ct));
    /// <summary>Crea un formato de hoja o rollo en la empresa operativa.</summary>
    /// <param name="request">Nombre, tipo de papel, dimensiones, márgenes, cuadrícula y separaciones en milímetros.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Formato creado con su definición y token de concurrencia.</response>
    /// <response code="409">Nombre normalizado ya registrado en la empresa.</response>
    /// <response code="422">Nombre o geometría inválidos.</response>
    [HttpPost("paper-formats")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePaper(PaperDefinition request, CancellationToken ct) =>
        this.ToCreatedOrBadRequest(await mediator.Send(new SaveLabelPaperCommand(null, null, request), ct));
    /// <summary>Actualiza la definición de un formato de papel existente.</summary>
    /// <param name="id">Identificador del formato.</param>
    /// <param name="request">RowVersion leído y definición completa del formato, con medidas en milímetros.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Formato actualizado con su token de concurrencia.</response>
    /// <response code="404">Formato inexistente o fuera del ámbito autorizado.</response>
    /// <response code="409">Token obsoleto o nombre normalizado duplicado.</response>
    /// <response code="422">Token, nombre o geometría inválidos.</response>
    [HttpPut("paper-formats/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePaper(Guid id, UpdateLabelPaperRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SaveLabelPaperCommand(id, request.RowVersion, request.Definition), ct));
    /// <summary>Activa o desactiva un formato sin borrar ni reasignar defaults.</summary>
    /// <param name="id">Identificador del formato.</param>
    /// <param name="request">RowVersion leído y estado active solicitado.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Formato con el nuevo estado y token de concurrencia.</response>
    /// <response code="404">Formato inexistente o fuera del ámbito autorizado.</response>
    /// <response code="409">El token de concurrencia está obsoleto.</response>
    /// <response code="422">Token inválido o formato ya en el estado solicitado.</response>
    [HttpPost("paper-formats/{id:guid}/active")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetPaperActive(Guid id, LabelActiveRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SetLabelPaperActiveCommand(id, request.RowVersion, request.Active), ct));
    /// <summary>Consulta el default de etiquetas de un contexto de la empresa operativa.</summary>
    /// <param name="context">Contexto registrado: Central, Items, Purchases o Inventory.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Asignación y perfil PDF; isValid indica si las referencias siguen disponibles y compatibles.</response>
    /// <response code="404">El contexto no tiene un default en la empresa operativa.</response>
    /// <response code="422">Contexto no registrado o no enlazable.</response>
    [HttpGet("defaults/{context}")]
    [ProducesResponseType(typeof(ApiResponse<LabelDefaultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Default(LabelContext context, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new GetLabelDefaultQuery(context), ct));
    /// <summary>Asigna una plantilla publicada, un formato compatible y un perfil PDF a un contexto.</summary>
    /// <param name="context">Contexto registrado: Central, Items, Purchases o Inventory.</param>
    /// <param name="request">TemplateId y paperFormatId de la empresa, profileName y dpi (203 o 300). RowVersion es null para el alta y el token leído para reemplazar una asignación.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Default guardado con perfil PDF integrado y token de concurrencia.</response>
    /// <response code="404">Plantilla, publicación vigente o formato no disponibles en el ámbito autorizado.</response>
    /// <response code="409">Asignación concurrente o token ausente u obsoleto para el estado persistido.</response>
    /// <response code="422">Contexto, perfil o referencias inactivos, inválidos o incompatibles.</response>
    [HttpPut("defaults/{context}")]
    [ProducesResponseType(typeof(ApiResponse<LabelDefaultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDefault(LabelContext context, LabelDefaultRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SetLabelDefaultCommand(context, request.TemplateId,
            request.PaperFormatId, request.ProfileName, request.Dpi, request.RowVersion), ct));
    /// <summary>Quita la configuración predeterminada de un contexto; la impresión exige entonces selección explícita.</summary>
    /// <remarks>Baja lógica: la asignación se conserva inactiva, sin modificar plantillas ni formatos. GET responde 404 y un
    /// PUT posterior con rowVersion=null vuelve a asignarla.</remarks>
    /// <param name="context">Contexto registrado: Central, Items, Purchases o Inventory.</param>
    /// <param name="request">RowVersion del default leído.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Configuración predeterminada quitada.</response>
    /// <response code="404">El contexto no tiene un default en la empresa operativa.</response>
    /// <response code="409">El token de concurrencia está obsoleto.</response>
    /// <response code="422">Contexto no registrado o token inválido.</response>
    [HttpPost("defaults/{context}/clear")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearDefault(LabelContext context, LabelRowVersionRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new ClearLabelDefaultCommand(context, request.RowVersion), ct));
}
public sealed record LabelRowVersionRequest(uint RowVersion);
public sealed record ChangeLabelTemplateRequest(uint RowVersion, LabelTemplateAction Action);
public sealed record SaveLabelTemplateRequest(uint RowVersion, string Name, string DefinitionJson, Guid? DraftId = null, uint? DraftRowVersion = null);
public sealed record UpdateLabelPaperRequest(uint RowVersion, PaperDefinition Definition);
public sealed record LabelActiveRequest(uint RowVersion, bool Active);
public sealed record LabelDefaultRequest(Guid TemplateId, Guid PaperFormatId, string ProfileName, int Dpi, uint? RowVersion);
