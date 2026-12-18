using ERP.Domain.Common;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Domain.Modules.Labels.Interfaces;

public interface ILabelRepository
{
    Task<LabelTemplate?> Template(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<LabelTemplateVersion?> Version(Guid tenant, Guid company, Guid template, Guid id, CancellationToken ct);
    Task<LabelPaperFormat?> Paper(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<LabelContextDefault?> Default(Guid tenant, Guid company, LabelContext context, CancellationToken ct);
    Task<IReadOnlyList<LabelTemplate>> Templates(Guid tenant, Guid company, int skip, int take, CancellationToken ct);
    Task<IReadOnlyList<LabelTemplateVersion>> Versions(Guid tenant, Guid company, Guid template, CancellationToken ct);
    /// <summary>Administrativo: dimensiones de la versión publicada vigente y del borrador actual de las plantillas dadas, en una sola consulta sin tracking.</summary>
    Task<IReadOnlyList<(Guid TemplateId, bool IsPublished, decimal WidthMm, decimal HeightMm)>> CurrentVersionSizes(Guid tenant, Guid company, IReadOnlyCollection<Guid> templates, CancellationToken ct);
    Task<IReadOnlyList<LabelPaperFormat>> Papers(Guid tenant, Guid company, int skip, int take, CancellationToken ct);
    /// <summary>Operativo: plantillas activas con su versión publicada vigente, sin tracking.</summary>
    Task<IReadOnlyList<(LabelTemplate Template, LabelTemplateVersion Version)>> PublishedTemplates(Guid tenant, Guid company, int skip, int take, CancellationToken ct);
    /// <summary>Operativo: formatos activos, sin tracking.</summary>
    Task<IReadOnlyList<LabelPaperFormat>> ActivePapers(Guid tenant, Guid company, int skip, int take, CancellationToken ct);
    void Add<T>(T entity) where T : AuditableEntity, ICompanyOperationalEntity;
    uint RowVersion<T>(T entity) where T : AuditableEntity;
    void Expect<T>(T entity, uint version) where T : AuditableEntity;
    Task<bool> Save(CancellationToken ct);
}
