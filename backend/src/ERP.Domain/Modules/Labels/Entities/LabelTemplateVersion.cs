using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;

namespace ERP.Domain.Modules.Labels.Entities;

/// <summary>Versión de plantilla. Solo LabelTemplate gobierna su ciclo de vida.</summary>
public sealed class LabelTemplateVersion : AuditableEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public Guid TemplateId { get; private set; }
    public int VersionNumber { get; private set; }
    public int SchemaVersion { get; private set; }
    public decimal WidthMm { get; private set; }
    public decimal HeightMm { get; private set; }
    public string DefinitionJson { get; private set; } = null!;
    public bool IsPublished { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public Guid? PublishedBy { get; private set; }

    private LabelTemplateVersion() { }

    internal static LabelTemplateVersion Create(LabelTemplate owner, int number,
        LabelTemplateDefinition definition, Guid actor)
    {
        var version = new LabelTemplateVersion
        {
            TenantId = owner.TenantId,
            CompanyId = owner.CompanyId,
            TemplateId = owner.Id,
            VersionNumber = number,
        };
        version.Apply(definition);
        version.SetCreated(actor);
        return version;
    }

    internal void Update(LabelTemplateDefinition definition, Guid actor)
    {
        EnsureDraft();
        Apply(definition);
        SetUpdated(actor);
    }

    internal void Publish(IReadOnlyCollection<string> allowedFonts, Guid actor)
    {
        EnsureDraft();
        var definition = LabelTemplateDefinition.Parse(DefinitionJson, allowedFonts);
        if (definition.ElementCount == 0)
            throw new DomainRuleViolationException("No se puede publicar una plantilla sin elementos.");
        if (definition.WidthMm != WidthMm || definition.HeightMm != HeightMm ||
            SchemaVersion != LabelTemplateDefinition.SchemaVersion)
            throw new DomainRuleViolationException("La definición persistida no coincide con la versión.");
        IsPublished = true;
        PublishedAt = DateTime.UtcNow;
        PublishedBy = actor;
        SetUpdated(actor);
    }

    private void Apply(LabelTemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SchemaVersion = LabelTemplateDefinition.SchemaVersion;
        WidthMm = definition.WidthMm;
        HeightMm = definition.HeightMm;
        DefinitionJson = definition.Json;
    }

    private void EnsureDraft()
    {
        if (IsPublished)
            throw new DomainRuleViolationException("Una versión publicada no puede modificarse.");
    }
}
