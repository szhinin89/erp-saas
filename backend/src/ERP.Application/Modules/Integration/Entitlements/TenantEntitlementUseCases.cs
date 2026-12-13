using System.Globalization;
using ERP.Application.Access.Caching;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Integration.UseCases;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel;
using ERP.Domain.Tenants.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Entitlements;

// ZH-PLATFORM-F3 — publicación (Platform → ERP) y consulta de la proyección local de derechos
// comerciales. Reutiliza la identidad técnica, el scope, el ámbito de tenant y la auditoría de F2: un
// tenant fuera de ámbito (incluidos los protegidos de ZH) responde como inexistente (404).

public sealed record PublishTenantEntitlementsCommand(
    Guid TenantId,
    TenantEntitlementsPublishRequest Request,
    string? CorrelationId
) : IRequest<Result<TenantEntitlementsPublishResultDto>>, IPlatformScopedRequest;

public sealed record GetTenantEntitlementsQuery(Guid TenantId)
    : IRequest<Result<TenantEntitlementsStatusDto>>,
        IPlatformScopedRequest;

internal static class TenantEntitlementMessages
{
    public const string NotFound = "Tenant no encontrado.";
    public const string NotApplicable = "La instalación Standalone no admite proyecciones comerciales.";
}

public sealed class PublishTenantEntitlementsHandler
    : IRequestHandler<PublishTenantEntitlementsCommand, Result<TenantEntitlementsPublishResultDto>>
{
    private readonly IDeploymentModeProvider _mode;
    private readonly ITenantEntitlementProjectionStore _store;
    private readonly IPermissionsCacheInvalidator _invalidator;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;
    private readonly TimeProvider _clock;
    private readonly CommercialOperationPolicyProvider _policy;
    private readonly ILogger _logger;

    public PublishTenantEntitlementsHandler(
        IDeploymentModeProvider mode,
        ITenantEntitlementProjectionStore store,
        IPermissionsCacheInvalidator invalidator,
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        CommercialOperationPolicyProvider policy,
        ILoggerFactory loggerFactory
    )
    {
        _mode = mode;
        _store = store;
        _policy = policy;
        _invalidator = invalidator;
        _caller = caller;
        _clock = clock;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task<Result<TenantEntitlementsPublishResultDto>> Handle(
        PublishTenantEntitlementsCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.EntitlementsPublish;
        if (_mode.Mode != DeploymentMode.ManagedSaaS)
        {
            _audit.Rejected(operation, command.TenantId, null, EntitlementRejectReasons.NotApplicable);
            return Result<TenantEntitlementsPublishResultDto>.Failure(
                TenantEntitlementMessages.NotApplicable,
                ApiResponseCodes.Entitlements.NotApplicable
            );
        }

        var tenant = await _access.FindAsync(operation, command.TenantId, cancellationToken);
        if (tenant is null)
            return Result<TenantEntitlementsPublishResultDto>.NotFound(TenantEntitlementMessages.NotFound);

        var now = _clock.GetUtcNow().UtcDateTime;
        var errors = TenantEntitlementProjectionFactory.Validate(command.Request, KernelRegistry.Capabilities, now);
        if (errors.Count > 0)
        {
            _audit.Rejected(operation, tenant.Id, null, string.Join(";", errors));
            return Result<TenantEntitlementsPublishResultDto>.Failure(
                string.Join("; ", errors),
                ApiResponseCodes.Entitlements.Invalid
            );
        }

        var candidate = TenantEntitlementProjectionFactory.Build(
            tenant.Id,
            command.Request,
            now,
            _caller.ClientId,
            _caller.ActorId,
            command.CorrelationId
        );

        // SEC-06: Begin antes de persistir (si no puede garantizarse la invalidación no se aplica nada) y
        // Complete después; si la confirmación falla la marca persiste y los lectores usan la base de datos.
        EntitlementPublishOutcome? outcome = null;
        var result = await _invalidator.RunAsync(
            PermissionsCacheScope.Entitlements(tenant.Id),
            async ct =>
            {
                outcome = await _store.PublishAsync(candidate, ct);
                return Result<EntitlementPublishOutcome>.Success(outcome);
            },
            cancellationToken
        );

        if (outcome is null)
            return Result<TenantEntitlementsPublishResultDto>.Failure(result.Error!, result.Code);

        return Respond(outcome, candidate, result, now);
    }

    private Result<TenantEntitlementsPublishResultDto> Respond(
        EntitlementPublishOutcome outcome,
        TenantEntitlementProjection candidate,
        Result<EntitlementPublishOutcome> invalidation,
        DateTime now
    )
    {
        const string operation = IntegrationOperations.EntitlementsPublish;
        if (outcome.Kind == EntitlementPublishOutcomeKind.LimitBelowUsage)
        {
            // F4-A (D12): reducir por debajo del consumo exige regularizar antes; no se aplicó nada.
            var reasons = (outcome.Violations ?? [])
                .Select(v => $"{EntitlementRejectReasons.LimitBelowUsage}:{CommercialLimits.Name(v.Resource)}")
                .ToList();
            _audit.Rejected(operation, candidate.TenantId, null, string.Join(";", reasons));
            return Result<TenantEntitlementsPublishResultDto>.Failure(
                string.Join("; ", reasons),
                ApiResponseCodes.Entitlements.Invalid
            );
        }

        var current = outcome.Current
            ?? throw new InvalidOperationException("El almacén no devolvió la proyección vigente.");
        switch (outcome.Kind)
        {
            case EntitlementPublishOutcomeKind.Stale:
                _audit.Rejected(operation, candidate.TenantId, null, EntitlementRejectReasons.Stale);
                return Result<TenantEntitlementsPublishResultDto>.Failure(
                    $"currentVersion={current.Version.ToString(CultureInfo.InvariantCulture)}",
                    ApiResponseCodes.Entitlements.VersionStale
                );
            case EntitlementPublishOutcomeKind.Conflict:
                _audit.Rejected(operation, candidate.TenantId, null, EntitlementRejectReasons.Conflict);
                return Result<TenantEntitlementsPublishResultDto>.Failure(
                    $"currentVersion={current.Version.ToString(CultureInfo.InvariantCulture)}",
                    ApiResponseCodes.Entitlements.VersionConflict
                );
        }

        var applied = outcome.Kind == EntitlementPublishOutcomeKind.Applied;
        IntegrationAuditLog.EntitlementsPublished(
            _logger,
            _caller.ClientId,
            _caller.ActorId,
            candidate.TenantId,
            current.Version,
            applied ? "applied" : "duplicate",
            TenantEntitlementProjectionFactory.StatusName(current.CommercialStatus),
            outcome.EntitlementsChanged,
            current.ContentHash,
            now
        );

        // Persistido pero sin confirmación de la invalidación: se informa (503) sin ocultar que se aplicó.
        if (!invalidation.IsSuccess)
            return Result<TenantEntitlementsPublishResultDto>.Failure(invalidation.Error!, invalidation.Code);

        return Result<TenantEntitlementsPublishResultDto>.Success(
            new TenantEntitlementsPublishResultDto(
                applied ? "applied" : "duplicate",
                current.Version,
                current.ContentHash,
                TenantEntitlementStatusMapper.ToDto(candidate.TenantId, current, _mode, _policy.CatalogFingerprint, now)
            )
        );
    }
}

public sealed class GetTenantEntitlementsHandler
    : IRequestHandler<GetTenantEntitlementsQuery, Result<TenantEntitlementsStatusDto>>
{
    private readonly IDeploymentModeProvider _mode;
    private readonly ITenantEntitlementProjectionStore _store;
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;
    private readonly TimeProvider _clock;
    private readonly CommercialOperationPolicyProvider _policy;

    public GetTenantEntitlementsHandler(
        IDeploymentModeProvider mode,
        ITenantEntitlementProjectionStore store,
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        CommercialOperationPolicyProvider policy,
        ILoggerFactory loggerFactory
    )
    {
        _mode = mode;
        _policy = policy;
        _store = store;
        _clock = clock;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
    }

    public async Task<Result<TenantEntitlementsStatusDto>> Handle(
        GetTenantEntitlementsQuery query,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.EntitlementsRead;
        var tenant = await _access.FindAsync(operation, query.TenantId, cancellationToken);
        if (tenant is null)
            return Result<TenantEntitlementsStatusDto>.NotFound(TenantEntitlementMessages.NotFound);

        var projection = await _store.GetAsync(tenant.Id, cancellationToken);
        _audit.Completed(operation, tenant.Id, null);
        return Result<TenantEntitlementsStatusDto>.Success(
            TenantEntitlementStatusMapper.ToDto(
                tenant.Id,
                projection,
                _mode,
                _policy.CatalogFingerprint,
                _clock.GetUtcNow().UtcDateTime
            )
        );
    }
}

internal static class TenantEntitlementStatusMapper
{
    public static TenantEntitlementsStatusDto ToDto(
        Guid tenantId,
        TenantEntitlementProjection? projection,
        IDeploymentModeProvider mode,
        string catalogFingerprint,
        DateTime nowUtc
    )
    {
        var exempt = mode.ExemptTenantIds.Contains(tenantId);
        var snapshot = mode.Mode != DeploymentMode.ManagedSaaS || exempt
            ? CommercialEntitlementSnapshot.Unrestricted
            : CommercialEntitlementSnapshot.Evaluate(projection, nowUtc, mode.Contingency);

        return new TenantEntitlementsStatusDto(
            tenantId,
            mode.Mode.ToString(),
            exempt,
            projection is not null,
            projection?.Version,
            projection is null ? null : TenantEntitlementProjectionFactory.StatusName(projection.CommercialStatus),
            projection?.Capabilities ?? [],
            projection?.HistoricalCapabilities ?? [],
            projection is null ? null : TenantEntitlementLimitsDto.From(projection.Limits),
            projection?.IssuedAtUtc,
            projection?.ExpiresAtUtc,
            projection is null ? null : projection.ExpiresAtUtc + mode.Contingency,
            projection?.ReceivedAtUtc,
            StateName(snapshot.State),
            projection?.ContentHash,
            projection?.CatalogContractVersion,
            projection?.CatalogFingerprint,
            projection is null ? null : string.Equals(projection.CatalogFingerprint, catalogFingerprint, StringComparison.Ordinal)
        );
    }

    public static string StateName(CommercialAccessState state) => CommercialEntitlementSnapshot.StateName(state);
}
