// CA1711: 'AuditedPermission' suffix matches business domain semantics.
#pragma warning disable CA1711
using System.Text.Json.Serialization;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.Access.Interfaces;
using MediatR;

namespace ERP.Application.Access.UseCases.Permissions;

public record GetProfilePermissionAuditQuery(Guid ProfileId)
    : IRequest<Result<ProfilePermissionAuditDto>>,
        IRequiresCompanyContext;

public sealed record ProfilePermissionAuditDto(
    Guid ProfileId,
    string ProfileName,
    IReadOnlyList<AuditedPermission> Permissions
);

public sealed record AuditedPermission(
    string PermissionKey,
    bool IsAllowed,
    PermissionAuditStatus AuditStatus,
    string? Note
);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PermissionAuditStatus
{
    Effective = 0,
    /// <summary>ZH-PLATFORM-F3: asignación conservada que el techo comercial del tenant no admite hoy.</summary>
    CommerciallyRestricted = 1,
    UnknownPrefix = 2,
}

/// <summary>
/// ADMIN READ MODEL — auditoría de permisos asignados a un perfil: efectivo o restringido por el techo
/// comercial del tenant (ZH-PLATFORM-F3; la asignación se conserva y vuelve a ser efectiva al
/// recuperar la capacidad).
/// No usar para autorización runtime; ver <see cref="ERP.Application.Access.Caching.IEffectivePermissionKeysProvider"/>.
/// </summary>
[AdminReadModel("Auditoría de permisos asignados a un perfil (efectivo vs. restringido comercialmente).")]
public sealed class GetProfilePermissionAuditHandler
    : IRequestHandler<GetProfilePermissionAuditQuery, Result<ProfilePermissionAuditDto>>
{
    private readonly IAccessRepository _repo;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _currentCompany;
    private readonly ICommercialAccessEvaluator _commercial;

    public GetProfilePermissionAuditHandler(
        IAccessRepository repo,
        ICurrentTenant currentTenant,
        ICurrentCompany currentCompany,
        ICommercialAccessEvaluator commercial
    )
    {
        _commercial = commercial;
        _repo = repo;
        _currentTenant = currentTenant;
        _currentCompany = currentCompany;
    }

    public async Task<Result<ProfilePermissionAuditDto>> Handle(
        GetProfilePermissionAuditQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = _currentTenant.TenantId;

        var profile = await _repo.GetProfileByIdAsync(
            tenantId,
            _currentCompany.CompanyId,
            request.ProfileId,
            cancellationToken
        );
        if (profile is null)
            return Result<ProfilePermissionAuditDto>.NotFound("Perfil no encontrado.");

        var dbPerms = await _repo.GetProfilePermissionsAsync(
            tenantId,
            request.ProfileId,
            cancellationToken
        );

        var snapshot = await _commercial.GetSnapshotAsync(tenantId, cancellationToken);
        var audited = dbPerms
            .Select(p =>
            {
                var restricted = !snapshot.IsUnrestricted
                    && !_commercial.Policy.IsPermissionAllowed(p.PermissionKey, snapshot);
                return new AuditedPermission(
                    p.PermissionKey,
                    p.IsAllowed,
                    restricted ? PermissionAuditStatus.CommerciallyRestricted : PermissionAuditStatus.Effective,
                    restricted ? "Fuera de los servicios contratados: la asignación se conserva." : null
                );
            })
            .OrderBy(p => p.PermissionKey)
            .ToList();

        return Result<ProfilePermissionAuditDto>.Success(
            new ProfilePermissionAuditDto(profile.Id, profile.Name, audited)
        );
    }
}
