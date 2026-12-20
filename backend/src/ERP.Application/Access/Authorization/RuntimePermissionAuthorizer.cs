using ERP.Application.Access.Caching;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.Exceptions;
using ERP.Domain.Tenants.Interfaces;

namespace ERP.Application.Access.Authorization;

/// <summary>
/// Autorización runtime de un permiso <c>perm:*</c>: contexto de tenant/empresa, techo comercial y RBAC.
/// ZH-PLATFORM-F3: el techo comercial (<see cref="CommercialOperationPolicy.IsPermissionAllowed"/>) se
/// aplica ANTES del bypass Admin, de modo que el administrador del tenant y el operador global también
/// quedan sujetos a él. Un permiso de una capacidad limitada solo pasa el techo si lo usa una de sus
/// acciones de consulta histórica, continuidad o corrección; qué acción concreta se ejecuta lo restringe
/// <c>CommercialEntitlementMiddleware</c>. La excepción comercial nunca concede el permiso: el RBAC (o el
/// bypass Admin) sigue siendo obligatorio. En Standalone el snapshot no tiene restricciones.
/// </summary>
public sealed class RuntimePermissionAuthorizer : IRuntimePermissionAuthorizer
{
    private readonly ICurrentTenant _currentTenant;
    private readonly ITenantRepository _tenantRepository;
    private readonly ICompanyContextProvider _companyContext;
    private readonly IEffectivePermissionKeysProvider _permissionKeys;
    private readonly ICurrentCompany _currentCompany;
    private readonly ICommercialAccessEvaluator _commercial;

    public RuntimePermissionAuthorizer(
        ICurrentTenant currentTenant,
        ITenantRepository TenantRepository,
        ICompanyContextProvider companyContext,
        IEffectivePermissionKeysProvider permissionKeys,
        ICurrentCompany currentCompany,
        ICommercialAccessEvaluator commercial
    )
    {
        _commercial = commercial;
        _currentTenant = currentTenant;
        _tenantRepository = TenantRepository;
        _companyContext = companyContext;
        _permissionKeys = permissionKeys;
        _currentCompany = currentCompany;
    }

    public async Task<bool> IsAuthorizedAsync(
        string permissionKey,
        Guid userId,
        string role,
        CancellationToken cancellationToken = default
    )
    {
        if (!(_currentTenant.TenantId != Guid.Empty))
            return false;

        var tenantId = _currentTenant.TenantId;

        if (await _tenantRepository.GetByIdAsync(tenantId, cancellationToken) is null)
            return false;

        if (userId == Guid.Empty)
            return false;

        var snapshot = await _commercial.GetSnapshotAsync(tenantId, cancellationToken);
        if (!snapshot.IsUnrestricted && !_commercial.Policy.IsPermissionAllowed(permissionKey, snapshot))
            return false;

        // SEC-04: el bypass Admin sale del contexto operativo (rol de la membership en la empresa
        // operativa u operador global autorizado), nunca del rol del JWT — ese rol se emitió para
        // la empresa de apertura de sesión y no autoriza en otra empresa.
        var context = await _companyContext.ResolveOperationalForUserAsync(
            userId,
            cancellationToken
        );

        // SEC-04: un X-Company-Id presente sin membership activa (ni operador) es un rechazo de
        // contexto, no de permiso — mismo contrato que CompanyScopeBehavior (403
        // COMPANY_SCOPE_FORBIDDEN vía ExceptionMiddleware), sin caer en otra empresa del usuario.
        if (context is null && _currentCompany.HasCompanyContext)
            throw CompanyScopeException.AccessDenied();

        if (context is null)
            return false;

        if (context.HasAdminBypass)
            return true;

        if (
            context.CompanyId == Guid.Empty
            || !context.IsActiveMembership
            || context.ProfileId is null
        )
            return false;

        var allowed = await _permissionKeys.GetAllowedKeysAsync(
            tenantId,
            context.CompanyId,
            userId,
            context.ProfileId.Value,
            cancellationToken
        );

        return allowed.Any(k =>
            string.Equals(k, permissionKey, StringComparison.OrdinalIgnoreCase)
        );
    }
}
