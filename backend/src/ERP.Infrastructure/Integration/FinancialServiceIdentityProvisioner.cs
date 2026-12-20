using ERP.Domain.Access.Entities;
using ERP.Domain.Kernel.Security;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ERP.Infrastructure.Integration;

public sealed record FinancialServiceIdentityRequest(
    Guid TenantId,
    Guid CompanyId,
    Guid BranchId,
    string Username,
    string FirstName,
    string LastName,
    Guid? ProfileId
);

/// <summary>Resultado del aprovisionamiento: id creado o motivo cerrado de rechazo (sin efectos).</summary>
public sealed record FinancialServiceIdentityResult(Guid? UserId, string? Rejection);

/// <summary>
/// ZH-PLATFORM-F5-B1 — aprovisionamiento explícito y protegido de la identidad operativa de servicio, solo
/// desde infraestructura ERP (comando de despliegue con confirmación; nunca desde una solicitud HTTP ni
/// durante una operación financiera). En una única transacción crea la identidad <c>Service</c> (sin
/// contraseña utilizable ni correo), su membresía <c>User</c> exclusiva en la empresa facturadora (perfil
/// opcional de esa empresa) y su autorización sobre la sucursal configurada. Exige un tenant protegido de
/// ZH y un actor humano, activo y global (AdminGlobalCore) que queda en la auditoría. Las membresías de
/// servicio solo se escriben aquí: el repositorio de acceso las rechaza en cualquier otro flujo.
/// </summary>
public sealed class FinancialServiceIdentityProvisioner
{
    private readonly ErpDbContext _db;
    private readonly IConfiguration _configuration;

    public FinancialServiceIdentityProvisioner(ErpDbContext db, IConfiguration configuration)
    {
        _db = db;
        _configuration = configuration;
    }

    public async Task<FinancialServiceIdentityResult> ProvisionAsync(
        FinancialServiceIdentityRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (await RejectActorAsync(actorUserId, cancellationToken) is { } actorRejection)
            return new(null, actorRejection);
        if (!ProtectedTenantIds().Contains(request.TenantId))
            return new(null, "tenant_not_protected");

        var tenantId = request.TenantId;
        if (!await _db.Tenants.AsPlatformQuery().AnyAsync(t => t.Id == tenantId && t.IsActive, cancellationToken))
            return new(null, "tenant_missing_or_inactive");
        if (!await _db.Companies.AsPlatformQuery().AnyAsync(
                c => c.Id == request.CompanyId && c.TenantId == tenantId && c.IsActive, cancellationToken))
            return new(null, "company_not_in_tenant");
        if (!await _db.Branches.AsPlatformQuery().AnyAsync(
                b => b.Id == request.BranchId && b.TenantId == tenantId && b.CompanyId == request.CompanyId && b.IsActive,
                cancellationToken))
            return new(null, "branch_not_in_company");
        if (request.ProfileId is { } profileId
            && !await _db.AccessProfiles.AsPlatformQuery().AnyAsync(
                p => p.Id == profileId && p.TenantId == tenantId && p.CompanyId == request.CompanyId && p.IsActive,
                cancellationToken))
            return new(null, "profile_not_in_company");

        IdentityUser user;
        try
        {
            user = IdentityUser.CreateService(request.Username, request.FirstName, request.LastName, actorUserId);
        }
        catch (ArgumentException)
        {
            return new(null, "username_format");
        }
        if (await _db.IdentityUsers.AnyAsync(u => u.UsernameNormalized == user.UsernameNormalized, cancellationToken))
            return new(null, "username_taken");

        var membership = CompanyUserMembership.Create(
            request.CompanyId,
            user.Id,
            SecurityRoles.User,
            request.ProfileId,
            actorUserId
        );
        var branch = CompanyUserBranch.Create(tenantId, request.CompanyId, membership.Id, request.BranchId, actorUserId);

        // Escritura directa y atómica: el repositorio de acceso (IAM) nunca acepta membresías de servicio.
        _db.IdentityUsers.Add(user);
        _db.CompanyUserMemberships.Add(membership);
        _db.CompanyUserBranches.Add(branch);
        await _db.SaveChangesAsync(cancellationToken);
        return new(user.Id, null);
    }

    /// <summary>
    /// Revocación: desactiva la identidad de servicio (nuevo sello de seguridad) y sus membresías. No borra
    /// nada; una identidad desactivada no se reactiva (se aprovisiona otra y se actualiza la configuración).
    /// </summary>
    public async Task<FinancialServiceIdentityResult> DeactivateAsync(
        Guid serviceUserId,
        Guid actorUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (await RejectActorAsync(actorUserId, cancellationToken) is { } actorRejection)
            return new(null, actorRejection);

        var user = await _db.IdentityUsers.FirstOrDefaultAsync(u => u.Id == serviceUserId, cancellationToken);
        if (user is null || !user.IsService)
            return new(null, "service_identity_not_found");

        user.Deactivate(actorUserId);
        foreach (var membership in await _db.CompanyUserMemberships.AsPlatformQuery()
                     .Where(m => m.IdentityUserId == user.Id && m.IsActive)
                     .ToListAsync(cancellationToken))
            membership.Deactivate(actorUserId);
        await _db.SaveChangesAsync(cancellationToken);
        return new(user.Id, null);
    }

    /// <summary>El actor es una persona identificable: humana, activa y con rol global activo.</summary>
    private async Task<string?> RejectActorAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty)
            return "actor_required";
        var actor = await _db.IdentityUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == actorUserId, cancellationToken);
        if (actor is null || actor.IsService || !actor.IsActive)
            return "actor_not_allowed";
        return await _db.GlobalUserRoles.AnyAsync(r => r.UserId == actorUserId && r.IsActive, cancellationToken)
            ? null
            : "actor_not_allowed";
    }

    private HashSet<Guid> ProtectedTenantIds() =>
        _configuration
            .GetSection("Integration:ProtectedTenantIds")
            .GetChildren()
            .Select(c => Guid.TryParse(c.Value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
}
