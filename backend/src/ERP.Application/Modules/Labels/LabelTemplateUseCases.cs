using ERP.Application.Common;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
namespace ERP.Application.Modules.Labels;

public sealed class CreateLabelTemplateHandler(LabelSupport s, ILabelFontCatalog fonts)
    : IRequestHandler<CreateLabelTemplateCommand, Result<LabelTemplateDto>>
{
    public async Task<Result<LabelTemplateDto>> Handle(CreateLabelTemplateCommand q, CancellationToken ct)
    {
        var (template, draft) = LabelTemplate.Create(s.Context.TenantId, s.Context.CompanyId, q.Name,
            LabelTemplateDefinition.Parse(q.DefinitionJson, fonts.Families), s.Context.UserId);
        s.Repository.Add(template);
        s.Repository.Add(draft);
        return await s.Save(template.Id, "Template", "Create", ct)
            ? Result<LabelTemplateDto>.Success(s.TemplateDto(template)) : s.SaveFailure<LabelTemplateDto>();
    }
}
public sealed class ChangeLabelTemplateHandler(LabelSupport s, ILabelFontCatalog fonts)
    : IRequestHandler<ChangeLabelTemplateCommand, Result<LabelTemplateDto>>
{
    public async Task<Result<LabelTemplateDto>> Handle(ChangeLabelTemplateCommand q, CancellationToken ct)
    {
        var t = await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, q.Id, ct);
        if (t is null) return LabelSupport.Missing<LabelTemplateDto>();
        if (s.Repository.RowVersion(t) != q.RowVersion) return LabelSupport.Conflict<LabelTemplateDto>();
        s.Repository.Expect(t, q.RowVersion);
        LabelTemplateVersion? v = null;
        if (q.VersionId is { } versionId)
        {
            v = await s.Repository.Version(s.Context.TenantId, s.Context.CompanyId, t.Id, versionId, ct);
            if (v is null) return LabelSupport.Missing<LabelTemplateDto>();
            if (s.Repository.RowVersion(v) != q.VersionRowVersion) return LabelSupport.Conflict<LabelTemplateDto>();
            s.Repository.Expect(v, q.VersionRowVersion!.Value);
        }
        switch (q.Action)
        {
            case LabelTemplateAction.UpdateDraft:
                t.UpdateDraft(v!, LabelTemplateDefinition.Parse(q.DefinitionJson!, fonts.Families), s.Context.UserId); break;
            case LabelTemplateAction.CreateDraft:
                s.Repository.Add(t.CreateDraft(v!, fonts.Families, s.Context.UserId)); break;
            case LabelTemplateAction.Publish: t.Publish(v!, fonts.Families, s.Context.UserId); break;
            case LabelTemplateAction.Rename: t.Rename(q.Name!, s.Context.UserId); break;
            case LabelTemplateAction.Activate: t.Activate(s.Context.UserId); break;
            case LabelTemplateAction.Deactivate: t.Deactivate(s.Context.UserId); break;
            case LabelTemplateAction.Duplicate:
                var copy = t.Duplicate(v!, q.Name!, fonts.Families, s.Context.UserId);
                s.Repository.Add(copy.Template); s.Repository.Add(copy.Draft); t = copy.Template; break;
            default: throw new ArgumentOutOfRangeException(nameof(q));
        }
        return await s.Save(t.Id, "Template", q.Action.ToString(), ct)
            ? Result<LabelTemplateDto>.Success(s.TemplateDto(t)) : s.SaveFailure<LabelTemplateDto>();
    }
}
