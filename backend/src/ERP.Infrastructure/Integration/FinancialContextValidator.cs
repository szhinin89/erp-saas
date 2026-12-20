using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Entities;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Caja.Enums;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Integration;

/// <summary>Contexto financiero coherente con la persistencia y sus impedimentos operativos actuales.</summary>
internal sealed record FinancialContextSnapshot(
    Tenant Tenant,
    Company Company,
    Branch Branch,
    CashRegister CashRegister,
    EmissionPoint EmissionPoint,
    Establishment Establishment,
    IdentityUser Operator,
    CompanyUserMembership Membership,
    string CashSessionStatus,
    Guid? CashSessionId,
    IReadOnlyList<string> BlockingCodes
);

internal sealed record FinancialContextValidation(FinancialContextSnapshot? Snapshot, string? InvalidReason)
{
    public static FinancialContextValidation Invalid(string reason) => new(null, reason);
}

/// <summary>
/// ZH-PLATFORM-F5-A/F5-B1 — única validación del contexto facturador configurado contra la persistencia,
/// compartida por la consulta del contexto y por el ejecutor financiero. Consultas explícitas por tenant,
/// empresa y sucursal (<c>AsPlatformQuery</c> con todos los predicados), sin tracking y sin contexto
/// ambiente. Distingue:
/// <list type="bullet">
/// <item><b>configuración inválida</b> (<see cref="FinancialContextValidation.InvalidReason"/>): tenant,
/// empresa, sucursal, caja, punto o establecimiento incoherentes; identidad operativa inexistente, humana,
/// global, sin membresía en la empresa facturadora, con membresías en otras empresas o con rol
/// administrativo;</item>
/// <item><b>indisponibilidad operativa</b> (<see cref="FinancialContextSnapshot.BlockingCodes"/>): estados
/// inactivos, identidad operativa o membresía desactivadas, perfil ausente, sucursal no autorizada y sesión
/// de caja incompatible o caja ocupada por otro usuario.</item>
/// </list>
/// Solo lectura: nunca abre ni modifica sesiones de caja ni consume secuenciales.
/// </summary>
internal sealed class FinancialContextValidator
{
    private readonly ErpDbContext _db;

    public FinancialContextValidator(ErpDbContext db) => _db = db;

    public async Task<FinancialContextValidation> ValidateAsync(
        IntegrationFinancialScope scope,
        CancellationToken cancellationToken
    )
    {
        var (tenantId, companyId, branchId) = (scope.TenantId, scope.CompanyId, scope.BranchId);

        var tenant = await _db.Tenants.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
        if (tenant is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.TenantMissing);

        var company = await _db.Companies.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == companyId && c.TenantId == tenantId, cancellationToken);
        if (company is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.CompanyNotInTenant);

        var branch = await _db.Branches.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(
                b => b.Id == branchId && b.TenantId == tenantId && b.CompanyId == companyId,
                cancellationToken
            );
        if (branch is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.BranchNotInCompany);

