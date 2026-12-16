using ERP.Domain.Common;
using ERP.Domain.Modules.Labels.Services;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;

namespace ERP.Domain.Modules.Labels.Entities;

/// <summary>Identidad y ciclo de vida de una plantilla Product por empresa.</summary>
public sealed class LabelTemplate : AuditableEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public string Name { get; private set; } = null!;
    public string NormalizedName { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
    public Guid? CurrentPublishedVersionId { get; private set; }
    public int? DraftVersionNumber { get; private set; }
    public int LastVersionNumber { get; private set; }
    public const int MaxNameLength = 150;
    public const string DataFamily = "Product";

    private LabelTemplate() { }

    public static (LabelTemplate Template, LabelTemplateVersion Draft) Create(Guid tenantId,
        Guid companyId, string name, LabelTemplateDefinition definition, Guid actor)
    {
        EnsureId(tenantId);
        EnsureId(companyId);
        EnsureId(actor);
        var template = new LabelTemplate { TenantId = tenantId, CompanyId = companyId, Name = CleanName(name) };
        template.NormalizedName = LabelNameNormalizer.NormalizeRequired(template.Name, MaxNameLength);
        template.SetCreated(actor);
        var draft = template.NewDraft(definition, actor);
        return (template, draft);
    }

    public LabelTemplateVersion CreateDraft(LabelTemplateVersion source,
        IReadOnlyCollection<string> allowedFonts, Guid actor)
    {
        EnsureActive();
        EnsureId(actor);
        if (DraftVersionNumber.HasValue)
            throw new DomainRuleViolationException("La plantilla ya tiene un borrador.");
        EnsureOwned(source);
        if (!source.IsPublished || source.Id != CurrentPublishedVersionId)
            throw new DomainRuleViolationException("Debe utilizar la versión publicada vigente.");
        var draft = NewDraft(LabelTemplateDefinition.Parse(source.DefinitionJson, allowedFonts), actor);
        SetUpdated(actor);
        return draft;
    }

    public void UpdateDraft(LabelTemplateVersion draft, LabelTemplateDefinition definition, Guid actor)
    {
        EnsureCurrentDraft(draft, actor);
        draft.Update(definition, actor);
        SetUpdated(actor);
    }

    public void Publish(LabelTemplateVersion draft, IReadOnlyCollection<string> allowedFonts, Guid actor)
    {
        EnsureCurrentDraft(draft, actor);
        draft.Publish(allowedFonts, actor);
        CurrentPublishedVersionId = draft.Id;
        DraftVersionNumber = null;
        SetUpdated(actor);
    }

    public (LabelTemplate Template, LabelTemplateVersion Draft) Duplicate(LabelTemplateVersion source,
        string newName, IReadOnlyCollection<string> allowedFonts, Guid actor)
    {
        EnsureOwned(source);
        return Create(TenantId, CompanyId, newName,
            LabelTemplateDefinition.Parse(source.DefinitionJson, allowedFonts), actor);
    }

    public void Rename(string name, Guid actor)
    {
        EnsureId(actor);
        var clean = CleanName(name);
        var normalized = LabelNameNormalizer.NormalizeRequired(clean, MaxNameLength);
        Name = clean;
        NormalizedName = normalized;
        SetUpdated(actor);
    }

    public void Deactivate(Guid actor)
    {
        EnsureId(actor);
        EnsureActive();
        IsActive = false;
        SetUpdated(actor);
    }

    public void Activate(Guid actor)
    {
        EnsureId(actor);
        if (IsActive)
            throw new DomainRuleViolationException("La plantilla ya está activa.");
        IsActive = true;
        SetUpdated(actor);
    }

    public bool CanGenerateWith(LabelTemplateVersion version) => IsActive && version.IsPublished &&
        version.TenantId == TenantId && version.CompanyId == CompanyId && version.TemplateId == Id &&
        version.Id == CurrentPublishedVersionId;

    private LabelTemplateVersion NewDraft(LabelTemplateDefinition definition, Guid actor)
    {
        var number = checked(LastVersionNumber + 1);
        var draft = LabelTemplateVersion.Create(this, number, definition, actor);
        LastVersionNumber = number;
        DraftVersionNumber = number;
        return draft;
    }

    private void EnsureCurrentDraft(LabelTemplateVersion draft, Guid actor)
    {
        EnsureActive();
        EnsureId(actor);
        EnsureOwned(draft);
        if (draft.IsPublished || draft.VersionNumber != DraftVersionNumber)
            throw new DomainRuleViolationException("La versión no es el borrador vigente.");
    }

    private void EnsureOwned(LabelTemplateVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (version.TenantId != TenantId || version.CompanyId != CompanyId || version.TemplateId != Id)
            throw new DomainRuleViolationException("La versión no pertenece a la plantilla.");
    }

    private void EnsureActive()
    {
        if (!IsActive)
            throw new DomainRuleViolationException("La plantilla está inactiva.");
    }

    private static void EnsureId(Guid id)
    {
        if (id == Guid.Empty)
            throw new DomainRuleViolationException("Identidad requerida para la operación de etiquetas.");
    }

    private static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleViolationException("El nombre de plantilla es obligatorio.");
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > MaxNameLength)
            throw new DomainRuleViolationException("El nombre de plantilla es demasiado largo.");
        return clean;
    }
}
