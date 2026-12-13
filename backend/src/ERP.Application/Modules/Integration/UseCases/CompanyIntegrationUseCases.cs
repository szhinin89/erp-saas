using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Tenants.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;
using CompanyEntity = ERP.Domain.Modules.Company.Entities.Company;

namespace ERP.Application.Modules.Integration.UseCases;

// ZH-PLATFORM-F2 — el ámbito se comprueba contra el tenant REAL de la empresa (leído de la base de
// datos), no contra datos de la petición. Fuera de ámbito = 404, igual que inexistente. El actor
// técnico queda en Company.UpdatedBy en activar/suspender.

public sealed record CreateIntegrationCompanyCommand(IntegrationCompanyCreateRequest Request)
    : IRequest<Result<IntegrationCompanyStatusDto>>;

public sealed record GetIntegrationCompanyStatusQuery(Guid Id)
    : IRequest<Result<IntegrationCompanyStatusDto>>;

public sealed record ActivateIntegrationCompanyCommand(Guid Id)
    : IRequest<Result<IntegrationCompanyStatusDto>>;

public sealed record SuspendIntegrationCompanyCommand(Guid Id)
    : IRequest<Result<IntegrationCompanyStatusDto>>;

internal static class IntegrationCompanyMessages
{
    public const string NotFound = "Empresa no encontrada.";
    public const string TenantNotFound = "Tenant no encontrado.";
    public const string TenantInactive = "El tenant no está activo.";

    /// <summary>Un único mensaje para todo creador rechazado: no revela si existe, está inactivo o es ajeno.</summary>
    public const string CreatorNotAllowed =
        "El usuario creador no es válido para el tenant indicado.";
}

/// <summary>
/// ZH-PLATFORM-F2 (D2) — alta de empresa por integración. Antes de aprovisionar (sin ningún efecto
/// persistente si se rechaza): tenant en el ámbito del cliente con comodín de empresas, tenant activo y
/// usuario creador existente, activo, no global (AdminGlobalCore) y con membresía activa en una empresa
/// del mismo tenant. El rol (<c>Admin</c> exacto) lo valida <see cref="CreateIntegrationCompanyCommandValidator"/>.
/// El aprovisionamiento (<see cref="ICompanyProvisioningService"/>) no cambia.
/// </summary>
public sealed class CreateIntegrationCompanyHandler
    : IRequestHandler<CreateIntegrationCompanyCommand, Result<IntegrationCompanyStatusDto>>
{
    private readonly ICompanyProvisioningService _provisioning;
    private readonly ITenantRepository _tenants;
    private readonly IAccessRepository _access;
    private readonly ICompanyRepository _companies;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationOperationAudit _audit;

    public CreateIntegrationCompanyHandler(
        ICompanyProvisioningService provisioning,
        ITenantRepository tenants,
        IAccessRepository access,
        ICompanyRepository companies,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _provisioning = provisioning;
        _tenants = tenants;
        _access = access;
        _companies = companies;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
    }

    public async Task<Result<IntegrationCompanyStatusDto>> Handle(
        CreateIntegrationCompanyCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.CompaniesCreate;
        var request = command.Request;

        if (!_caller.Scope.CanCreateCompaniesIn(request.TenantId))
        {
            _audit.Rejected(operation, request.TenantId, null, IntegrationDenyReasons.OutOfScope);
            return Result<IntegrationCompanyStatusDto>.NotFound(IntegrationCompanyMessages.TenantNotFound);
        }

        var tenant = await _tenants.GetByIdAsync(request.TenantId, cancellationToken);
        if (tenant is null)
        {
            _audit.Rejected(operation, request.TenantId, null, IntegrationDenyReasons.NotFound);
            return Result<IntegrationCompanyStatusDto>.NotFound(IntegrationCompanyMessages.TenantNotFound);
        }
        if (!tenant.IsActive)
        {
            _audit.Rejected(operation, tenant.Id, null, IntegrationDenyReasons.TenantInactive);
            return Result<IntegrationCompanyStatusDto>.ValidationFailure(
                IntegrationCompanyMessages.TenantInactive
            );
        }

        var creatorRejection = await ValidateCreatorAsync(
            request.CreatedByUserId,
            tenant.Id,
            cancellationToken
        );
        if (creatorRejection is not null)
        {
            _audit.Rejected(operation, tenant.Id, null, creatorRejection);
            return Result<IntegrationCompanyStatusDto>.ValidationFailure(
                IntegrationCompanyMessages.CreatorNotAllowed
            );
        }

        var company = await _provisioning.CreateManagedCompanyAsync(
            request.TenantId,
            request.TaxId,
            request.LegalName,
            request.MainAddress,
            request.CreatedByUserId,
            request.CreatorRole,
            request.TradeName,
            request.Email,
            request.Phone,
            request.CountryCode,
            request.Timezone,
            request.CurrencyCode,
            cancellationToken: cancellationToken
        );

        _audit.Completed(operation, company.TenantId, company.Id);
        return Result<IntegrationCompanyStatusDto>.Success(ToDto(company));
    }

    /// <summary>Motivo de rechazo del creador, o null si puede administrar la empresa nueva.</summary>
    private async Task<string?> ValidateCreatorAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken ct
    )
    {
        var user = userId == Guid.Empty ? null : await _access.GetUserByIdAsync(userId, ct);
        // ZH-PLATFORM-F5-B1 — una identidad de servicio nunca administra una empresa (sin revelar su tipo).
        if (user is null || user.IsService)
            return IntegrationDenyReasons.CreatorUnknown;
        if (!user.IsActive)
            return IntegrationDenyReasons.CreatorInactive;

        // Cuenta global (GlobalUserRole activo): nunca administra una empresa creada por integración.
        if ((await _access.GetActiveGlobalUserIdsAsync([userId], ct)).Count > 0)
            return IntegrationDenyReasons.CreatorGlobal;

        // Pertenencia real al tenant: una membresía ACTIVA en una empresa de ese tenant.
        foreach (var membership in await _access.GetActiveCompanyUserMembershipsForUserSystemAsync(userId, ct))
        {
            var company = await _companies.GetTrackedByIdForIntegrationAsync(membership.CompanyId, ct);
            if (company?.TenantId == tenantId)
                return null;
        }
        return IntegrationDenyReasons.CreatorForeignTenant;
    }

    internal static IntegrationCompanyStatusDto ToDto(CompanyEntity company) =>
        new(
            company.Id,
            company.TenantId,
            company.LegalName,
            company.TaxIdentificationNumber,
            company.IsActive,
            company.OnboardingCompleted,
            company.OperationalStatus,
            company.CreatedAt,
            company.UpdatedAt
        );
}

