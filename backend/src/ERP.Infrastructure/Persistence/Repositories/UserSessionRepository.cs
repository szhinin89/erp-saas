using ERP.Infrastructure.BackgroundProcessing;
using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Enums;
using ERP.Domain.Access.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories;

public sealed class UserSessionRepository : IUserSessionRepository
{
    private readonly ErpDbContext _db;

    public UserSessionRepository(ErpDbContext db)
    {
        _db = db;
    }

    // IgnoreQueryFilters(): esta consulta puede abarcar varias empresas del mismo tenant
    // (un usuario puede tener una sesión Active por empresa) y se invoca durante el propio
    // flujo de login, antes de que exista un ICurrentCompany ambiente confiable — mismo
    // criterio ya usado por AccessRepository para CompanyUserMembership.
    public async Task<IReadOnlyList<UserSession>> GetActiveSessionsAsync(
        Guid identityUserId,
        Guid tenantId,
        CancellationToken cancellationToken = default
    ) =>
        await _db
            .UserSessions.AsPlatformQuery()
            .Where(x =>
                x.TenantId == tenantId
                && x.IdentityUserId == identityUserId
                && x.Status == UserSessionStatus.Active
            )
            .ToListAsync(cancellationToken);

    // IgnoreQueryFilters(): limpieza de sistema cross-tenant (Hangfire, Fase 9) — mismo
    // criterio que GetActiveSessionsAsync arriba, archivo ya en la allowlist del gate.
    public async Task<IReadOnlyList<UserSession>> GetExpiredActiveSessionsAsync(
        DateTime olderThanUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var query = _db.UserSessions.AsPlatformQuery()
            .Where(x => x.Status == UserSessionStatus.Active && x.StartedAt < olderThanUtc);
        JobMetrics.RecordBacklog(await query.LongCountAsync(cancellationToken),
            await query.MinAsync(x => (DateTime?)x.StartedAt, cancellationToken));
        return await query.OrderBy(x => x.StartedAt).ThenBy(x => x.Id).Take(batchSize).ToListAsync(cancellationToken);
    }

    // IAM-V1-F1: tenant + empresa explícitos (la empresa operativa la resuelve el handler) y sin
    // sesiones de cuentas globales — misma consulta, para que la paginación y el total coincidan.
    private IQueryable<UserSession> AdminScopedQuery(Guid tenantId, Guid companyId) =>
        _db.UserSessions.AsPlatformQuery()
            .Where(x => x.TenantId == tenantId && x.CompanyId == companyId)
            .Where(x => !_db.GlobalUserRoles.Any(g => g.IsActive && g.UserId == x.IdentityUserId));

    public async Task<(IReadOnlyList<UserSession> Items, int Total)> GetPagedAsync(
        Guid tenantId,
        Guid? identityUserId,
        Guid companyId,
        UserSessionStatus? status,
        DateTime? fromUtc,
        DateTime? toUtc,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = AdminScopedQuery(tenantId, companyId);

        if (identityUserId is Guid uid)
            query = query.Where(x => x.IdentityUserId == uid);
        if (status is UserSessionStatus st)
            query = query.Where(x => x.Status == st);
        if (fromUtc is DateTime from)
            query = query.Where(x => x.StartedAt >= from);
        // ZH-TEMPORAL-CONTRACT-02: rango instante semiabierto [fromUtc, toUtc).
        if (toUtc is DateTime to)
            query = query.Where(x => x.StartedAt < to);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.StartedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    // Mismo alcance que GetPagedAsync (IAM-V1-F1).
    public async Task<IReadOnlyDictionary<UserSessionStatus, int>> GetStatusCountsAsync(
        Guid tenantId,
        Guid companyId,
        CancellationToken cancellationToken = default
    )
    {
        var query = AdminScopedQuery(tenantId, companyId);

        var counts = await query
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return counts.ToDictionary(x => x.Status, x => x.Count);
    }

    // Sin IgnoreQueryFilters — se apoya deliberadamente en el filtro automático de
    // ICompanyOperationalEntity (tenant + empresa actual). Ver nota en la interfaz.
    public Task<UserSession?> GetByIdAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default
    ) => _db.UserSessions.FirstOrDefaultAsync(x => x.Id == sessionId, cancellationToken);

    // IgnoreQueryFilters(): logout es [AllowAnonymous], sin contexto de empresa confiable —
    // mismo criterio que GetActiveSessionsAsync. Ver nota en la interfaz.
    public Task<UserSession?> GetByRefreshTokenIdAsync(
        Guid refreshTokenId,
        CancellationToken cancellationToken = default
    ) =>
        _db
            .UserSessions.AsPlatformQuery()
            .FirstOrDefaultAsync(x => x.RefreshTokenId == refreshTokenId, cancellationToken);

    // ZH-PLATFORM-F5-B1 — nunca UserSession para una identidad de servicio.
    public async Task AddAsync(UserSession session, CancellationToken cancellationToken = default)
    {
        await InteractiveIdentityGuard.EnsureNotServiceAsync(_db, session.IdentityUserId, cancellationToken);
        await _db.UserSessions.AddAsync(session, cancellationToken);
    }

    // No-op intencional: reatachar/forzar EntityState sobre UserSession está fuera de la
    // lista blanca de ATT-GATE-01. La entidad debe llegar aquí ya tracked (obtenida vía
    // GetActiveSessionsAsync en este mismo DbContext y mutada con sus métodos de dominio);
    // el ChangeTracker persiste el cambio al llamar SaveChangesAsync sin necesidad de Update().
    public Task UpdateAsync(UserSession session, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);
}
