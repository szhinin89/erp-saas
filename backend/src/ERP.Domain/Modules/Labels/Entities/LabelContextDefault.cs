using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Domain.Modules.Labels.Entities;

public sealed class LabelContextDefault : AuditableEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public LabelContext Context { get; private set; }
    public Guid TemplateId { get; private set; }
    public Guid PaperFormatId { get; private set; }
    public string ProfileName { get; private set; } = null!;
    public int Dpi { get; private set; }
    /// <summary>False cuando el contexto quedó sin preferencia: la fila se conserva (sin borrado físico) y se reactiva al reasignar.</summary>
    public bool IsActive { get; private set; }
    private LabelContextDefault() { }
    public static LabelContextDefault Create(LabelContext context, LabelTemplate template,
        LabelTemplateVersion version, LabelPaperFormat paper, LabelPrintProfile profile, Guid actor)
    {
        if (!Enum.IsDefined(context)) throw new DomainRuleViolationException("Contexto no registrado.");
        var entry = new LabelContextDefault { TenantId = template.TenantId, CompanyId = template.CompanyId, Context = context };
        entry.Assign(template, version, paper, profile, actor);
        entry.SetCreated(actor);
        return entry;
    }
    public void Assign(LabelTemplate template, LabelTemplateVersion version, LabelPaperFormat paper,
        LabelPrintProfile profile, Guid actor)
    {
        if (actor == Guid.Empty || template.TenantId != TenantId || template.CompanyId != CompanyId)
            throw new DomainRuleViolationException("Asignación no disponible.");
        EnsureValid(template, version, paper);
        TemplateId = template.Id;
        PaperFormatId = paper.Id;
        ProfileName = profile.Name;
        Dpi = profile.Dpi;
        IsActive = true;
        SetUpdated(actor);
    }
    /// <summary>Quita la preferencia del contexto; conserva las últimas referencias como historial y no afecta plantillas ni formatos.</summary>
    public void Clear(Guid actor)
    {
        if (actor == Guid.Empty) throw new DomainRuleViolationException("Asignación no disponible.");
        if (!IsActive) throw new DomainRuleViolationException("El contexto no tiene una configuración predeterminada.");
        IsActive = false;
        SetUpdated(actor);
    }
    public void ValidateReferences(LabelTemplate template, LabelTemplateVersion version, LabelPaperFormat paper)
    {
        if (template.Id != TemplateId || paper.Id != PaperFormatId || template.TenantId != TenantId || template.CompanyId != CompanyId)
            throw new DomainRuleViolationException("Default inválido: seleccione una configuración válida.");
        EnsureValid(template, version, paper);
    }
    private static void EnsureValid(LabelTemplate template, LabelTemplateVersion version, LabelPaperFormat paper)
    {
        if (!template.CanGenerateWith(version)) throw new DomainRuleViolationException("El default requiere una plantilla activa y publicada vigente.");
        paper.EnsureCompatible(version);
    }
}
