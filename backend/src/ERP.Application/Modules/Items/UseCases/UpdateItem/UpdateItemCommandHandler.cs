using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Application.Common.Services;
using ERP.Application.Items.DTOs;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using MediatR;

namespace ERP.Application.Items.UseCases.UpdateItem;

public sealed class UpdateItemCommandHandler : IRequestHandler<UpdateItemCommand, Result<ItemDto>>
{
    private readonly IItemRepository _repository;
    private readonly ICategoryNodeRepository _categoryNodeRepo;
    private readonly IItemCatalogRepository _catalogRepo;
    private readonly IItemTypeRepository _itemTypeRepo;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentUser _user;
    private readonly ISriCatalogResolver _sri;
    private readonly IDatabaseExceptionTranslator _dbEx;
    private readonly ICurrentCompany _company;
    private readonly ICompanyClock _clock;
    private readonly ISriTaxResolver _taxes;

    public UpdateItemCommandHandler(
        IItemRepository repository,
        ICategoryNodeRepository categoryNodeRepo,
        IItemCatalogRepository catalogRepo,
        IItemTypeRepository itemTypeRepo,
        ICurrentTenant tenant,
        ICurrentUser user,
        ISriCatalogResolver sri,
        IDatabaseExceptionTranslator dbEx,
        ICurrentCompany company,
        ICompanyClock clock,
        ISriTaxResolver taxes
    )
    {
        _repository = repository;
        _categoryNodeRepo = categoryNodeRepo;
        _catalogRepo = catalogRepo;
        _itemTypeRepo = itemTypeRepo;
        _currentTenant = tenant;
        _user = user;
        _sri = sri;
        _dbEx = dbEx;
        _company = company;
        _clock = clock;
        _taxes = taxes;
    }

