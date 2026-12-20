using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Tenants.Entities;
using ERP.Domain.Tenants.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.UseCases;

// ZH-PLATFORM-F2 — el actor de auditoría y el ámbito salen de la identidad técnica
// (IIntegrationCallerContext), nunca de la petición. Un tenant fuera del ámbito del cliente responde
// igual que uno inexistente (404), para no permitir enumerar identificadores.

public sealed record CreateIntegrationTenantCommand(IntegrationTenantCreateRequest Request)
    : IRequest<Result<IntegrationTenantStatusDto>>;

public sealed record GetIntegrationTenantStatusQuery(Guid Id)
    : IRequest<Result<IntegrationTenantStatusDto>>;

public sealed record ActivateIntegrationTenantCommand(Guid Id)
    : IRequest<Result<IntegrationTenantStatusDto>>;

public sealed record SuspendIntegrationTenantCommand(Guid Id)
    : IRequest<Result<IntegrationTenantStatusDto>>;

internal static class IntegrationTenantMessages
{
    public const string NotFound = "Tenant no encontrado.";
    public const string CreationNotAllowed = "El cliente de integración no puede crear tenants.";
}

public sealed class CreateIntegrationTenantHandler
    : IRequestHandler<CreateIntegrationTenantCommand, Result<IntegrationTenantStatusDto>>
{
    private readonly ITenantRepository _tenants;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationOperationAudit _audit;

    public CreateIntegrationTenantHandler(
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _tenants = tenants;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
    }

    public async Task<Result<IntegrationTenantStatusDto>> Handle(
        CreateIntegrationTenantCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.TenantsCreate;
        if (!_caller.Scope.CanCreateTenants)
        {
            _audit.Rejected(operation, null, null, IntegrationDenyReasons.TenantCreationNotAllowed);
            return Result<IntegrationTenantStatusDto>.Forbidden(
                IntegrationTenantMessages.CreationNotAllowed
            );
        }

        var request = command.Request;
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Slug))
            return Result<IntegrationTenantStatusDto>.ValidationFailure(
                "Name y Slug son obligatorios."
            );

        var existing = await _tenants.GetBySlugAsync(
            request.Slug.Trim().ToLowerInvariant(),
            cancellationToken
        );
        if (existing is not null)
            return Result<IntegrationTenantStatusDto>.Conflict("Ya existe un tenant con ese slug.");

        var tenant = Tenant.Create(
            request.Name.Trim(),
            request.Slug.Trim(),
            _caller.ActorId,
            request.PreferredLanguage ?? "es"
        );

        await _tenants.AddAsync(tenant, cancellationToken);
        await _tenants.SaveChangesAsync(cancellationToken);

        _audit.Completed(operation, tenant.Id, null);
        return Result<IntegrationTenantStatusDto>.Success(ToDto(tenant));
    }

    internal static IntegrationTenantStatusDto ToDto(Tenant tenant) =>
        new(
            tenant.Id,
            tenant.Name,
            tenant.Slug,
            tenant.IsActive,
            tenant.PreferredLanguage,
            tenant.CreatedAt,
            tenant.UpdatedAt
        );
}

/// <summary>Carga un tenant solo si está dentro del ámbito de la identidad técnica.</summary>
internal sealed class IntegrationTenantAccess
{
    private readonly ITenantRepository _tenants;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationOperationAudit _audit;

    public IntegrationTenantAccess(
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        IntegrationOperationAudit audit
    )
    {
        _tenants = tenants;
        _caller = caller;
        _audit = audit;
    }

    public async Task<Tenant?> FindAsync(string operation, Guid id, CancellationToken ct)
    {
        if (!_caller.Scope.CanAccessTenant(id))
        {
            _audit.Rejected(operation, id, null, IntegrationDenyReasons.OutOfScope);
            return null;
        }

        var tenant = await _tenants.GetByIdAsync(id, ct);
        if (tenant is null)
            _audit.Rejected(operation, id, null, IntegrationDenyReasons.NotFound);
        return tenant;
    }
}

