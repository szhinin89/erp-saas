using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.CommercialEntitlements;
using ERP.Application.Modules.Branches.DTOs;
using ERP.Domain.Audit.Entities;
using ERP.Domain.Audit.Interfaces;
using ERP.Domain.Branches.Interfaces;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Geography.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Branches.UseCases.UpdateBranch;

public sealed class UpdateBranchCommandHandler
    : IRequestHandler<UpdateBranchCommand, Result<BranchListItemDto>>
{
    private readonly IBranchRepository _repo;
    private readonly IGeographyReadRepository _geo;
    private readonly IUserActivityRepository _activity;
    private readonly IConfigurationChangeLogger _changeLogger;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _company;
    private readonly ICurrentUser _user;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICommercialLimitGuard _limits;

    public UpdateBranchCommandHandler(
        IBranchRepository repo,
        IGeographyReadRepository geo,
        IUserActivityRepository activity,
        IConfigurationChangeLogger changeLogger,
        ICurrentTenant tenant,
        ICurrentCompany company,
        ICurrentUser user,
        IUnitOfWork unitOfWork,
        ICommercialLimitGuard limits
    )
    {
        _repo = repo;
        _geo = geo;
        _activity = activity;
        _changeLogger = changeLogger;
        _currentTenant = tenant;
        _company = company;
        _user = user;
        _unitOfWork = unitOfWork;
        _limits = limits;
    }

    public async Task<Result<BranchListItemDto>> Handle(
        UpdateBranchCommand command,
        CancellationToken cancellationToken
    )
    {
        var tenantId = _currentTenant.TenantId;
        var companyId = _company.CompanyId;
        var userId = _user.UserId;

        var entity = await _repo.GetByIdForCompanyAsync(
            tenantId,
            companyId,
            command.Id,
            cancellationToken
        );
        if (entity is null)
            return Result<BranchListItemDto>.Failure("Sucursal no encontrada.");

        if (string.IsNullOrWhiteSpace(command.Name) || string.IsNullOrWhiteSpace(command.Address))
            return Result<BranchListItemDto>.Failure("Nombre y dirección son obligatorios.");

        var locErr = await BranchLocationValidation.ValidateAsync(
            _geo,
            command.CountryId,
            command.ProvinceId,
            command.CantonId,
            command.ParishId,
            cancellationToken
        );
        if (locErr is not null)
            return Result<BranchListItemDto>.Failure(locErr);

        // ZH-PLATFORM-F4-A: reactivar una sucursal inactiva consume cupo; editar sin reactivar no.
        if (!command.IsActive || entity.IsActive)
            return await ApplyAsync(entity, command, cancellationToken);
        return await _limits.IncreaseAsync(
            _unitOfWork,
            tenantId,
            CommercialResource.Branches,
            ct => ApplyAsync(entity, command, ct),
            cancellationToken
        );
    }

    private async Task<Result<BranchListItemDto>> ApplyAsync(
        ERP.Domain.Branches.Entities.Branch entity,
        UpdateBranchCommand command,
        CancellationToken cancellationToken
    )
    {
        var tenantId = _currentTenant.TenantId;
        var companyId = _company.CompanyId;
        var userId = _user.UserId;

        var wasMain = entity.IsMainBranch;
        if (command.IsMainBranch)
        {
            var clearedIds = await _repo.ClearMainBranchExceptAsync(
                tenantId,
                companyId,
                command.Id,
                userId,
                cancellationToken
            );
            foreach (var clearedId in clearedIds)
                await LogMainBranchChangeAsync(
                    entity.CompanyId,
                    clearedId,
                    true,
                    false,
                    cancellationToken
                );
        }

        entity.Update(
            command.Name,
            command.Address,
            command.Description,
            command.Reference,
            command.PostalCode,
            command.Phone,
            command.SecondaryPhone,
            command.Email,
            command.Website,
            command.ManagerName,
            command.ManagerPosition,
            command.ManagerEmail,
            command.ManagerPhone,
            command.CountryId,
            command.ProvinceId,
            command.CantonId,
            command.ParishId,
            command.Latitude,
            command.Longitude,
            command.OpeningDate,
            command.InternalNotes,
            command.IsMainBranch,
            userId
        );

        if (command.IsActive && !entity.IsActive)
            entity.Enable(userId);
        else if (!command.IsActive && entity.IsActive)
            entity.Disable(userId);

        if (wasMain != command.IsMainBranch)
            await LogMainBranchChangeAsync(
                entity.CompanyId,
                entity.Id,
                wasMain,
                command.IsMainBranch,
                cancellationToken
            );

        await _activity.AddAsync(
            UserActivity.Create(
                tenantId,
                userId,
                _user.Email,
                _user.FullName,
                module: "branches",
                action: "branch.update",
                entityType: "Branch",
                entityId: entity.Id,
                description: entity.Name
            ),
            cancellationToken
        );
        await _repo.SaveChangesAsync(cancellationToken);

        return Result<BranchListItemDto>.Success(
            new BranchListItemDto(
                entity.Id,
                entity.Name,
                entity.Code,
                entity.Address,
                entity.CountryId,
                entity.ProvinceId,
                entity.CantonId,
                entity.ParishId,
                entity.Phone,
                entity.Email,
                entity.ManagerName,
                entity.IsActive,
                entity.IsMainBranch
            )
        );
    }

    // CONFIG-FOUNDATION-P2-01: registra tanto la sucursal desmarcada como la marcada — el flip
    // completo. Scope=Company porque "sucursal principal" es una designación a nivel empresa.
    private Task LogMainBranchChangeAsync(
        Guid companyId,
        Guid branchId,
        bool oldValue,
        bool newValue,
        CancellationToken ct
    ) =>
        _changeLogger.LogAsync(
            new ERP.Domain.Configuration.Interfaces.ConfigurationChangeLogEntry(
                TenantId: _currentTenant.TenantId,
                CompanyId: companyId,
                Scope: OrgScope.Company,
                ScopeId: companyId,
                Key: null,
                EntityType: "Branch",
                EntityId: branchId,
                FieldName: "IsMainBranch",
                OldValue: oldValue ? "true" : "false",
                NewValue: newValue ? "true" : "false",
                ValueType: ConfigurationChangeValueType.Bool,
                ChangedBy: _user.UserId,
                Source: ConfigurationChangeSource.Api
            ),
            ct
        );
}
