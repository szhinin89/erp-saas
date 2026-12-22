using ERP.Application.Common;

namespace ERP.Application.Modules.Sales.DTOs;

public sealed record SalesReturnDto(
    Guid Id,
    Guid SalesInvoiceId,
    Guid CustomerId,
    string ReturnNumber,
    string Reason,
    string Status,
    decimal Subtotal,
    decimal TotalVat,
    decimal TotalIce,
    decimal TotalDiscount,
    decimal GrandTotal,
    IReadOnlyList<SalesReturnDetailDto> Lines,
    IReadOnlyList<SalesReturnRefundAllocationDto> RefundAllocations,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    // ADR-053 — IRBPNR declarado (congelado al autorizar), incluido en GrandTotal; 0 sin IRBPNR.
    decimal TotalIrbpnr
);

public sealed record SalesReturnDetailDto(
    Guid Id,
    Guid OriginalInvoiceDetailId,
    Guid? ItemId,
    string Description,
    string? SnapshotSku,
    string? SnapshotItemName,
    Guid? WarehouseId,
    string UomCode,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal DiscountAmount,
    string VatCode,
    decimal VatRate,
    decimal VatAmount,
    string? IceCode,
    decimal IceRate,
    decimal IceAmount,
    decimal LineSubtotal,
    decimal TaxableBase,
    decimal TaxInclusiveTotal,
    bool IsFrozen,
    Guid? PackagingLevelId,
    string BaseUomCode,
    decimal ConversionFactor,
    ExactDecimal QuantityInBaseUom
);

/// <param name="CustomerAdvanceId">
/// B05 — anticipo generado, solo en la asignación <c>CustomerAdvance</c> (relación persistida del
/// anticipo con su devolución); null en los demás destinos.
/// </param>
public sealed record SalesReturnRefundAllocationDto(
    Guid Id,
    string Method,
    decimal Amount,
    Guid? CustomerAdvanceId
);

public sealed record SalesReturnListDto(
    Guid Id,
    string ReturnNumber,
    Guid SalesInvoiceId,
    Guid CustomerId,
    string Status,
    int LineCount,
    decimal GrandTotal,
    DateTime CreatedAt,
    // ADR-053 — identificación comercial y fiscal del listado (ampliación aditiva aprobada):
    // secuencial SRI de la NC (null en borrador), factura de origen y su cliente, y estado real del
    // documento electrónico ("None" sin documento), resueltos en lote por página.
    string? CreditNoteDocumentNumber,
    string InvoiceNumber,
    string CustomerName,
    string CustomerTaxId,
    string ElectronicStatus
);
