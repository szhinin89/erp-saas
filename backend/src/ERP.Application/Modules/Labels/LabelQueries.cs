using ERP.Application.Common;
using ERP.Domain.Exceptions;
using MediatR;
namespace ERP.Application.Modules.Labels;

public sealed class LabelQueries(LabelSupport s) :
    IRequestHandler<ListLabelTemplatesQuery, Result<IReadOnlyList<LabelTemplateDto>>>,
    IRequestHandler<ListLabelVersionsQuery, Result<IReadOnlyList<LabelVersionDto>>>,
    IRequestHandler<ListLabelPapersQuery, Result<IReadOnlyList<LabelPaperDto>>>,
    IRequestHandler<GetLabelDefaultQuery, Result<LabelDefaultDto>>
{
    public async Task<Result<IReadOnlyList<LabelTemplateDto>>> Handle(ListLabelTemplatesQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<LabelTemplateDto>>.Success(await s.TemplateDtos(await s.Repository.Templates(s.Context.TenantId, s.Context.CompanyId, q.Skip, q.Take, ct), ct));
    public async Task<Result<IReadOnlyList<LabelVersionDto>>> Handle(ListLabelVersionsQuery q, CancellationToken ct)
    {
        if (await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, q.TemplateId, ct) is null)
            return LabelSupport.Missing<IReadOnlyList<LabelVersionDto>>();
        return Result<IReadOnlyList<LabelVersionDto>>.Success((await s.Repository.Versions(s.Context.TenantId, s.Context.CompanyId, q.TemplateId, ct)).Select(s.VersionDto).ToArray());
    }
    public async Task<Result<IReadOnlyList<LabelPaperDto>>> Handle(ListLabelPapersQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<LabelPaperDto>>.Success((await s.Repository.Papers(s.Context.TenantId, s.Context.CompanyId, q.Skip, q.Take, ct)).Select(s.PaperDto).ToArray());
    public async Task<Result<LabelDefaultDto>> Handle(GetLabelDefaultQuery q, CancellationToken ct)
    {
        var d = await s.Repository.Default(s.Context.TenantId, s.Context.CompanyId, q.Context, ct);
        if (d is null || !d.IsActive) return LabelSupport.Missing<LabelDefaultDto>();
        var t = await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, d.TemplateId, ct);
        var p = await s.Repository.Paper(s.Context.TenantId, s.Context.CompanyId, d.PaperFormatId, ct);
        var v = t?.CurrentPublishedVersionId is { } id
            ? await s.Repository.Version(s.Context.TenantId, s.Context.CompanyId, t.Id, id, ct) : null;
        var valid = t is not null && p is not null && v is not null;
        if (valid)
        {
            try { d.ValidateReferences(t!, v!, p!); }
            catch (DomainRuleViolationException) { valid = false; }
        }
        return Result<LabelDefaultDto>.Success(s.DefaultDto(d, valid));
    }
}