/// <summary>Carga una empresa solo si ella y su tenant real están dentro del ámbito del cliente.</summary>
internal sealed class IntegrationCompanyAccess
{
    private readonly ICompanyRepository _companies;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationOperationAudit _audit;

    public IntegrationCompanyAccess(
        ICompanyRepository companies,
        IIntegrationCallerContext caller,
        IntegrationOperationAudit audit
    )
    {
        _companies = companies;
        _caller = caller;
        _audit = audit;
    }

    public async Task<CompanyEntity?> FindAsync(string operation, Guid id, CancellationToken ct)
    {
        // Sin identidad técnica no se consulta nada.
        if (!_caller.IsAuthenticated)
        {
            _audit.Rejected(operation, null, id, IntegrationDenyReasons.OutOfScope);
            return null;
        }

        var company = await _companies.GetTrackedByIdForIntegrationAsync(id, ct);
        if (company is null)
        {
            _audit.Rejected(operation, null, id, IntegrationDenyReasons.NotFound);
            return null;
        }
        if (!_caller.Scope.CanAccessCompany(company.TenantId, company.Id))
        {
            _audit.Rejected(operation, company.TenantId, id, IntegrationDenyReasons.OutOfScope);
            return null;
        }
        return company;
    }
}

public sealed class GetIntegrationCompanyStatusHandler
    : IRequestHandler<GetIntegrationCompanyStatusQuery, Result<IntegrationCompanyStatusDto>>
{
    private readonly IntegrationCompanyAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public GetIntegrationCompanyStatusHandler(
        ICompanyRepository companies,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationCompanyAccess(companies, caller, _audit);
    }

    public async Task<Result<IntegrationCompanyStatusDto>> Handle(
        GetIntegrationCompanyStatusQuery query,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.CompaniesRead;
        var company = await _access.FindAsync(operation, query.Id, cancellationToken);
        if (company is null)
            return Result<IntegrationCompanyStatusDto>.NotFound(IntegrationCompanyMessages.NotFound);

        _audit.Completed(operation, company.TenantId, company.Id);
        return Result<IntegrationCompanyStatusDto>.Success(
            CreateIntegrationCompanyHandler.ToDto(company)
        );
    }
}

public sealed class ActivateIntegrationCompanyHandler
    : IRequestHandler<ActivateIntegrationCompanyCommand, Result<IntegrationCompanyStatusDto>>
{
    private readonly ICompanyRepository _companies;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationCompanyAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public ActivateIntegrationCompanyHandler(
        ICompanyRepository companies,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _companies = companies;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationCompanyAccess(companies, caller, _audit);
    }

    public async Task<Result<IntegrationCompanyStatusDto>> Handle(
        ActivateIntegrationCompanyCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.CompaniesActivate;
        var company = await _access.FindAsync(operation, command.Id, cancellationToken);
        if (company is null)
            return Result<IntegrationCompanyStatusDto>.NotFound(IntegrationCompanyMessages.NotFound);

        // F-02: solo el estado operativo; IsActive (habilitación administrativa) se conserva.
        company.MarkOperational();
        company.UpdatedBy = _caller.ActorId;
        await _companies.SaveChangesAsync(cancellationToken);
        _audit.Completed(operation, company.TenantId, company.Id);
        return Result<IntegrationCompanyStatusDto>.Success(
            CreateIntegrationCompanyHandler.ToDto(company)
        );
    }
}

public sealed class SuspendIntegrationCompanyHandler
    : IRequestHandler<SuspendIntegrationCompanyCommand, Result<IntegrationCompanyStatusDto>>
{
    private readonly ICompanyRepository _companies;
    private readonly IIntegrationCallerContext _caller;
    private readonly IntegrationCompanyAccess _access;
    private readonly IntegrationOperationAudit _audit;

    public SuspendIntegrationCompanyHandler(
        ICompanyRepository companies,
        IIntegrationCallerContext caller,
        ILoggerFactory loggerFactory
    )
    {
        _companies = companies;
        _caller = caller;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
        _access = new IntegrationCompanyAccess(companies, caller, _audit);
    }

    public async Task<Result<IntegrationCompanyStatusDto>> Handle(
        SuspendIntegrationCompanyCommand command,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.CompaniesSuspend;
        var company = await _access.FindAsync(operation, command.Id, cancellationToken);
        if (company is null)
            return Result<IntegrationCompanyStatusDto>.NotFound(IntegrationCompanyMessages.NotFound);

        company.SuspendOperations();
        company.UpdatedBy = _caller.ActorId;
        await _companies.SaveChangesAsync(cancellationToken);
        _audit.Completed(operation, company.TenantId, company.Id);
        return Result<IntegrationCompanyStatusDto>.Success(
            CreateIntegrationCompanyHandler.ToDto(company)
        );
    }
}
