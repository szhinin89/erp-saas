using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Integration.UseCases;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Tenants.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Entitlements;

// ZH-PLATFORM-F4-A — consulta (Platform → ERP) del consumo real de los recursos con límite comercial.
// Solo agregados por recurso: nunca expone empresas, usuarios, sucursales ni bodegas individuales. Mismo
// ámbito de tenant y auditoría de F2: un tenant fuera de ámbito (incluidos los protegidos) responde 404.

public sealed record GetTenantUsageQuery(Guid TenantId) : IRequest<Result<TenantUsageDto>>, IPlatformScopedRequest;

/// <summary>
/// Consumo de un tenant. <see cref="Enforced"/>: el ERP aplica límites a este tenant (ManagedSaaS y no
/// exento). <see cref="AllowsIncrease"/>: el estado comercial efectivo admite incrementos ahora (activo o
/// contingencia); sin proyección, restringido, suspendido o vencido → <c>false</c>.
/// </summary>
public sealed record TenantUsageDto(
    Guid TenantId,
    string DeploymentMode,
    bool CommerciallyExempt,
    bool Enforced,
    bool HasProjection,
    long? Version,
    string EffectiveState,
    bool AllowsIncrease,
    IReadOnlyList<TenantResourceUsageDto> Resources
);

/// <summary>
/// Un recurso: <see cref="Used"/> consumo real; <see cref="Limit"/> límite efectivo (entero o
/// <c>"unlimited"</c>; <c>null</c> solo sin proyección en un tenant controlado); <see cref="Available"/>
/// unidades que pueden agregarse o reactivarse ahora (<c>null</c> = ilimitado; 0 si el estado no admite
/// incrementos o se alcanzó el límite).
/// </summary>
public sealed record TenantResourceUsageDto(string Resource, int Used, CommercialLimitValue? Limit, int? Available);

public sealed class GetTenantUsageHandler : IRequestHandler<GetTenantUsageQuery, Result<TenantUsageDto>>
{
    private readonly IDeploymentModeProvider _mode;
    private readonly ICommercialUsageStore _usage;
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;
    private readonly TimeProvider _clock;

    public GetTenantUsageHandler(
        IDeploymentModeProvider mode,
        ICommercialUsageStore usage,
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    )
    {
        _mode = mode;
        _usage = usage;
        _clock = clock;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
    }

    public async Task<Result<TenantUsageDto>> Handle(GetTenantUsageQuery query, CancellationToken cancellationToken)
    {
        const string operation = IntegrationOperations.UsageRead;
        var tenant = await _access.FindAsync(operation, query.TenantId, cancellationToken);
        if (tenant is null)
            return Result<TenantUsageDto>.NotFound(TenantEntitlementMessages.NotFound);

        var exempt = _mode.ExemptTenantIds.Contains(tenant.Id);
        var enforced = _mode.Mode == DeploymentMode.ManagedSaaS && !exempt;
        var projection = await _usage.GetProjectionAsync(tenant.Id, cancellationToken);
        var usage = await _usage.CountAsync(tenant.Id, cancellationToken);
        var snapshot = enforced
            ? CommercialEntitlementSnapshot.Evaluate(projection, _clock.GetUtcNow().UtcDateTime, _mode.Contingency)
            : CommercialEntitlementSnapshot.Unrestricted;
        var allowsIncrease = snapshot.AllowsNewOperations && (!enforced || projection is not null);

        var resources = CommercialLimits
            .Resources.Select(r => Resource(r, usage.For(r), enforced, projection, allowsIncrease))
            .ToList();

        _audit.Completed(operation, tenant.Id, null);
        return Result<TenantUsageDto>.Success(
            new TenantUsageDto(
                tenant.Id,
                _mode.Mode.ToString(),
                exempt,
                enforced,
                projection is not null,
                projection?.Version,
                CommercialEntitlementSnapshot.StateName(snapshot.State),
                allowsIncrease,
                resources
            )
        );
    }

    private static TenantResourceUsageDto Resource(
        CommercialResource resource,
        int used,
        bool enforced,
        TenantEntitlementProjection? projection,
        bool allowsIncrease
    )
    {
        var name = CommercialLimits.Name(resource);
        if (!enforced)
            return new TenantResourceUsageDto(name, used, CommercialLimitValue.Unlimited, null);
        if (projection is null)
            return new TenantResourceUsageDto(name, used, null, 0);

        var limit = projection.Limits.For(resource);
        int? available = limit is { } max ? Math.Max(0, max - used) : null;
        if (!allowsIncrease)
            available = 0;
        return new TenantResourceUsageDto(name, used, CommercialLimitValue.FromDomain(limit), available);
    }
}
