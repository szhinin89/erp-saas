using System.Text.Json;
using ERP.Application.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;
using MediatR;
namespace ERP.Application.Modules.Labels;

/// <summary>Guardar exige contenido: una plantilla sin elementos no se publica.</summary>
internal static class LabelTemplateSaving
{
    public static LabelTemplateDefinition Publishable(string json, ILabelFontCatalog fonts)
    {
        var definition = LabelTemplateDefinition.Parse(json, fonts.Families);
        if (definition.ElementCount == 0)
            throw new DomainRuleViolationException("Agregue al menos un elemento antes de guardar la plantilla.");
        return definition;
    }
    /// <summary>Igualdad semántica: jsonb no conserva el orden de las propiedades ni los espacios del texto recibido.</summary>
    public static bool Same(string stored, string received)
    {
        using var a = JsonDocument.Parse(stored);
        using var b = JsonDocument.Parse(received);
        return JsonElement.DeepEquals(a.RootElement, b.RootElement);
    }
    public static string CleanName(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public sealed class CreateLabelTemplateHandler(LabelSupport s, ILabelFontCatalog fonts)
    : IRequestHandler<CreateLabelTemplateCommand, Result<LabelTemplateDto>>
{
    public async Task<Result<LabelTemplateDto>> Handle(CreateLabelTemplateCommand q, CancellationToken ct)
    {
        var (template, draft) = LabelTemplate.Create(s.Context.TenantId, s.Context.CompanyId, q.Name,
            LabelTemplateSaving.Publishable(q.DefinitionJson, fonts), s.Context.UserId);
        s.Repository.Add(template);
        s.Repository.Add(draft);
        // Plantilla y versión se referencian mutuamente: se insertan y después se publica, en la misma transacción.
        return await s.SaveStaged(template.Id, "Template", "Create", () => template.Publish(draft, fonts.Families, s.Context.UserId), ct)
            ? Result<LabelTemplateDto>.Success(await s.TemplateDto(template, ct)) : s.SaveFailure<LabelTemplateDto>();
    }
}

public sealed class SaveLabelTemplateHandler(LabelSupport s, ILabelFontCatalog fonts)
    : IRequestHandler<SaveLabelTemplateCommand, Result<LabelTemplateDto>>
{
    public async Task<Result<LabelTemplateDto>> Handle(SaveLabelTemplateCommand q, CancellationToken ct)
    {
        var t = await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, q.Id, ct);
        if (t is null) return LabelSupport.Missing<LabelTemplateDto>();
        if (s.Repository.RowVersion(t) != q.RowVersion) return LabelSupport.Conflict<LabelTemplateDto>();
        s.Repository.Expect(t, q.RowVersion);
        // El borrador previo, si existe, debe ser el que el usuario leyó: se reemplaza, nunca se ignora.
        LabelTemplateVersion? draft = null;
        if (t.DraftVersionNumber is not null)
        {
            if (q.DraftId is not { } draftId) return LabelSupport.Conflict<LabelTemplateDto>();
            draft = await s.Repository.Version(s.Context.TenantId, s.Context.CompanyId, t.Id, draftId, ct);
            if (draft is null || draft.IsPublished || draft.VersionNumber != t.DraftVersionNumber ||
                s.Repository.RowVersion(draft) != q.DraftRowVersion) return LabelSupport.Conflict<LabelTemplateDto>();
            s.Repository.Expect(draft, q.DraftRowVersion!.Value);
        }
        else if (q.DraftId is not null) return LabelSupport.Conflict<LabelTemplateDto>();
        var published = t.CurrentPublishedVersionId is { } publishedId
            ? await s.Repository.Version(s.Context.TenantId, s.Context.CompanyId, t.Id, publishedId, ct) : null;
        var parsed = LabelTemplateDefinition.Parse(q.DefinitionJson, fonts.Families);
        var publish = draft is not null || published is null || !LabelTemplateSaving.Same(published.DefinitionJson, parsed.Json);
        var rename = LabelTemplateSaving.CleanName(q.Name) != t.Name;
        if (!publish && !rename) return Result<LabelTemplateDto>.Success(await s.TemplateDto(t, ct));
        if (rename) t.Rename(q.Name, s.Context.UserId);
        if (publish)
        {
            var definition = LabelTemplateSaving.Publishable(q.DefinitionJson, fonts);
            if (draft is null)
            {
                draft = t.CreateDraft(published!, fonts.Families, s.Context.UserId);
                s.Repository.Add(draft);
            }
            t.UpdateDraft(draft, definition, s.Context.UserId);
            t.Publish(draft, fonts.Families, s.Context.UserId);
        }
        return await s.Save(t.Id, "Template", "Save", ct)
            ? Result<LabelTemplateDto>.Success(await s.TemplateDto(t, ct)) : s.SaveFailure<LabelTemplateDto>();
    }
}

public sealed class ChangeLabelTemplateHandler(LabelSupport s)
    : IRequestHandler<ChangeLabelTemplateCommand, Result<LabelTemplateDto>>
{
    public async Task<Result<LabelTemplateDto>> Handle(ChangeLabelTemplateCommand q, CancellationToken ct)
    {
        var t = await s.Repository.Template(s.Context.TenantId, s.Context.CompanyId, q.Id, ct);
        if (t is null) return LabelSupport.Missing<LabelTemplateDto>();
        if (s.Repository.RowVersion(t) != q.RowVersion) return LabelSupport.Conflict<LabelTemplateDto>();
        s.Repository.Expect(t, q.RowVersion);
        switch (q.Action)
        {
            case LabelTemplateAction.Activate: t.Activate(s.Context.UserId); break;
            case LabelTemplateAction.Deactivate: t.Deactivate(s.Context.UserId); break;
            default: throw new ArgumentOutOfRangeException(nameof(q));
        }
        return await s.Save(t.Id, "Template", q.Action.ToString(), ct)
            ? Result<LabelTemplateDto>.Success(await s.TemplateDto(t, ct)) : s.SaveFailure<LabelTemplateDto>();
    }
}
