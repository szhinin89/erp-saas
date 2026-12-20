using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Infrastructure.Integration;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F4-A — persistencia y bloqueo del control cuantitativo. Todas las lecturas son de
/// PostgreSQL (misma conexión y transacción del <see cref="ErpDbContext"/> con alcance de petición), sin
/// caché ni filtros de contexto: el tenant se filtra de forma explícita en cada consulta. Conteos:
/// <list type="bullet">
/// <item>Empresas: <c>is_active</c> (estado administrativo). La suspensión operativa
/// (<c>OperationalStatus</c>) no libera cupo.</item>
/// <item>Usuarios: identidades DISTINTAS con al menos una membresía activa en alguna empresa del tenant,
/// sin las globales (rol global activo) ni las técnicas (actor de un cliente de integración).</item>
/// <item>Sucursales y bodegas: activas del tenant (todas sus empresas).</item>
/// </list>
/// </summary>
public sealed class CommercialUsageStore : ICommercialUsageStore
{
    private readonly ErpDbContext _db;
    private readonly ICompanyRepository _companies;
    private readonly IntegrationClientRegistry _integrationClients;

    public CommercialUsageStore(
        ErpDbContext db,
        ICompanyRepository companies,
        IntegrationClientRegistry integrationClients
    )
    {
        _db = db;
        _companies = companies;
        _integrationClients = integrationClients;
    }

    // Reutiliza el bloqueo por tenant del aprovisionamiento (pg_advisory_xact_lock, exige transacción).
    public Task AcquireTenantLockAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        _companies.AcquireDefaultProvisioningLockAsync(tenantId, cancellationToken);

    public Task<TenantEntitlementProjection?> GetProjectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    ) =>
        _db.TenantEntitlementProjections.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken);

    public async Task<CommercialUsage> CountAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var companies = await _db
            .Companies.AsPlatformQuery()
            .CountAsync(c => c.TenantId == tenantId && c.IsActive, cancellationToken);
        var users = await CountUsersAsync(tenantId, cancellationToken);
        var branches = await _db
            .Branches.AsPlatformQuery()
            .CountAsync(b => b.TenantId == tenantId && b.IsActive, cancellationToken);
        var warehouses = await _db
            .Warehouses.AsPlatformQuery()
            .CountAsync(w => w.TenantId == tenantId && w.IsActive, cancellationToken);
        return new CommercialUsage(companies, users, branches, warehouses);
    }

    public async Task<bool> WouldConsumeUserSeatAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        if (TechnicalActorIds().Contains(userId))
            return false;
        if (await _db.GlobalUserRoles.AnyAsync(r => r.UserId == userId && r.IsActive, cancellationToken))
            return false;
        return !await ActiveMembershipUserIds(tenantId).AnyAsync(id => id == userId, cancellationToken);
    }

    private async Task<int> CountUsersAsync(Guid tenantId, CancellationToken ct)
    {
        var technical = TechnicalActorIds();
        var globals = _db.GlobalUserRoles.Where(r => r.IsActive).Select(r => r.UserId);
        return await ActiveMembershipUserIds(tenantId)
            .Where(id => !globals.Contains(id) && !technical.Contains(id))
            .Distinct()
            .CountAsync(ct);
    }

    private IQueryable<Guid> ActiveMembershipUserIds(Guid tenantId) =>
        from m in _db.CompanyUserMemberships.AsPlatformQuery()
        join c in _db.Companies.AsPlatformQuery() on m.CompanyId equals c.Id
        where c.TenantId == tenantId && m.IsActive
        select m.IdentityUserId;

    private List<Guid> TechnicalActorIds() =>
        _integrationClients.Current.Clients.Values.Select(c => c.ActorId).Distinct().ToList();
}
