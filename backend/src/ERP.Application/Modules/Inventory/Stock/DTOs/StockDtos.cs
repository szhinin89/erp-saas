using ERP.Application.Common;

namespace ERP.Application.Modules.Inventory.Stock.DTOs;

public sealed record CurrentStockDto(
    Guid Id,
    Guid ItemId,
    Guid WarehouseId,
    ExactDecimal Quantity,
    ExactDecimal ReservedQuantity,
    ExactDecimal AvailableQuantity,
    decimal TotalStockValue,
    decimal AverageCost,
    DateTime LastUpdatedAt,
    decimal? CostBasis = null,
    bool CostPending = false
);

public sealed record StockMovementDto(
    Guid Id,
    Guid ItemId,
    Guid WarehouseId,
    int MovementType,
    string MovementTypeName,
    ExactDecimal Quantity,
    string UomCode,
    ExactDecimal PreviousQuantity,
    ExactDecimal ResultQuantity,
    long SequenceNumber,
    decimal? UnitCost,
    decimal? TotalCost,
    decimal RunningAverageCost,
    decimal RunningStockValue,
    DateOnly EffectiveDate,
    string? Reference,
    Guid? SourceDocId,
    string? SourceDocType,
    Guid CreatedBy,
    DateTime CreatedAt,
    string? CreatedByName = null,
    decimal? CostBasis = null,
    bool CostPending = false
);

public sealed record AggregatedStockDto(
    Guid ItemId,
    ExactDecimal TotalQuantity,
    decimal TotalStockValue,
    decimal AverageCost
);

public sealed record ItemWarehouseAvailabilityDto(
    Guid WarehouseId,
    string WarehouseName,
    ExactDecimal Available,
    ExactDecimal Reserved,
    bool CanSell
);
