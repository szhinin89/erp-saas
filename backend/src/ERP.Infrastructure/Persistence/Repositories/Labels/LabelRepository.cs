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
    public async Task<IReadOnlyList<(Guid TemplateId, bool IsPublished, decimal WidthMm, decimal HeightMm)>> CurrentVersionSizes(Guid tenant, Guid company, IReadOnlyCollection<Guid> templates, CancellationToken ct) =>
        templates.Count == 0 ? [] :
        (await (from t in Scoped<LabelTemplate>(tenant, company).AsNoTracking()
                join v in Scoped<LabelTemplateVersion>(tenant, company).AsNoTracking() on t.Id equals v.TemplateId
                where templates.Contains(t.Id) &&
                    ((v.IsPublished && (Guid?)v.Id == t.CurrentPublishedVersionId) || (!v.IsPublished && (int?)v.VersionNumber == t.DraftVersionNumber))
                select new { v.TemplateId, v.IsPublished, v.WidthMm, v.HeightMm }).ToListAsync(ct))
            .Select(x => (x.TemplateId, x.IsPublished, x.WidthMm, x.HeightMm)).ToArray();
    public async Task<IReadOnlyList<LabelPaperFormat>> Papers(Guid tenant, Guid company, int skip, int take, CancellationToken ct) =>
        await Scoped<LabelPaperFormat>(tenant, company).OrderBy(x => x.NormalizedName).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    public async Task<IReadOnlyList<(LabelTemplate Template, LabelTemplateVersion Version)>> PublishedTemplates(Guid tenant, Guid company, int skip, int take, CancellationToken ct) =>
        (await (from t in Scoped<LabelTemplate>(tenant, company).AsNoTracking()
                join v in Scoped<LabelTemplateVersion>(tenant, company).AsNoTracking()
                    on new { TemplateId = t.Id, VersionId = t.CurrentPublishedVersionId } equals new { v.TemplateId, VersionId = (Guid?)v.Id }
                where t.IsActive && v.IsPublished
                orderby t.NormalizedName, t.Id
                select new { t, v }).Skip(skip).Take(take).ToListAsync(ct)).Select(x => (x.t, x.v)).ToArray();
    public async Task<IReadOnlyList<LabelPaperFormat>> ActivePapers(Guid tenant, Guid company, int skip, int take, CancellationToken ct) =>
        await Scoped<LabelPaperFormat>(tenant, company).AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.NormalizedName).ThenBy(x => x.Id).Skip(skip).Take(take).ToListAsync(ct);
    public void Add<T>(T entity) where T : AuditableEntity, ICompanyOperationalEntity => db.Set<T>().Add(entity);
    public uint RowVersion<T>(T entity) where T : AuditableEntity => db.Entry(entity).Property<uint>("xmin").CurrentValue;
    public void Expect<T>(T entity, uint version) where T : AuditableEntity => db.Entry(entity).Property<uint>("xmin").OriginalValue = version;
    public async Task<bool> Save(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }
}
