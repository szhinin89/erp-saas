using ERP.Application.Access.Caching;
using ERP.Application.Access.UseCases.Profiles;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Navigation;
using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Kernel;
using MediatR;

namespace ERP.Application.Access.UseCases.Permissions;

/// <summary>
/// SECURITY-PERMISSION-SCOPE-01: rechaza permisos inexistentes (no declarados en
/// <see cref="KernelRegistry.Permissions"/>) y permisos no asignables (declarados pero fuera de
/// <see cref="KernelRegistry.AssignablePermissionKeys"/>) en pasos separados, y aplica una regla
/// anti-escalamiento — un asignador sin bypass Admin en su empresa operativa
/// (<see cref="OperationalCompanyContext.HasAdminBypass"/>, SEC-04) nunca puede otorgar
/// (<c>IsAllowed = true</c>) un permiso que él mismo no tiene efectivo en su contexto operativo
/// actual (<see cref="ICompanyContextProvider"/> + <see cref="IEffectivePermissionKeysProvider"/>).
/// Revocar (<c>IsAllowed = false</c>) no escala privilegios y no pasa por este chequeo.
/// SEC-05: el perfil se resuelve en el tenant y la empresa activa (<see cref="ICurrentCompany"/>,
/// validada por CompanyScopeBehavior); un perfil de otra empresa no existe para este handler y el
/// cambio solo afecta a las memberships de esta empresa.
/// ZH-PLATFORM-F3 — techo comercial (ManagedSaaS): una concesión NUEVA (permiso no concedido hoy en el
/// perfil) de un permiso que el techo del tenant no admite no se guarda y se informa en
/// <see cref="PermissionUpsertResultDto.Rejected"/> con <see cref="RejectionCodes.CommercialCapabilityUnavailable"/>
/// (también para el Admin); el resto del cambio se guarda. Las asignaciones ya existentes se conservan
/// (reenviarlas sin cambio no es una concesión nueva) y revocar siempre está permitido. Recuperar la
/// capacidad no concede nada: solo vuelven a ser utilizables las asignaciones conservadas.
/// </summary>
public class UpsertProfilePermissionsHandler
    : IRequestHandler<UpsertProfilePermissionsCommand, Result<PermissionUpsertResultDto>>
{
    private readonly IAccessRepository _repo;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _currentCompany;
    private readonly ICurrentUser _currentUser;
    private readonly IPermissionsCacheInvalidator _permissionsCache;
    private readonly INavigationBuilder _navigationBuilder;
    private readonly ICompanyContextProvider _companyContext;
    private readonly IEffectivePermissionKeysProvider _effectivePermissionKeys;
    private readonly ICommercialAccessEvaluator _commercial;

    public UpsertProfilePermissionsHandler(
        IAccessRepository repo,
        ICurrentTenant currentTenant,
        ICurrentCompany currentCompany,
        ICurrentUser currentUser,
        IPermissionsCacheInvalidator permissionsCache,
        INavigationBuilder navigationBuilder,
        ICompanyContextProvider companyContext,
        IEffectivePermissionKeysProvider effectivePermissionKeys,
        ICommercialAccessEvaluator commercial
    )
    {
        _commercial = commercial;
        _repo = repo;
        _currentTenant = currentTenant;
        _currentCompany = currentCompany;
        _currentUser = currentUser;
        _permissionsCache = permissionsCache;
        _navigationBuilder = navigationBuilder;
        _companyContext = companyContext;
        _effectivePermissionKeys = effectivePermissionKeys;
    }

    public Task<Result<PermissionUpsertResultDto>> HandleAsync(
        UpsertProfilePermissionsCommand command,
        CancellationToken cancellationToken = default
    ) => Handle(command, cancellationToken);

    public async Task<Result<PermissionUpsertResultDto>> Handle(
        UpsertProfilePermissionsCommand command,
        CancellationToken cancellationToken
    )
    {
        if (!(_currentTenant.TenantId != Guid.Empty) || !_currentUser.IsAuthenticated)
            return Result<PermissionUpsertResultDto>.Failure("No autenticado.");

        if (command.Items is null || command.Items.Count == 0)
            return Result<PermissionUpsertResultDto>.Failure("Debe enviar al menos 1 permiso.");

        // ADMIN-PERMISSIONS-SSOT-KERNEL-02 / SECURITY-PERMISSION-SCOPE-01: rechazo atómico — si
        // algún permiso no existe o no es asignable, no se guarda nada (nunca un guardado parcial
        // de los válidos). ValidationError mapea a 422 vía ApiResultExtensions.MapFailure.
        var requestedKeys = command
            .Items.Select(i => i.PermissionKey?.Trim() ?? string.Empty)
            .Where(k => k.Length > 0)
            .Distinct()
            .ToList();

        var nonExistentKeys = requestedKeys
            .Where(k => !KernelRegistry.Permissions.Contains(k, StringComparer.Ordinal))
            .ToList();
        if (nonExistentKeys.Count > 0)
            return Result<PermissionUpsertResultDto>.Failure(
                $"Permiso(s) inexistente(s): {string.Join(", ", nonExistentKeys)}.",
                ApiResponseCodes.Common.ValidationError
            );

        var nonAssignableKeys = requestedKeys
            .Where(k => !KernelRegistry.AssignablePermissionKeys.Contains(k))
            .ToList();
        if (nonAssignableKeys.Count > 0)
            return Result<PermissionUpsertResultDto>.Failure(
                $"Permiso(s) no asignable(s): {string.Join(", ", nonAssignableKeys)}.",
                ApiResponseCodes.Common.ValidationError
            );

        // SECURITY-PERMISSION-SCOPE-01: anti-escalamiento — un asignador sin bypass Admin no puede
        // otorgar un permiso que él mismo no tiene efectivo en su contexto operativo actual.
        // SEC-04: el bypass es el mismo de RuntimePermissionAuthorizer (Admin de la empresa
        // operativa u operador global), nunca el rol del JWT. Revocar (IsAllowed = false) nunca
        // escala privilegios, así que no pasa por este chequeo.
        var grantingKeys = command
            .Items.Where(i => i.IsAllowed && !string.IsNullOrWhiteSpace(i.PermissionKey))
            .Select(i => i.PermissionKey.Trim())
            .Distinct()
            .ToList();

        if (grantingKeys.Count > 0)
        {
            var assignerContext = await _companyContext.ResolveOperationalForCurrentUserAsync(
                cancellationToken
            );
            // SEC-05: el alcance del asignador se evalúa en la misma empresa del perfil.
            if (assignerContext is null || assignerContext.CompanyId != _currentCompany.CompanyId)
                return Result<PermissionUpsertResultDto>.Failure(
                    "No se pudo resolver el contexto operativo del usuario que asigna.",
                    ApiResponseCodes.Common.Forbidden
                );

            if (!assignerContext.HasAdminBypass)
            {
                if (!assignerContext.IsActiveMembership || assignerContext.ProfileId is null)
                    return Result<PermissionUpsertResultDto>.Failure(
                        "No se pudo resolver el contexto operativo del usuario que asigna.",
                        ApiResponseCodes.Common.Forbidden
                    );

                var assignerAllowedKeys = await _effectivePermissionKeys.GetAllowedKeysAsync(
                    _currentTenant.TenantId,
                    assignerContext.CompanyId,
                    _currentUser.UserId,
                    assignerContext.ProfileId.Value,
                    cancellationToken
                );
                var assignerAllowedSet = new HashSet<string>(
                    assignerAllowedKeys,
                    StringComparer.OrdinalIgnoreCase
                );

                var outOfScopeKeys = grantingKeys
                    .Where(k => !assignerAllowedSet.Contains(k))
                    .ToList();
                if (outOfScopeKeys.Count > 0)
                    return Result<PermissionUpsertResultDto>.Failure(
                        $"No puede asignar permiso(s) fuera de su propio alcance: {string.Join(", ", outOfScopeKeys)}.",
                        ApiResponseCodes.Common.Forbidden
                    );
            }
        }

        var profile = await _repo.GetProfileByIdAsync(
            _currentTenant.TenantId,
            _currentCompany.CompanyId,
            command.ProfileId,
            cancellationToken
        );
        if (profile is null)
            return Result<PermissionUpsertResultDto>.Failure("Perfil no existe.");

        var blockedKeys = await CommerciallyBlockedGrantsAsync(command.ProfileId, grantingKeys, cancellationToken);

        // SEC-06: la persistencia corre dentro del protocolo de invalidación fail-closed de la
        // empresa del perfil.
        return await _permissionsCache.RunAsync(
            PermissionsCacheScope.Company(profile.CompanyId),
            ct => PersistAsync(command, profile.CompanyId, blockedKeys, ct),
            cancellationToken
        );
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — concesiones nuevas que el techo comercial no admite. Una clave ya concedida en el
    /// perfil no es una concesión nueva (la asignación se conserva aunque hoy no sea utilizable).
    /// </summary>
    private async Task<IReadOnlyList<string>> CommerciallyBlockedGrantsAsync(
        Guid profileId,
        IReadOnlyList<string> grantingKeys,
        CancellationToken cancellationToken
    )
    {
        if (grantingKeys.Count == 0)
            return [];
        var snapshot = await _commercial.GetSnapshotAsync(_currentTenant.TenantId, cancellationToken);
        if (snapshot.IsUnrestricted)
            return [];

        var blocked = new List<string>();
        foreach (var key in grantingKeys.Where(k => !_commercial.Policy.IsPermissionAssignable(k, snapshot)))
        {
            var existing = await _repo.GetProfilePermissionAsync(
                _currentTenant.TenantId,
                profileId,
                key,
                cancellationToken
            );
            if (existing?.IsAllowed != true)
                blocked.Add(key);
        }
        return blocked;
    }

    private async Task<Result<PermissionUpsertResultDto>> PersistAsync(
        UpsertProfilePermissionsCommand command,
        Guid companyId,
        IReadOnlyList<string> commerciallyBlocked,
        CancellationToken cancellationToken
    )
    {
        var tenantId = _currentTenant.TenantId;
        var actorId = _currentUser.UserId;
        var saved = new List<string>();
        var rejected = new List<RejectedPermission>();

        foreach (var item in command.Items.Where(i => !string.IsNullOrWhiteSpace(i.PermissionKey)))
        {
            var key = item.PermissionKey.Trim();
            if (item.IsAllowed && commerciallyBlocked.Contains(key, StringComparer.Ordinal))
            {
                rejected.Add(
                    new RejectedPermission(
                        key,
                        "Fuera de los servicios contratados.",
                        RejectionCodes.CommercialCapabilityUnavailable
                    )
                );
                continue;
            }

            var existing = await _repo.GetProfilePermissionAsync(
                tenantId,
                command.ProfileId,
                key,
                cancellationToken
            );

            if (existing is null)
            {
                var created = AccessProfilePermission.Create(
                    tenantId: tenantId,
                    profileId: command.ProfileId,
                    permissionKey: key,
                    isAllowed: item.IsAllowed,
                    createdBy: actorId
                );
                await _repo.AddProfilePermissionAsync(created, cancellationToken);
            }
            else
            {
                existing.SetAllowed(item.IsAllowed, actorId);
            }

            saved.Add(key);
        }

        await _repo.SaveChangesAsync(cancellationToken);

        await ProfileCacheInvalidation.InvalidateNavigationAsync(
            _repo,
            _navigationBuilder,
            tenantId,
            companyId,
            command.ProfileId,
            cancellationToken
        );

        return Result<PermissionUpsertResultDto>.Success(
            new PermissionUpsertResultDto(saved, rejected)
        );
    }
}
