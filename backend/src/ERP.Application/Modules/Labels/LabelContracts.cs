using ERP.Application.Common;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
namespace ERP.Application.Modules.Labels;

public sealed record LabelTemplateDto(Guid Id, string Name, bool IsActive, Guid? CurrentPublishedVersionId, int? DraftVersionNumber, uint RowVersion);
public sealed record LabelVersionDto(Guid Id, int VersionNumber, bool IsPublished, string DefinitionJson, uint RowVersion);
public sealed record LabelPaperDto(Guid Id, string Name, bool IsActive, PaperDefinition Definition, uint RowVersion);
public sealed record LabelDefaultDto(LabelContext Context, Guid TemplateId, Guid PaperFormatId, string ProfileName, int Dpi, uint RowVersion, bool IsValid);
public sealed record PaperDefinition(string Name, bool IsRoll, decimal WidthMm, decimal HeightMm,
    decimal LeftMm, decimal TopMm, decimal RightMm, decimal BottomMm, int Columns, int Rows, decimal GapXMm, decimal GapYMm);
public sealed record ListLabelTemplatesQuery(int Skip = 0, int Take = 50) : IRequest<Result<IReadOnlyList<LabelTemplateDto>>>, ICompanyScopedRequest;
public sealed record ListLabelVersionsQuery(Guid TemplateId) : IRequest<Result<IReadOnlyList<LabelVersionDto>>>, ICompanyScopedRequest;
public sealed record ListLabelPapersQuery(int Skip = 0, int Take = 50) : IRequest<Result<IReadOnlyList<LabelPaperDto>>>, ICompanyScopedRequest;
public sealed record GetLabelDefaultQuery(LabelContext Context) : IRequest<Result<LabelDefaultDto>>, ICompanyScopedRequest;
public sealed record CreateLabelTemplateCommand(string Name, string DefinitionJson) : IRequest<Result<LabelTemplateDto>>, ICompanyScopedRequest;
public enum LabelTemplateAction { UpdateDraft, CreateDraft, Publish, Rename, Activate, Deactivate, Duplicate }
public sealed record ChangeLabelTemplateCommand(Guid Id, uint RowVersion, LabelTemplateAction Action,
    Guid? VersionId = null, uint? VersionRowVersion = null, string? Name = null, string? DefinitionJson = null)
    : IRequest<Result<LabelTemplateDto>>, ICompanyScopedRequest;
public sealed record SaveLabelPaperCommand(Guid? Id, uint? RowVersion, PaperDefinition Definition)
    : IRequest<Result<LabelPaperDto>>, ICompanyScopedRequest;
public sealed record SetLabelPaperActiveCommand(Guid Id, uint RowVersion, bool Active)
    : IRequest<Result<LabelPaperDto>>, ICompanyScopedRequest;
public sealed record SetLabelDefaultCommand(LabelContext Context, Guid TemplateId, Guid PaperFormatId,
    string ProfileName, int Dpi, uint? RowVersion) : IRequest<Result<LabelDefaultDto>>, ICompanyScopedRequest;