public sealed class GetIntegrationTenantStatusHandler
    : IRequestHandler<GetIntegrationTenantStatusQuery, Result<IntegrationTenantStatusDto>>
{
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public GetIntegrationTenantStatusHandler(
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
    }

    public async Task<Result<IntegrationTenantStatusDto>> Handle(
        GetIntegrationTenantStatusQuery query,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.TenantsRead;
        var tenant = await _access.FindAsync(operation, query.Id, cancellationToken);
        if (tenant is null)
            return Result<IntegrationTenantStatusDto>.NotFound(IntegrationTenantMessages.NotFound);

        _audit.Completed(operation, tenant.Id, null);
        return Result<IntegrationTenantStatusDto>.Success(
            CreateIntegrationTenantHandler.ToDto(tenant)
        );
    }
}

/// <summary>
/// Activa un tenant. ZH-PLATFORM-F4-B: un tenant con un aprovisionamiento automatizado sin activar no se
/// activa por esta vía (409 <c>PROVISIONING_STAGE_CONFLICT</c>): solo la activación del aprovisionamiento,
/// tras sus comprobaciones, habilita el acceso operativo.
/// </summary>
public sealed class ActivateIntegrationTenantHandler
    : IRequestHandler<ActivateIntegrationTenantCommand, Result<IntegrationTenantStatusDto>>
{
    private readonly ITenantRepository _tenants;
    private readonly ERP.Application.Modules.Integration.Provisioning.ITenantProvisioningStore _provisionings;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public ActivateIntegrationTenantHandler(
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory,
        ERP.Application.Modules.Integration.Provisioning.ITenantProvisioningStore provisionings
    )
    {
        _tenants = tenants;
        _provisionings = provisionings;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
    }

    public async Task<Result<IntegrationTenantStatusDto>> Handle(
        ActivateIntegrationTenantCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.TenantsActivate;
        var tenant = await _access.FindAsync(operation, command.Id, cancellationToken);
        if (tenant is null)
            return Result<IntegrationTenantStatusDto>.NotFound(IntegrationTenantMessages.NotFound);

        if (await _provisionings.HasPendingForTenantAsync(tenant.Id, cancellationToken))
        {
            _audit.Rejected(operation, tenant.Id, null, ERP.Application.Modules.Integration.Provisioning.TenantProvisioningReasons.ProvisioningIncomplete);
            return Result<IntegrationTenantStatusDto>.Failure(
                ERP.Application.Modules.Integration.Provisioning.TenantProvisioningReasons.ProvisioningIncomplete,
                ApiResponseCodes.Provisioning.StageConflict
            );
        }

        tenant.Activate(_caller.ActorId);
        await _tenants.SaveChangesAsync(cancellationToken);
        _audit.Completed(operation, tenant.Id, null);
        return Result<IntegrationTenantStatusDto>.Success(
            CreateIntegrationTenantHandler.ToDto(tenant)
        );
    }
}

public sealed class SuspendIntegrationTenantHandler
    : IRequestHandler<SuspendIntegrationTenantCommand, Result<IntegrationTenantStatusDto>>
{
    private readonly ITenantRepository _tenants;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationTenantAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public SuspendIntegrationTenantHandler(
        ITenantRepository tenants,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _tenants = tenants;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationTenantAccess(tenants, caller, _audit);
    }

    public async Task<Result<IntegrationTenantStatusDto>> Handle(
        SuspendIntegrationTenantCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.TenantsSuspend;
        var tenant = await _access.FindAsync(operation, command.Id, cancellationToken);
        if (tenant is null)
            return Result<IntegrationTenantStatusDto>.NotFound(IntegrationTenantMessages.NotFound);

        tenant.Deactivate(_caller.ActorId);
        await _tenants.SaveChangesAsync(cancellationToken);
        _audit.Completed(operation, tenant.Id, null);
        return Result<IntegrationTenantStatusDto>.Success(
            CreateIntegrationTenantHandler.ToDto(tenant)
        );
    }
}
