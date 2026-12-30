using ERP.Application.Common;
using ERP.Application.Items.DTOs;
using ERP.Application.Modules.Companies;
using ERP.Domain.Common;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Pricing.Interfaces;
using ERP.Domain.Modules.Purchases.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Items.UseCases.ItemPackagingLevels;

public record PackagingLevelInput(
    Guid? Id,
    string Name,
    int Level,
    decimal BaseQuantity,
    string UomCode,
    string? Barcode = null,
    decimal? Weight = null,
    bool IsBaseUnit = false,
    bool IsPurchaseDefault = false,
    bool IsSaleDefault = false
);

public sealed record ReplaceItemPackagingLevelsCommand(
    Guid Id,
    IReadOnlyList<PackagingLevelInput> Levels
) : IRequest<Result<ItemDetailDto>>, ICompanyScopedRequest;

public sealed class ReplaceItemPackagingLevelsCommandValidator
    : AbstractValidator<ReplaceItemPackagingLevelsCommand>
{
    // ZH-BACKEND-PRECISION-HARDENING-01 — escala del peso por nivel (SSOT ItemPrecision.PackagingWeight,
    // columna numeric(10,3)): un valor con más decimales se rechaza aquí, nunca lo redondea PostgreSQL.
    public static readonly string PackagingWeightScaleMessage =
        $"El peso admite como máximo {ItemPrecision.PackagingWeight} decimales.";

    // OV-OBS-03 — el nivel identifica la presentación dentro del ítem (uq_item_packaging_level).
    public const string DuplicateLevelMessage = "No se puede repetir el nivel de una presentación.";
    public const string LevelPositiveMessage = "El nivel de la presentación debe ser mayor que cero.";
    public const string DuplicateUomQuantityMessage = "No se puede duplicar UOM y cantidad base en empaques.";

    public ReplaceItemPackagingLevelsCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Levels)
            .NotNull()
            .WithMessage("Debe enviar la lista de niveles de empaque.")
            .Must(lvls =>
                lvls is not null
                && lvls.All(l => !string.IsNullOrWhiteSpace(l.UomCode))
                && lvls.Select(l => new
                {
                    UomCode = l.UomCode.Trim().ToUpperInvariant(),
                    l.BaseQuantity,
                })
                    .Distinct()
                    .Count() == lvls.Count
            )
            // Espejo de uq_item_packaging_uom_base_quantity: 12 y 12.000 son el mismo factor.
            .WithMessage(DuplicateUomQuantityMessage);
        RuleFor(x => x.Levels)
            .Must(lvls => lvls is null || lvls.Select(l => l.Level).Distinct().Count() == lvls.Count)
            .WithMessage(DuplicateLevelMessage);
        RuleForEach(x => x.Levels)
            .ChildRules(l =>
            {
                l.RuleFor(x => x.Id).NotEqual(Guid.Empty).When(x => x.Id.HasValue);
                l.RuleFor(x => x.Level).GreaterThan(0).WithMessage(LevelPositiveMessage);
                l.RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
                l.RuleFor(x => x.UomCode).NotEmpty().MaximumLength(10);
                l.RuleFor(x => x.BaseQuantity).GreaterThan(0);
                l.RuleFor(x => x.Weight)
                    .Must(w =>
                        w is null
                        || DecimalScale.Fits(w.Value, ItemPrecision.PackagingWeight)
                    )
                    .WithMessage(PackagingWeightScaleMessage);
                l.RuleFor(x => x.BaseQuantity)
                    .Equal(1m)
                    .When(x => x.IsBaseUnit)
                    .WithMessage("La presentación base debe tener cantidad base 1.");
            });
    }
}

