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
    Task<IReadOnlyList<LabelPaperFormat>> Papers(Guid tenant, Guid company, int skip, int take, CancellationToken ct);
    void Add<T>(T entity) where T : AuditableEntity, ICompanyOperationalEntity;
    uint RowVersion<T>(T entity) where T : AuditableEntity;
    void Expect<T>(T entity, uint version) where T : AuditableEntity;
    Task<bool> Save(CancellationToken ct);
}
