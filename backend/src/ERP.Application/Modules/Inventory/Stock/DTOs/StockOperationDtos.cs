using ERP.Application.Common;

namespace ERP.Application.Modules.Inventory.Stock.DTOs;

public sealed record StockAdjustmentDto(
    Guid Id,
    string AdjustmentNumber,
    Guid WarehouseId,
    string WarehouseName,
    string MovementType,
    Guid ReasonId,
    string? ReasonName,
    string? Notes,
    DateOnly AdjustmentDate,
    string Status,
    DateTime? ExecutedAt,
    Guid? ExecutedBy,
    DateTime? CancelledAt,
    Guid? CancelledBy,
    string? CancelledReason,
    IReadOnlyList<StockAdjustmentLineDto> Lines,
    // IL-4B — documento de apertura de Carga Inicial (movimientos InitialBalance): no se anula
    // con la anulación genérica de ajustes.
    bool IsInitialBalance = false
);

public sealed record StockAdjustmentLineDto(
    Guid Id,
    Guid ItemId,
    string ItemName,
    Guid? PackagingLevelId,
    string UomCode,
    string BaseUomCode,
    decimal ConversionFactor,
    decimal Quantity,
    ExactDecimal QuantityInBaseUom,
    decimal? UnitCostBase,
    decimal? TotalCost,
    ExactDecimal? CurrentStockBefore,
    ExactDecimal? CurrentStockAfter,
    string? LineNotes
);

public sealed record InventoryAdjustmentReasonDto(
    Guid Id,
    string Code,
    string Name,
    string AllowedMovementType,
    bool RequiresNotes,
    bool IsActive,
    int SortOrder,
    Guid? AccountingAccountId = null
);

public sealed record StockTransferDto(
    Guid Id,
    string TransferNumber,
    Guid SourceWarehouseId,
    Guid TargetWarehouseId,
    DateOnly TransferDate,
    string Status,
    string? Reason,
    string? Notes,
    DateTime? ConfirmedAt,
    IReadOnlyList<StockTransferLineDto> Lines
);

public sealed record StockTransferLineDto(
    Guid Id,
    Guid ProductId,
    decimal Quantity,
    string Description
);
