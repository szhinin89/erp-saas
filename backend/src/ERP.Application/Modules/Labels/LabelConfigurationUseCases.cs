using ERP.Application.Common;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
namespace ERP.Application.Modules.Labels;

public sealed class SaveLabelPaperHandler(LabelSupport s) : IRequestHandler<SaveLabelPaperCommand, Result<LabelPaperDto>>
{
    public async Task<Result<LabelPaperDto>> Handle(SaveLabelPaperCommand q, CancellationToken ct)
    {
        var d = q.Definition;
        LabelPaperFormat paper;
        if (q.Id is { } id)
        {
            var existing = await s.Repository.Paper(s.Context.TenantId, s.Context.CompanyId, id, ct);
            if (existing is null) return LabelSupport.Missing<LabelPaperDto>();
            paper = existing;
            if (s.Repository.RowVersion(paper) != q.RowVersion) return LabelSupport.Conflict<LabelPaperDto>();
            s.Repository.Expect(paper, q.RowVersion!.Value);
            paper.Update(d.Name, d.IsRoll, d.WidthMm, d.HeightMm, d.LeftMm, d.TopMm, d.RightMm, d.BottomMm, d.Columns, d.Rows, d.GapXMm, d.GapYMm, s.Context.UserId);
        }
        else
        {
            paper = LabelPaperFormat.Create(s.Context.TenantId, s.Context.CompanyId, d.Name, d.IsRoll, d.WidthMm, d.HeightMm,
                d.LeftMm, d.TopMm, d.RightMm, d.BottomMm, d.Columns, d.Rows, d.GapXMm, d.GapYMm, s.Context.UserId);
            s.Repository.Add(paper);
        }
        return await s.Save(paper.Id, "Paper", q.Id is null ? "Create" : "Update", ct)
            ? Result<LabelPaperDto>.Success(s.PaperDto(paper)) : s.SaveFailure<LabelPaperDto>();
    }
}
public sealed class SetLabelPaperActiveHandler(LabelSupport s) : IRequestHandler<SetLabelPaperActiveCommand, Result<LabelPaperDto>>
{
    public async Task<Result<LabelPaperDto>> Handle(SetLabelPaperActiveCommand q, CancellationToken ct)
    {
        var paper = await s.Repository.Paper(s.Context.TenantId, s.Context.CompanyId, q.Id, ct);
        if (paper is null) return LabelSupport.Missing<LabelPaperDto>();
        if (s.Repository.RowVersion(paper) != q.RowVersion) return LabelSupport.Conflict<LabelPaperDto>();
        s.Repository.Expect(paper, q.RowVersion);
        if (q.Active) paper.Activate(s.Context.UserId); else paper.Deactivate(s.Context.UserId);
        return await s.Save(paper.Id, "Paper", q.Active ? "Activate" : "Deactivate", ct)
            ? Result<LabelPaperDto>.Success(s.PaperDto(paper)) : s.SaveFailure<LabelPaperDto>();
    }
}
public sealed class SetLabelDefaultHandler(LabelSupport s) : IRequestHandler<SetLabelDefaultCommand, Result<LabelDefaultDto>>
{
    public async Task<Result<LabelDefaultDto>> Handle(SetLabelDefaultCommand q, CancellationToken ct)
    {
        var t = await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, q.TemplateId, ct);
        var p = await s.Repository.Paper(s.Context.TenantId, s.Context.CompanyId, q.PaperFormatId, ct);
        var v = t?.CurrentPublishedVersionId is { } id
            ? await s.Repository.Version(s.Context.TenantId, s.Context.CompanyId, q.TemplateId, id, ct) : null;
        if (t is null || p is null || v is null) return LabelSupport.Missing<LabelDefaultDto>();
        var entry = await s.Repository.Default(s.Context.TenantId, s.Context.CompanyId, q.Context, ct);
        var profile = new LabelPrintProfile(q.ProfileName, q.Dpi);
        if (entry is null)
        {
            if (q.RowVersion is not null) return LabelSupport.Conflict<LabelDefaultDto>();
            entry = LabelContextDefault.Create(q.Context, t, v, p, profile, s.Context.UserId);
            s.Repository.Add(entry);
        }
        else
        {
            // Un default retirado se lee como ausente: se reactiva como alta (sin token) protegido por el token persistido.
            var expected = entry.IsActive ? q.RowVersion : q.RowVersion is null ? s.Repository.RowVersion(entry) : null;
            if (expected is null || s.Repository.RowVersion(entry) != expected) return LabelSupport.Conflict<LabelDefaultDto>();
            s.Repository.Expect(entry, expected.Value);
            entry.Assign(t, v, p, profile, s.Context.UserId);
        }
        return await s.Save(entry.Id, "Default", "Assign", ct)
            ? Result<LabelDefaultDto>.Success(s.DefaultDto(entry)) : s.SaveFailure<LabelDefaultDto>();
    }
}
/// <summary>Quita la preferencia de un contexto sin borrar la fila: el contexto pasa a «sin configuración predeterminada».</summary>
public sealed class ClearLabelDefaultHandler(LabelSupport s) : IRequestHandler<ClearLabelDefaultCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ClearLabelDefaultCommand q, CancellationToken ct)
    {
        var entry = await s.Repository.Default(s.Context.TenantId, s.Context.CompanyId, q.Context, ct);
        if (entry is null || !entry.IsActive) return LabelSupport.Missing<bool>();
        if (s.Repository.RowVersion(entry) != q.RowVersion) return LabelSupport.Conflict<bool>();
        s.Repository.Expect(entry, q.RowVersion);
        entry.Clear(s.Context.UserId);
        return await s.Save(entry.Id, "Default", "Clear", ct) ? Result<bool>.Success(true) : s.SaveFailure<bool>();
    }
}
