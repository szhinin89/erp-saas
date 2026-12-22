using ERP.Domain.Configuration.Entities;
using ERP.Domain.Configuration.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Configuration;

public sealed class ConfigurationChangeLogQueryRepository : IConfigurationChangeLogQueryRepository
{
    private readonly ErpDbContext _db;

    public ConfigurationChangeLogQueryRepository(ErpDbContext db) => _db = db;

    public async Task<(IReadOnlyList<ConfigurationChangeLog> Items, int TotalCount)> GetAsync(
        ConfigurationChangeLogQuery query,
        CancellationToken cancellationToken = default
    )
    {
        // ERP-CORE-CLOSEOUT-05-FIX03: el bypass del filtro global de EF que existía aquí era
        // innecesario — query.TenantId/CompanyId siempre vienen de ICurrentTenant/ICurrentCompany
        // (ver doc de ConfigurationChangeLogQuery), exactamente lo mismo que ya aplica ese filtro
        // para ConfigurationChangeLog (ITenantScopedEntity + ICompanyScopedEntity). El Where
        // explícito se mantiene por claridad/defensa en profundidad, sin ningún bypass.
        var q = _db.ConfigurationChangeLogs.Where(l =>
            l.TenantId == query.TenantId && l.CompanyId == query.CompanyId
        );

        if (!string.IsNullOrWhiteSpace(query.EntityType))
            q = q.Where(l => l.EntityType == query.EntityType);
        if (query.EntityId is not null)
            q = q.Where(l => l.EntityId == query.EntityId);
        if (!string.IsNullOrWhiteSpace(query.Key))
            q = q.Where(l => l.Key == query.Key);
        if (query.Scope is not null)
            q = q.Where(l => l.Scope == query.Scope);
        if (query.FromUtc is not null)
            q = q.Where(l => l.ChangedAtUtc >= query.FromUtc);
        if (query.ToUtc is not null)
            q = q.Where(l => l.ChangedAtUtc <= query.ToUtc);

        var total = await q.CountAsync(cancellationToken);

        var pageSize = Math.Clamp(query.PageSize, 1, 200);
        var page = Math.Max(query.Page, 1);

        // API-DOC-F-30: aritmética long para que páginas altas no desborden int; fuera del total
        // no se consulta y se conserva TotalCount. offset < total <= int.MaxValue al convertir.
        var offset = (long)(page - 1) * pageSize;
        if (offset >= total)
            return (Array.Empty<ConfigurationChangeLog>(), total);

        var items = await q.OrderByDescending(l => l.ChangedAtUtc)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }
}
