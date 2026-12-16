using ERP.Domain.Common;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
using ERP.Domain.Modules.Labels.ValueObjects;
using Microsoft.EntityFrameworkCore;
namespace ERP.Infrastructure.Persistence.Repositories.Labels;

public sealed class LabelRepository(ErpDbContext db) : ILabelRepository
{
    private IQueryable<T> Scoped<T>(Guid tenant, Guid company) where T : AuditableEntity, ICompanyOperationalEntity =>
        db.Set<T>().Where(x => x.TenantId == tenant && x.CompanyId == company);
    public Task<LabelTemplate?> Template(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scoped<LabelTemplate>(tenant, company).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<LabelTemplateVersion?> Version(Guid tenant, Guid company, Guid template, Guid id, CancellationToken ct) =>
        Scoped<LabelTemplateVersion>(tenant, company).SingleOrDefaultAsync(x => x.TemplateId == template && x.Id == id, ct);
    public Task<LabelPaperFormat?> Paper(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scoped<LabelPaperFormat>(tenant, company).SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<LabelContextDefault?> Default(Guid tenant, Guid company, LabelContext context, CancellationToken ct) =>
        Scoped<LabelContextDefault>(tenant, company).SingleOrDefaultAsync(x => x.Context == context, ct);
    public async Task<IReadOnlyList<LabelTemplate>> Templates(Guid tenant, Guid company, int skip, int take, CancellationToken ct) =>
        await Scoped<LabelTemplate>(tenant, company).OrderBy(x => x.NormalizedName).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    public async Task<IReadOnlyList<LabelTemplateVersion>> Versions(Guid tenant, Guid company, Guid template, CancellationToken ct) =>
        await Scoped<LabelTemplateVersion>(tenant, company).Where(x => x.TemplateId == template).OrderByDescending(x => x.VersionNumber).ToListAsync(ct);
    public async Task<IReadOnlyList<LabelPaperFormat>> Papers(Guid tenant, Guid company, int skip, int take, CancellationToken ct) =>
        await Scoped<LabelPaperFormat>(tenant, company).OrderBy(x => x.NormalizedName).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    public void Add<T>(T entity) where T : AuditableEntity, ICompanyOperationalEntity => db.Set<T>().Add(entity);
    public uint RowVersion<T>(T entity) where T : AuditableEntity => db.Entry(entity).Property<uint>("xmin").CurrentValue;
    public void Expect<T>(T entity, uint version) where T : AuditableEntity => db.Entry(entity).Property<uint>("xmin").OriginalValue = version;
    public async Task<bool> Save(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}