    public async Task<Result<ItemDto>> Handle(
        UpdateItemCommand cmd,
        CancellationToken cancellationToken
    )
    {
        var today = await _clock.TodayAsync(_company.CompanyId, _currentTenant.TenantId, cancellationToken);
        var vatError = await ItemVatValidation.ValidateAsync(_sri, cmd.SaleVatCode, cmd.PurchaseVatCode, today, cancellationToken);
        if (vatError is not null) return Result<ItemDto>.ValidationFailure(vatError);

        var tenantId = _currentTenant.TenantId;
        var userId = _user.UserId;

        var item = await _repository.GetByIdWithSpecialTaxConfigurationsAsync(cmd.Id, tenantId, cancellationToken);
        if (item is null)
            return Result<ItemDto>.NotFound("Ítem no encontrado.");
        // Una tarifa ya configurada que no cambia se conserva (histórica); las nuevas deben ser operables.
        var (specialTaxes, specialTaxError) = await ItemSpecialTaxValidation.ResolveAsync(
            _taxes, cmd.ExciseTaxCode, cmd.IrbpnrCode, cancellationToken,
            item.SpecialTaxConfigurations.Where(c => c.IsActive)
                .ToDictionary(c => c.SriTaxCategoryCode, c => c.TaxCatalogCode));
        if (specialTaxError is not null) return Result<ItemDto>.ValidationFailure(specialTaxError);

        if (await _repository.ExistsBySkuAsync(cmd.SKU, tenantId, cmd.Id, cancellationToken))
            return Result<ItemDto>.Conflict(
                $"Ya existe un ítem con SKU '{cmd.SKU}'.",
                "SKU_DUPLICATE"
            );

        if (cmd.CategoryNodeId.HasValue)
        {
            var catValidation = await ValidateCategoryNodeAsync(
                cmd.CategoryNodeId.Value,
                cancellationToken
            );
            if (catValidation is not null)
                return catValidation;
        }

        // La edición solo exige que la marca exista en la empresa; una marca ya deshabilitada se conserva.
        if (cmd.BrandId is { } brandId && await _catalogRepo.GetBrandByIdAsync(brandId, cancellationToken) is null)
            return Result<ItemDto>.NotFound("La marca seleccionada no existe.");

        try
        {
            item.UpdateSku(cmd.SKU, userId);
            item.UpdateIdentity(cmd.ShortName, cmd.Description, cmd.Observations, userId);
            item.UpdateClassification(cmd.CategoryNodeId, cmd.BrandId, userId);
            item.UpdateDefaultUom(cmd.DefaultUomCode, userId);

            item.UpdateTaxConfig(ItemTaxConfig.Create(cmd.SaleVatCode, cmd.PurchaseVatCode), userId);
            item.ReplaceSpecialTaxConfigurations(specialTaxes, userId);

            // IsFavorite: sin UI hoy — cmd.IsFavorite llega null y se preserva el valor
            // existente. Merge incremental, nunca reconstrucción destructiva del VO.
            item.UpdateSaleConfig(
                ItemSaleConfig.Create(
                    cmd.IsForSale,
                    cmd.MaxDiscountPercent,
                    cmd.IsAvailableOnWeb,
                    cmd.IsAvailableOnPOS,
                    cmd.IsAvailableOnMobile,
                    cmd.IsEcommerceActive,
                    cmd.IsFavorite ?? item.SaleConfig.IsFavorite
                ),
                userId
            );

            item.UpdateStockConfig(
                ItemStockConfig.Create(
                    cmd.StockControlEnabled,
                    cmd.TracksLot,
                    cmd.TracksSeries,
                    cmd.AllowDecimalQty,
                    cmd.AllowDecimalSale,
                    cmd.MinStockQty,
                    cmd.MaxStockQty
                ),
                userId
            );

            // El validator exige NotNull, pero el guard queda como defensa adicional:
            // un BaseSalePrice ausente jamás debe destruir el precio ya persistido.
            if (cmd.BaseSalePrice.HasValue)
                item.UpdateBaseSalePrice(cmd.BaseSalePrice, userId);
        }
        catch (ArgumentException ex)
        {
            return Result<ItemDto>.ValidationFailure(ex.Message);
        }

        try
        {
            await _repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (_dbEx.TryGetUniqueViolation(ex, out var info))
        {
            return Result<ItemDto>.Conflict(
                $"Conflicto de unicidad en '{info.ConstraintName ?? "items"}'.",
                "SKU_DUPLICATE"
            );
        }

        var uomMap = await _sri.ResolveUomsAsync([item.DefaultUomCode], cancellationToken);
        var itemType = await _itemTypeRepo.GetByIdAsync(
            tenantId,
            item.ItemTypeId,
            cancellationToken
        );
        var itemTypeNames = itemType is null
            ? new Dictionary<Guid, string>()
            : new Dictionary<Guid, string> { [itemType.Id] = itemType.Name };
        return Result<ItemDto>.Success(ItemMappingService.ToDto(item, uomMap, itemTypeNames));
    }

    private async Task<Result<ItemDto>?> ValidateCategoryNodeAsync(
        Guid nodeId,
        CancellationToken ct
    )
    {
        var node = await _categoryNodeRepo.GetByIdAsync(nodeId, ct);
        if (node is null)
            return Result<ItemDto>.NotFound("La categoría seleccionada no existe.");
        if (!node.IsActive)
            return Result<ItemDto>.ValidationFailure(
                "La categoría seleccionada se encuentra deshabilitada."
            );
        if (await _categoryNodeRepo.HasActiveChildrenAsync(nodeId, ct))
            return Result<ItemDto>.ValidationFailure(
                "La categoría seleccionada no es un nodo hoja. Seleccione una categoría final sin hijos activos."
            );
        if (await _categoryNodeRepo.AnyAncestorDisabledAsync(nodeId, ct))
            return Result<ItemDto>.ValidationFailure(
                "La categoría seleccionada pertenece a una rama deshabilitada."
            );
        return null;
    }
}
