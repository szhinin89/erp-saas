using ERP.Application.Common;

namespace ERP.Application.Modules.Purchases.DTOs;

public sealed class PurchaseItemContextDto
{
    // ── ITEM DATA ────────────────────────────────────────────────
    public Guid ItemId { get; init; }
    public string Sku { get; init; } = default!;
    public string ShortName { get; init; } = default!;
    public string Description { get; init; } = default!;
    public string BaseUomCode { get; init; } = default!;
    public bool ParticipatesInInventory { get; init; }
    public IReadOnlyList<PurchaseItemPackagingLevelDto> PackagingLevels { get; init; } = [];
    public string? SupplierCode { get; init; }

    // ── STOCK (SSOT) ─────────────────────────────────────────────
    public ExactDecimal CurrentStock { get; init; }
    public ExactDecimal AvailableStock { get; init; }
    public ExactDecimal ReservedStock { get; init; }

    // ── COSTS (SSOT INVENTORY) ───────────────────────────────────
    public decimal AverageCost { get; init; }
    public decimal LastPurchaseCost { get; init; }

    // ── PRICING (SALES SIDE) ─────────────────────────────────────
    public decimal Pvp { get; init; }
    public decimal PreviousPrice { get; init; }
    public decimal MaxDiscountPercent { get; init; }

    // ── TAXES ─────────────────────────────────────────────────────
    public string? PurchaseVatCode { get; init; }
    public decimal VatPercent { get; init; }
    public string? ExciseTaxCode { get; init; }
    public decimal IcePercent { get; init; }
    public bool HasVat { get; init; }
    public bool HasIce { get; init; }

    // ── CALCULATED VALUES ────────────────────────────────────────
    public decimal CostMargin { get; init; }
    public decimal CostMarginPercent { get; init; }
}

public sealed record PurchaseItemPackagingLevelDto(
    Guid Id,
    string Name,
    decimal BaseQuantity,
    string UomCode,
    bool IsBaseUnit,
    bool IsPurchaseDefault
);
