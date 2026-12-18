using ERP.Application.Common;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
namespace ERP.Application.Modules.Labels;

/// <summary>PublishedSize/DraftSize: dimensiones físicas de la versión publicada vigente y del borrador actual (null si no existen).</summary>
public sealed record LabelTemplateDto(Guid Id, string Name, bool IsActive, Guid? CurrentPublishedVersionId, int? DraftVersionNumber, uint RowVersion,
    LabelSizeDto? PublishedSize, LabelSizeDto? DraftSize);
public sealed record LabelVersionDto(Guid Id, int VersionNumber, bool IsPublished, string DefinitionJson, uint RowVersion, decimal WidthMm, decimal HeightMm);
public sealed record LabelPaperDto(Guid Id, string Name, bool IsActive, PaperDefinition Definition, uint RowVersion);
public sealed record LabelDefaultDto(LabelContext Context, Guid TemplateId, Guid PaperFormatId, string ProfileName, int Dpi, uint RowVersion, bool IsValid);
public sealed record PaperDefinition(string Name, bool IsRoll, decimal WidthMm, decimal HeightMm,
    decimal LeftMm, decimal TopMm, decimal RightMm, decimal BottomMm, int Columns, int Rows, decimal GapXMm, decimal GapYMm);
public sealed record ListLabelTemplatesQuery(int Skip = 0, int Take = 50) : IRequest<Result<IReadOnlyList<LabelTemplateDto>>>, ICompanyScopedRequest;
public sealed record ListLabelVersionsQuery(Guid TemplateId) : IRequest<Result<IReadOnlyList<LabelVersionDto>>>, ICompanyScopedRequest;
public sealed record ListLabelPapersQuery(int Skip = 0, int Take = 50) : IRequest<Result<IReadOnlyList<LabelPaperDto>>>, ICompanyScopedRequest;
public sealed record GetLabelDefaultQuery(LabelContext Context) : IRequest<Result<LabelDefaultDto>>, ICompanyScopedRequest;
/// <summary>Guardar una plantilla nueva: la crea y publica su primera versión en una única transacción.</summary>
public sealed record CreateLabelTemplateCommand(string Name, string DefinitionJson) : IRequest<Result<LabelTemplateDto>>, ICompanyScopedRequest;
/// <summary>
/// Guardar una plantilla existente en una única transacción: aplica el nombre y, si la definición difiere de la
/// publicada vigente, publica una versión nueva (las anteriores se conservan). DraftId/DraftRowVersion identifican el
/// borrador previo de la plantilla, obligatorios si existe: su contenido se reemplaza por la definición guardada.
/// </summary>
public sealed record SaveLabelTemplateCommand(Guid Id, uint RowVersion, string Name, string DefinitionJson,
    Guid? DraftId = null, uint? DraftRowVersion = null) : IRequest<Result<LabelTemplateDto>>, ICompanyScopedRequest;
public enum LabelTemplateAction { Activate, Deactivate }
public sealed record ChangeLabelTemplateCommand(Guid Id, uint RowVersion, LabelTemplateAction Action)
    : IRequest<Result<LabelTemplateDto>>, ICompanyScopedRequest;
public sealed record SaveLabelPaperCommand(Guid? Id, uint? RowVersion, PaperDefinition Definition)
    : IRequest<Result<LabelPaperDto>>, ICompanyScopedRequest;
public sealed record SetLabelPaperActiveCommand(Guid Id, uint RowVersion, bool Active)
    : IRequest<Result<LabelPaperDto>>, ICompanyScopedRequest;
public sealed record SetLabelDefaultCommand(LabelContext Context, Guid TemplateId, Guid PaperFormatId,
    string ProfileName, int Dpi, uint? RowVersion) : IRequest<Result<LabelDefaultDto>>, ICompanyScopedRequest;
/// <summary>Quita la preferencia del contexto (baja lógica); RowVersion es el token del default leído.</summary>
public sealed record ClearLabelDefaultCommand(LabelContext Context, uint RowVersion) : IRequest<Result<bool>>, ICompanyScopedRequest;
