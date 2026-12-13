using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories;

public class AccessRepository : IAccessRepository
{
    private readonly ErpDbContext _db;

    public AccessRepository(ErpDbContext db)
    {
        _db = db;
    }

    public Task<int> CountActiveCompanyUsersAsync(CancellationToken cancellationToken = default) =>
        _db.IdentityUsers.CountAsync(u => u.IsActive, cancellationToken);

    public Task<IdentityUser?> GetUserByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _db.IdentityUsers.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<IdentityUser>> GetUsersByIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default
    )
    {
        if (userIds.Count == 0)
            return Array.Empty<IdentityUser>();
        return await _db
            .IdentityUsers.Where(u => userIds.Contains(u.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<IdentityUser?> GetUserByEmailAsync(
        string email,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = NormalizeEmail(email);
        return _db.IdentityUsers.FirstOrDefaultAsync(
            u => u.EmailNormalized == normalized && u.Kind == IdentityUserKind.Human,
            cancellationToken
        );
    }

    public Task<bool> AnyUserWithEmailAsync(
        string email,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = NormalizeEmail(email);
        return _db.IdentityUsers.AnyAsync(u => u.EmailNormalized == normalized, cancellationToken);
    }

    public Task<IdentityUser?> GetUserByUsernameAsync(
        string username,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = NormalizeUsername(username);
        return _db.IdentityUsers.FirstOrDefaultAsync(
            u => u.UsernameNormalized == normalized && u.Kind == IdentityUserKind.Human,
            cancellationToken
        );
    }

    public Task<bool> AnyUserWithUsernameAsync(
        string username,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = NormalizeUsername(username);
        return _db.IdentityUsers.AnyAsync(
            u => u.UsernameNormalized == normalized,
            cancellationToken
        );
    }

    public Task<int> CountIdentityUsersAsync(CancellationToken cancellationToken = default) =>
        _db.IdentityUsers.CountAsync(cancellationToken);

    public Task AddUserAsync(IdentityUser user, CancellationToken cancellationToken = default) =>
        _db.IdentityUsers.AddAsync(user, cancellationToken).AsTask();

    /// <summary>ZH-PLATFORM-F5-B1 — una identidad de servicio nunca recibe un rol global.</summary>
    public async Task AddGlobalUserRoleAsync(
        GlobalUserRole role,
        CancellationToken cancellationToken = default
    )
    {
        await EnsureNotServiceIdentityAsync(role.UserId, cancellationToken);
        await _db.GlobalUserRoles.AddAsync(role, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetServiceIdentityUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default
    )
    {
        if (userIds.Count == 0)
            return Array.Empty<Guid>();

        return await _db
            .IdentityUsers.Where(u => u.Kind == IdentityUserKind.Service && userIds.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// ZH-PLATFORM-F5-B1 — las membresías y roles globales de una identidad de servicio solo los crea el
    /// aprovisionamiento protegido de infraestructura, nunca IAM ni el alta de empresas o tenants.
    /// </summary>
    private Task EnsureNotServiceIdentityAsync(Guid userId, CancellationToken cancellationToken) =>
        InteractiveIdentityGuard.EnsureNotServiceAsync(_db, userId, cancellationToken);

    public Task<GlobalUserRole?> GetActiveGlobalUserRoleAsync(
        Guid userId,
        string role,
        CancellationToken cancellationToken = default
    ) =>
        _db.GlobalUserRoles.FirstOrDefaultAsync(
            r => r.UserId == userId && r.Role == role && r.IsActive,
            cancellationToken
        );

    public async Task<IReadOnlyList<Guid>> GetActiveGlobalUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default
    )
    {
        if (userIds.Count == 0)
            return Array.Empty<Guid>();

        return await _db
            .GlobalUserRoles.Where(r => r.IsActive && userIds.Contains(r.UserId))
            .Select(r => r.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasCompanyUserMembershipInTenantAsync(
        Guid identityUserId,
        Guid tenantId,
        CancellationToken cancellationToken = default
    ) =>
        (
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies.AsPlatformQuery() on m.CompanyId equals c.Id
            where m.IdentityUserId == identityUserId && c.TenantId == tenantId
            select m.Id
        ).AnyAsync(cancellationToken);

    public async Task<
        IReadOnlyList<CompanyUserMembership>
    > GetActiveCompanyUserMembershipsForUserSystemAsync(
        Guid identityUserId,
        CancellationToken cancellationToken = default
    ) =>
        await _db
            .CompanyUserMemberships.AsPlatformQuery()
            .Where(m => m.IdentityUserId == identityUserId && m.IsActive)
            .ToListAsync(cancellationToken);

    public Task<CompanyUserMembership?> GetCompanyUserMembershipAsync(
        Guid companyId,
        Guid identityUserId,
        CancellationToken cancellationToken = default
    ) =>
        _db
            .CompanyUserMemberships.AsPlatformQuery()
            .FirstOrDefaultAsync(
                m => m.CompanyId == companyId && m.IdentityUserId == identityUserId,
                cancellationToken
            );

    public Task<CompanyUserMembership?> GetCompanyUserMembershipByIdAsync(
        Guid companyUserMembershipId,
        CancellationToken cancellationToken = default
    ) =>
        _db
            .CompanyUserMemberships.AsPlatformQuery()
            .FirstOrDefaultAsync(m => m.Id == companyUserMembershipId, cancellationToken);

    public async Task AddCompanyUserMembershipAsync(
        CompanyUserMembership membership,
        CancellationToken cancellationToken = default
    )
    {
        await EnsureNotServiceIdentityAsync(membership.IdentityUserId, cancellationToken);
        await _db.CompanyUserMemberships.AddAsync(membership, cancellationToken);
    }

    public async Task<IReadOnlyList<CompanyUserMembership>> GetCompanyUserMembershipsByCompanyAsync(
        Guid companyId,
        bool onlyActive = true,
        CancellationToken cancellationToken = default
    )
    {
        var q = _db.CompanyUserMemberships.AsPlatformQuery().Where(m => m.CompanyId == companyId);
        if (onlyActive)
            q = q.Where(m => m.IsActive);
        return await q.OrderBy(m => m.IdentityUserId).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CompanyUserMembership>> GetCompanyUserMembershipsByTenantAsync(
        Guid tenantId,
        bool onlyActive = true,
        CancellationToken cancellationToken = default
    )
    {
        var q =
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies on m.CompanyId equals c.Id
            where c.TenantId == tenantId
            select m;

        if (onlyActive)
            q = q.Where(m => m.IsActive);

        return await q.OrderBy(m => m.IdentityUserId).ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveCompanyUserMembershipsByCompanyAsync(
        Guid companyId,
        CancellationToken cancellationToken = default
    ) =>
        _db
            .CompanyUserMemberships.AsPlatformQuery()
            .CountAsync(m => m.CompanyId == companyId && m.IsActive, cancellationToken);

    public Task<int> CountActiveCompanyUserMembershipsByTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    ) =>
        (
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies on m.CompanyId equals c.Id
            where c.TenantId == tenantId && m.IsActive
            select m
        ).CountAsync(cancellationToken);

    // SEC-05: AccessProfile es ICompanyOperationalEntity — el filtro global (tenant + empresa
    // activa) aplica además del predicado explícito; sin empresa activa, 0 filas.
    public async Task<IReadOnlyList<AccessProfile>> GetProfilesByCompanyAsync(
        Guid tenantId,
        Guid companyId,
        bool onlyActive = true,
        CancellationToken cancellationToken = default
    )
    {
        var q = _db.AccessProfiles.Where(p => p.TenantId == tenantId && p.CompanyId == companyId);
        if (onlyActive)
            q = q.Where(p => p.IsActive);
        return await q.OrderBy(p => p.Name).ToListAsync(cancellationToken);
    }

    public Task<AccessProfile?> GetProfileByIdAsync(
        Guid tenantId,
        Guid companyId,
        Guid profileId,
        CancellationToken cancellationToken = default
    ) =>
        _db.AccessProfiles.FirstOrDefaultAsync(
            p => p.TenantId == tenantId && p.CompanyId == companyId && p.Id == profileId,
            cancellationToken
        );

    public Task AddProfileAsync(
        AccessProfile profile,
        CancellationToken cancellationToken = default
    ) => _db.AccessProfiles.AddAsync(profile, cancellationToken).AsTask();

    public async Task<IReadOnlyList<AccessProfilePermission>> GetProfilePermissionsAsync(
        Guid tenantId,
        Guid profileId,
        CancellationToken cancellationToken = default
    ) =>
        await _db
            .AccessProfilePermissions.Where(p => p.TenantId == tenantId && p.ProfileId == profileId)
            .OrderBy(p => p.PermissionKey)
            .ToListAsync(cancellationToken);

    // Runtime: la empresa operativa puede venir de la única membership del usuario (sin
    // X-Company-Id), así que el filtro global de empresa no sirve aquí; el bypass se compensa con
    // tenant + empresa + perfil activo explícitos (mismo patrón que las memberships).
    public async Task<
        IReadOnlyList<AccessProfilePermission>
    > GetActiveProfilePermissionsForCompanyAsync(
        Guid tenantId,
        Guid companyId,
        Guid profileId,
        CancellationToken cancellationToken = default
    ) =>
        await (
            from perm in _db.AccessProfilePermissions.AsPlatformQuery()
            join profile in _db.AccessProfiles.AsPlatformQuery() on perm.ProfileId equals profile.Id
            where
                perm.TenantId == tenantId
                && perm.ProfileId == profileId
                && profile.TenantId == tenantId
                && profile.CompanyId == companyId
                && profile.IsActive
            orderby perm.PermissionKey
            select perm
        ).ToListAsync(cancellationToken);

    public Task<AccessProfilePermission?> GetProfilePermissionAsync(
        Guid tenantId,
        Guid profileId,
        string permissionKey,
        CancellationToken cancellationToken = default
    ) =>
        _db.AccessProfilePermissions.FirstOrDefaultAsync(
            p =>
                p.TenantId == tenantId
                && p.ProfileId == profileId
                && p.PermissionKey == permissionKey,
            cancellationToken
        );

    public Task AddProfilePermissionAsync(
        AccessProfilePermission permission,
        CancellationToken cancellationToken = default
    ) => _db.AccessProfilePermissions.AddAsync(permission, cancellationToken).AsTask();

    public async Task<(int TotalUsers, int ActiveUsers)> CountDistinctIdentityUsersForTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    )
    {
        var userIds = await (
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies on m.CompanyId equals c.Id
            where c.TenantId == tenantId
            select m.IdentityUserId
        )
            .Distinct()
            .ToListAsync(cancellationToken);

        if (userIds.Count == 0)
            return (0, 0);

        var users = await _db
            .IdentityUsers.Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.IsActive })
            .ToListAsync(cancellationToken);

        var activeMembershipUserIds = await (
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies on m.CompanyId equals c.Id
            where c.TenantId == tenantId && m.IsActive
            select m.IdentityUserId
        )
            .Distinct()
            .ToListAsync(cancellationToken);

        var activeSet = activeMembershipUserIds.ToHashSet();
        var activeUsers = users.Count(u => u.IsActive && activeSet.Contains(u.Id));
        return (users.Count, activeUsers);
    }

    public async Task<IReadOnlyList<IdentityUser>> GetActiveIdentityUsersForTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    )
    {
        var userIds = await (
            from m in _db.CompanyUserMemberships.AsPlatformQuery()
            join c in _db.Companies on m.CompanyId equals c.Id
            where c.TenantId == tenantId && m.IsActive
            select m.IdentityUserId
        )
            .Distinct()
            .ToListAsync(cancellationToken);

        return await _db
            .IdentityUsers.Where(u => userIds.Contains(u.Id))
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();
}
