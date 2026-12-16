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
    [HttpGet("templates")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelTemplateDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Templates([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelTemplatesQuery(skip, take), ct));
    [HttpGet("templates/{id:guid}/versions")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelVersionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Versions(Guid id, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelVersionsQuery(id), ct));
    [HttpPost("templates")]
    [ProducesResponseType(typeof(ApiResponse<LabelTemplateDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateLabelTemplateCommand request, CancellationToken ct) =>
        this.ToCreatedOrBadRequest(await mediator.Send(request, ct));
    [HttpPost("templates/{id:guid}/changes")]
    [ProducesResponseType(typeof(ApiResponse<LabelTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Change(Guid id, ChangeLabelTemplateRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new ChangeLabelTemplateCommand(id, request.RowVersion, request.Action,
            request.VersionId, request.VersionRowVersion, request.Name, request.DefinitionJson), ct));
    [HttpGet("paper-formats")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LabelPaperDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Papers([FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        this.ToOkOrBadRequest(await mediator.Send(new ListLabelPapersQuery(skip, take), ct));
    [HttpPost("paper-formats")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePaper(PaperDefinition request, CancellationToken ct) =>
        this.ToCreatedOrBadRequest(await mediator.Send(new SaveLabelPaperCommand(null, null, request), ct));
    [HttpPut("paper-formats/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePaper(Guid id, UpdateLabelPaperRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SaveLabelPaperCommand(id, request.RowVersion, request.Definition), ct));
    [HttpPost("paper-formats/{id:guid}/active")]
    [ProducesResponseType(typeof(ApiResponse<LabelPaperDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetPaperActive(Guid id, LabelActiveRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SetLabelPaperActiveCommand(id, request.RowVersion, request.Active), ct));
    [HttpGet("defaults/{context}")]
    [ProducesResponseType(typeof(ApiResponse<LabelDefaultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Default(LabelContext context, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new GetLabelDefaultQuery(context), ct));
    [HttpPut("defaults/{context}")]
    [ProducesResponseType(typeof(ApiResponse<LabelDefaultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDefault(LabelContext context, LabelDefaultRequest request, CancellationToken ct) =>
        this.ToOkOrBadRequest(await mediator.Send(new SetLabelDefaultCommand(context, request.TemplateId,
            request.PaperFormatId, request.ProfileName, request.Dpi, request.RowVersion), ct));
}
public sealed record ChangeLabelTemplateRequest(uint RowVersion, LabelTemplateAction Action, Guid? VersionId = null,
    uint? VersionRowVersion = null, string? Name = null, string? DefinitionJson = null);
public sealed record UpdateLabelPaperRequest(uint RowVersion, PaperDefinition Definition);
public sealed record LabelActiveRequest(uint RowVersion, bool Active);
public sealed record LabelDefaultRequest(Guid TemplateId, Guid PaperFormatId, string ProfileName, int Dpi, uint? RowVersion);