        var register = await _db.CashRegisters.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.Id == scope.CashRegisterId
                    && r.TenantId == tenantId
                    && r.CompanyId == companyId
                    && r.BranchId == branchId,
                cancellationToken
            );
        if (register is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.CashRegisterNotInBranch);

        // El punto configurado debe ser el asociado VIGENTE de la caja (nunca otro punto ni otra secuencia).
        if (register.EmissionPointId != scope.EmissionPointId)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.EmissionPointNotAssociated);

        var point = await _db.EmissionPoints.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == scope.EmissionPointId && p.TenantId == tenantId && p.CompanyId == companyId,
                cancellationToken
            );
        if (point is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.EmissionPointNotInCompany);

        var establishment = await _db.Establishments.AsPlatformQuery().AsNoTracking()
            .FirstOrDefaultAsync(
                e => e.Id == point.EstablishmentId
                    && e.TenantId == tenantId
                    && e.CompanyId == companyId
                    && e.BranchId == branchId,
                cancellationToken
            );
        if (establishment is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.EstablishmentNotInBranch);

        // ── Identidad operativa de servicio (F5-B1) ──────────────────────────────────────────────
        var operatorUser = await _db.IdentityUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == scope.OperatorUserId, cancellationToken);
        if (operatorUser is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorMissing);
        if (!operatorUser.IsService)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorNotService);
        if (await _db.GlobalUserRoles.AnyAsync(r => r.UserId == operatorUser.Id && r.IsActive, cancellationToken))
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorGlobal);

        // Exclusiva: ninguna membresía (activa o no) fuera de la empresa facturadora.
        var memberships = await _db.CompanyUserMemberships.AsPlatformQuery().AsNoTracking()
            .Where(m => m.IdentityUserId == operatorUser.Id)
            .ToListAsync(cancellationToken);
        if (memberships.Any(m => m.CompanyId != companyId))
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorMembershipNotExclusive);
        var membership = memberships.FirstOrDefault(m => m.CompanyId == companyId);
        if (membership is null)
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorMembershipMissing);
        // Solo el rol ordinario User: nunca Admin ni ningún rol con bypass de permisos.
        if (!string.Equals(membership.Role, SecurityRoles.User, StringComparison.Ordinal))
            return FinancialContextValidation.Invalid(FinancialContextInvalidReasons.OperatorAdministrativeRole);

        var blocking = new List<string>();
        if (!tenant.IsActive)
            blocking.Add(FinancialContextCodes.TenantInactive);
        if (!company.IsActive)
            blocking.Add(FinancialContextCodes.CompanyInactive);
        if (company.OperationalStatus != CompanyOperationalStatus.Operational)
            blocking.Add(FinancialContextCodes.CompanyNotOperational);
        if (!branch.IsActive)
            blocking.Add(FinancialContextCodes.BranchInactive);
        if (!register.IsActive)
            blocking.Add(FinancialContextCodes.CashRegisterInactive);
        if (!establishment.IsActive)
            blocking.Add(FinancialContextCodes.EstablishmentInactive);
        if (!point.IsActive)
            blocking.Add(FinancialContextCodes.EmissionPointInactive);
        if (!operatorUser.IsActive)
            blocking.Add(FinancialContextCodes.OperatorInactive);
        if (!membership.IsActive)
            blocking.Add(FinancialContextCodes.OperatorMembershipInactive);
        // F5B1-02 — el perfil de la membresía existe, está activo y es del tenant y la empresa configurados
        // (consulta acotada por los tres predicados). El permiso efectivo lo sigue evaluando el ejecutor.
        if (membership.ProfileId is not { } profileId)
            blocking.Add(FinancialContextCodes.OperatorProfileMissing);
        else
        {
            var profile = await _db.AccessProfiles.AsPlatformQuery().AsNoTracking()
                .Where(p => p.Id == profileId && p.TenantId == tenantId && p.CompanyId == companyId)
                .Select(p => new { p.IsActive })
                .FirstOrDefaultAsync(cancellationToken);
            if (profile is null)
                blocking.Add(FinancialContextCodes.OperatorProfileInvalid);
            else if (!profile.IsActive)
                blocking.Add(FinancialContextCodes.OperatorProfileInactive);
        }
        if (!await _db.CompanyUserBranches.AsPlatformQuery().AnyAsync(
                b => b.CompanyUserMembershipId == membership.Id
                    && b.CompanyId == companyId
                    && b.BranchId == branchId
                    && b.IsActive,
                cancellationToken))
            blocking.Add(FinancialContextCodes.OperatorBranchNotAuthorized);

        var (sessionStatus, sessionId) = await InspectCashSessionAsync(scope, cancellationToken);
        if (sessionStatus == FinancialCashSessionStatus.OpenIncompatible)
            blocking.Add(FinancialContextCodes.CashSessionIncompatible);
        if (sessionStatus == FinancialCashSessionStatus.RegisterInUse)
            blocking.Add(FinancialContextCodes.CashRegisterInUse);

        return new FinancialContextValidation(
            new FinancialContextSnapshot(
                tenant,
                company,
                branch,
                register,
                point,
                establishment,
                operatorUser,
                membership,
                sessionStatus,
                sessionId,
                blocking
            ),
            null
        );
    }

    /// <summary>
    /// Sesión dedicada: solo cuenta una sesión abierta de la identidad operativa en la caja, sucursal y punto
    /// configurados. Una sesión abierta de otro usuario en esa caja nunca se usa ni se apropia.
    /// </summary>
    private async Task<(string Status, Guid? SessionId)> InspectCashSessionAsync(
        IntegrationFinancialScope scope,
        CancellationToken cancellationToken
    )
    {
        var open = await _db.CashSessions.AsPlatformQuery().AsNoTracking()
            .Where(s => s.TenantId == scope.TenantId
                && s.Status == CashSessionStatus.Open
                && (s.UserId == scope.OperatorUserId || s.CashRegisterId == scope.CashRegisterId))
            .Select(s => new { s.Id, s.UserId, s.CompanyId, s.BranchId, s.CashRegisterId, s.EmissionPointId })
            .ToListAsync(cancellationToken);

        var own = open.FirstOrDefault(s => s.UserId == scope.OperatorUserId);
        if (own is not null)
            return own.CompanyId == scope.CompanyId
                && own.BranchId == scope.BranchId
                && own.CashRegisterId == scope.CashRegisterId
                && own.EmissionPointId == scope.EmissionPointId
                ? (FinancialCashSessionStatus.OpenCompatible, own.Id)
                : (FinancialCashSessionStatus.OpenIncompatible, null);

        return open.Any(s => s.CashRegisterId == scope.CashRegisterId)
            ? (FinancialCashSessionStatus.RegisterInUse, null)
            : (FinancialCashSessionStatus.None, null);
    }
}
