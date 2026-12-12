using ERP.Application.Access.Caching;
using ERP.Application.Access.DTOs;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using MediatR;

namespace ERP.Application.Access.UseCases.Permissions;

public class GetMyPermissionsHandler
    : IRequestHandler<GetMyPermissionsQuery, Result<MyPermissionsDto>>
{
    private static readonly string[] AdminPermissions = ["*"];
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentTenant _currentTenant;
    private readonly IEffectivePermissionKeysProvider _permissionKeys;
    private readonly ICompanyContextProvider _companyContext;
    private readonly ICommercialAccessEvaluator _commercial;

    public GetMyPermissionsHandler(
        ICurrentUser currentUser,
        ICurrentTenant currentTenant,
        IEffectivePermissionKeysProvider permissionKeys,
        ICompanyContextProvider companyContext,
        ICommercialAccessEvaluator commercial
    )
    {
        _commercial = commercial;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
        _permissionKeys = permissionKeys;
        _companyContext = companyContext;
    }

    public Task<Result<MyPermissionsDto>> HandleAsync(
        CancellationToken cancellationToken = default
    ) => Handle(new GetMyPermissionsQuery(), cancellationToken);

    public async Task<Result<MyPermissionsDto>> Handle(
        GetMyPermissionsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!_currentUser.IsAuthenticated || _currentTenant.TenantId == Guid.Empty)
            return Result<MyPermissionsDto>.Failure("No autenticado.");

        // SEC-04: misma regla que RuntimePermissionAuthorizer — "*" solo para Admin de la empresa
        // operativa u operador global, nunca por el rol del JWT.
        var context = await _companyContext.ResolveOperationalForCurrentUserAsync(
            cancellationToken
        );
        if (context?.HasAdminBypass == true)
            return Result<MyPermissionsDto>.Success(new MyPermissionsDto(await CeilingAsync(AdminPermissions, cancellationToken)));

        if (context is null || context.CompanyId == Guid.Empty)
            return Result<MyPermissionsDto>.Success(new MyPermissionsDto([]));

        if (!context.IsActiveMembership || context.ProfileId is null)
            return Result<MyPermissionsDto>.Success(new MyPermissionsDto([]));

        var allowed = await _permissionKeys.GetAllowedKeysAsync(
            _currentTenant.TenantId,
            context.CompanyId,
            _currentUser.UserId,
            context.ProfileId.Value,
            cancellationToken
        );

        return Result<MyPermissionsDto>.Success(new MyPermissionsDto(await CeilingAsync(allowed, cancellationToken)));
    }

    /// <summary>ZH-PLATFORM-F3: techo comercial del tenant (también para el Admin).</summary>
    private async Task<IReadOnlyList<string>> CeilingAsync(IReadOnlyList<string> keys, CancellationToken ct) =>
        CommercialPermissionFilter.Apply(
            keys,
            await _commercial.GetSnapshotAsync(_currentTenant.TenantId, ct),
            _commercial
        );
}