public sealed class ReplaceItemPackagingLevelsCommandHandler
    : IRequestHandler<ReplaceItemPackagingLevelsCommand, Result<ItemDetailDto>>
{
    private readonly IItemRepository _repository;
    private readonly IPurchaseInvoiceRepository _purchaseRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentUser _user;
    private readonly ISriCatalogResolver _sri;
    private readonly IItemTypeRepository _itemTypeRepo;
    private readonly IBusinessPartnerRepository _businessPartnerRepo;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IPresentationPriceRepository _presentationPrices;
    private readonly IUnitOfWork _unitOfWork;

    public ReplaceItemPackagingLevelsCommandHandler(
        IItemRepository repository,
        IPurchaseInvoiceRepository purchaseRepository,
        ICurrentTenant tenant,
        ICurrentUser user,
        ISriCatalogResolver sri,
        IItemTypeRepository itemTypeRepo,
        IBusinessPartnerRepository businessPartnerRepo,
        ICompanyPrecisionPolicyProvider precision,
        IPresentationPriceRepository presentationPrices,
        IUnitOfWork unitOfWork
    )
    {
        _repository = repository;
        _purchaseRepository = purchaseRepository;
        _currentTenant = tenant;
        _user = user;
        _sri = sri;
        _itemTypeRepo = itemTypeRepo;
        _businessPartnerRepo = businessPartnerRepo;
        _precision = precision;
        _presentationPrices = presentationPrices;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<ItemDetailDto>> Handle(
        ReplaceItemPackagingLevelsCommand cmd,
        CancellationToken cancellationToken
    )
    {
        var result = Result<ItemDetailDto>.NotFound("Ítem no encontrado.");
        async Task ReplaceLockedAsync(CancellationToken ct)
        {
            // Antes de leer: serializa con los precios y las asignaciones a listas del mismo ítem.
            if (await _repository.LockForUpdateAsync(cmd.Id, _currentTenant.TenantId, ct))
                result = await ReplaceAsync(cmd, ct);
        }

        // Compras resuelve productos nuevos dentro de su propia transacción: se participa en ella.
        if (_unitOfWork.HasActiveTransaction)
            await ReplaceLockedAsync(cancellationToken);
        else
            await _unitOfWork.ExecuteInTransactionAsync(ReplaceLockedAsync, cancellationToken);
        return result;
    }

    private async Task<Result<ItemDetailDto>> ReplaceAsync(
        ReplaceItemPackagingLevelsCommand cmd,
        CancellationToken cancellationToken
    )
    {
        var item = await _repository.GetByIdAsync(
            cmd.Id,
            _currentTenant.TenantId,
            cancellationToken
        );
        if (item is null)
            return Result<ItemDetailDto>.NotFound("Ítem no encontrado.");

        var levels = cmd.Levels ?? [];
        var baseCount = levels.Count(l => l.IsBaseUnit);
        if (item.ParticipatesInInventory && baseCount != 1)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                "Los ítems que manejan stock deben tener exactamente una presentación base."
            );
        }
        if (!item.ParticipatesInInventory && baseCount > 1)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                "No puede existir más de una presentación marcada como unidad base."
            );
        }
        if (levels.Any(l => l.IsBaseUnit && l.BaseQuantity != 1m))
        {
            return Result<ItemDetailDto>.ValidationFailure(
                "La presentación base debe tener cantidad base 1."
            );
        }

        // ADR-053 §21 — el factor se valida contra la política al configurarlo (nunca se redondea): una
        // presentación nueva o con cantidad base modificada debe caber en conversionFactorDecimals. Un
        // factor ya guardado conserva su valor; la conversión a unidades base es exacta con él.
        var factorDecimals = (await _precision.GetEffectiveAsync(cancellationToken))
            .ConversionFactorDecimals;
        var storedFactors = item.PackagingLevels.ToDictionary(p => p.Id, p => p.BaseQuantity);
        var factorOutOfScale = levels.FirstOrDefault(l =>
            !(l.Id is { } id && storedFactors.TryGetValue(id, out var stored) && stored == l.BaseQuantity)
            && !DecimalScale.Fits(l.BaseQuantity, factorDecimals)
        );
        if (factorOutOfScale is not null)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                $"La cantidad base de la presentación '{factorOutOfScale.Name}' admite hasta {factorDecimals} decimales."
            );
        }

        var currentPackagingIds = item.PackagingLevels.Select(p => p.Id).ToHashSet();
        var foreignId = levels.FirstOrDefault(l =>
            l.Id.HasValue && !currentPackagingIds.Contains(l.Id.Value)
        );
        if (foreignId is not null)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                "El nivel de empaque no pertenece al ítem."
            );
        }

        // OV-OBS-03 — el nivel de una presentación existente es inmutable (el contrato no reordena
        // presentaciones; el nivel solo ordena y es único por ítem). Una presentación nueva usa un nivel
        // que ninguna presentación persistida del ítem ocupa. Se rechaza antes de cualquier escritura,
        // nunca como error de persistencia.
        var storedLevels = item.PackagingLevels.ToDictionary(p => p.Id, p => p.Level);
        var relevelled = levels.FirstOrDefault(l =>
            l.Id is { } existingId && storedLevels[existingId] != l.Level
        );
        if (relevelled is not null)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                $"No se puede cambiar el nivel de la presentación '{relevelled.Name}'."
            );
        }
        var occupiedLevels = storedLevels.Values.ToHashSet();
        var collidingNew = levels.FirstOrDefault(l =>
            l.Id is null && occupiedLevels.Contains(l.Level)
        );
        if (collidingNew is not null)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                $"El nivel {collidingNew.Level} ya pertenece a otra presentación del ítem."
            );
        }

        var submittedIds = levels.Where(l => l.Id.HasValue).Select(l => l.Id!.Value).ToHashSet();
        var removedUsedLevel = item.SupplierCodes.Any(s =>
            s.IsActive
            && s.PackagingLevelId.HasValue
            && !submittedIds.Contains(s.PackagingLevelId.Value)
        );
        if (removedUsedLevel)
        {
            return Result<ItemDetailDto>.ValidationFailure(
                "No se puede quitar una presentación usada por códigos de proveedor."
            );
        }

        var usedInConfirmedDocuments =
            await _purchaseRepository.GetPackagingLevelIdsUsedInConfirmedDocumentsAsync(
                _currentTenant.TenantId,
                item.Id,
                currentPackagingIds,
                cancellationToken
            );
        if (usedInConfirmedDocuments.Count > 0)
        {
            var removedDocumentLevel = usedInConfirmedDocuments.Any(id =>
                !submittedIds.Contains(id)
            );
            if (removedDocumentLevel)
            {
                return Result<ItemDetailDto>.ValidationFailure(
                    "No se puede quitar una presentación usada por documentos confirmados."
                );
            }

            var currentById = item.PackagingLevels.ToDictionary(p => p.Id);
            var changedDocumentLevel = levels.Any(l =>
                l.Id.HasValue
                && usedInConfirmedDocuments.Contains(l.Id.Value)
                && currentById.TryGetValue(l.Id.Value, out var current)
                && current.BaseQuantity != l.BaseQuantity
            );
            if (changedDocumentLevel)
            {
                return Result<ItemDetailDto>.ValidationFailure(
                    "No se puede cambiar la cantidad base de una presentación usada en documentos confirmados. Cree una nueva presentación."
                );
            }
        }

        if (await PricedLevelErrorAsync(item, levels, cancellationToken) is { } pricedLevelError)
            return Result<ItemDetailDto>.ValidationFailure(pricedLevelError);

        var newLevels = levels
            .OrderBy(l => l.Level)
            .Select(l =>
                ItemPackagingLevel.Create(
                    cmd.Id,
                    item.TenantId,
                    l.Id,
                    l.Name,
                    l.Level,
                    l.BaseQuantity,
                    l.UomCode,
                    l.Barcode,
                    l.Weight,
                    l.IsBaseUnit,
                    l.IsPurchaseDefault,
                    l.IsSaleDefault,
                    _user.UserId
                )
            )
            .ToList();

        await _repository.ReplacePackagingLevelsAsync(cmd.Id, newLevels, cancellationToken);
        item.UpdateClassification(item.CategoryNodeId, item.BrandId, _user.UserId);
        await _repository.SaveChangesAsync(cancellationToken);

        var updated = await _repository.GetByIdAsync(cmd.Id, item.TenantId, cancellationToken);
        return Result<ItemDetailDto>.Success(
            await ItemMappingService.ToDetailDtoAsync(
                updated!,
                _sri,
                _itemTypeRepo,
                _currentTenant.TenantId,
                cancellationToken,
                _businessPartnerRepo
            )
        );
    }

    /// <summary>
    /// PRICING-PRESENTATIONS-01 F3-A — una presentación con precios configurados, activos o no, conserva su
    /// identidad comercial: no se elimina ni cambia su cantidad base, su unidad o su condición de base.
    /// </summary>
    private async Task<string?> PricedLevelErrorAsync(
        Item item,
        IReadOnlyList<PackagingLevelInput> levels,
        CancellationToken ct
    )
    {
        var priced = (await _presentationPrices.GetByItemAsync(_currentTenant.TenantId, item.Id, ct))
            .Select(p => p.PackagingLevelId)
            .ToHashSet();
        foreach (var current in item.PackagingLevels.Where(p => priced.Contains(p.Id)))
        {
            var incoming = levels.FirstOrDefault(l => l.Id == current.Id);
            if (incoming is null)
                return $"No se puede quitar la presentación '{current.Name}' porque tiene precios configurados, aunque estén desactivados.";
            if (
                incoming.BaseQuantity != current.BaseQuantity
                || incoming.IsBaseUnit != current.IsBaseUnit
                || !string.Equals(
                    incoming.UomCode.Trim(),
                    current.UomCode,
                    StringComparison.OrdinalIgnoreCase
                )
            )
                return $"No se puede cambiar la cantidad base, la unidad ni la condición de base de la presentación '{current.Name}' porque tiene precios configurados. Cree una nueva presentación.";
        }
        return null;
    }
}
