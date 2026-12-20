using ERP.Application.Modules.Purchases.DTOs;
using ERP.Application.Modules.Purchases.PurchaseReception.DTOs;
using ERP.Domain.Modules.Purchases.Entities;

namespace ERP.Application.Modules.Purchases;

internal static class PurchaseMapper
{
    public static PurchaseInvoiceDto ToDto(
        PurchaseInvoice i,
        IReadOnlyDictionary<Guid, PurchaseDraftLineDto>? xmlSourceByReceptionLine = null,
        int? unitCostDecimals = null
    ) =>
        new(
            i.Id,
            i.SupplierId,
            i.SupplierName,
            i.SupplierTaxId,
            i.DocTypeCode,
            i.InvoiceNumber,
            i.IssueDate,
            i.AccessKey,
            i.AuthorizationNumber,
            i.AuthorizationDate,
            i.TaxSupportCode,
            i.SriPaymentMethodCode,
            i.SriPaymentMethodName,
            i.CurrencyCode,
            i.ExchangeRate,
            i.PurchaseOrderId,
            i.PurchaseOrderNumber,
            i.GlobalWarehouseId,
            i.PaymentTermId,
            i.PaymentTermName,
            i.PaymentTermInstallments,
            i.PaymentTermDaysBetween,
            i.CreditTermDays,
            i.DueDate,
            i.Notes,
            i.Status.ToString(),
            i.Subtotal,
            i.TotalDiscount,
            i.TotalIce,
            i.TotalVat,
            i.TotalTax,
            i.TotalFreight,
            i.TotalOtherCosts,
            i.GrandTotal,
            i.TotalIrbpnr,
            i.Lines.OrderBy(l => l.SortOrder)
                .Select(l => MapLine(l, FindXmlSource(l, xmlSourceByReceptionLine), unitCostDecimals))
                .ToList(),
            i.PaymentSchedules.OrderBy(s => s.InstallmentNumber).Select(MapSchedule).ToList(),
            i.CancelReason,
            i.CancelledAt,
            i.CancelledBy,
            i.CreatedAt,
            i.UpdatedAt,
            i.RetentionIntentApplies is { } applies
                ? new PurchaseRetentionIntentDraftDto(
                    applies,
                    i.RetentionIntentEmissionPointId,
                    i.RetentionIntentIssueDate
                )
                : null,
            i.CostDistributions.Select(MapCostDistribution).ToList()
        );

    private static PurchaseCostDistributionDto MapCostDistribution(PurchaseCostDistribution d) =>
        new(
            d.Id,
            d.CostType.ToString(),
            d.SourceInvoiceDetailId,
            d.Amount,
            d.Revision,
            d.Allocations.Select(a => new PurchaseCostDistributionAllocationDto(a.TargetInvoiceDetailId, a.Amount))
                .ToList()
        );

    private static PurchaseDraftLineDto? FindXmlSource(
        PurchaseInvoiceDetail line,
        IReadOnlyDictionary<Guid, PurchaseDraftLineDto>? xmlSourceByReceptionLine
    ) =>
        line.PurchaseReceptionLineId is { } receptionLineId
        && xmlSourceByReceptionLine is not null
        && xmlSourceByReceptionLine.TryGetValue(receptionLineId, out var source)
            ? source
            : null;

    public static PurchaseInvoiceDetailDto MapLine(
        PurchaseInvoiceDetail l,
        PurchaseDraftLineDto? xmlSource = null,
        int? unitCostDecimals = null
    ) =>
        new(
            l.Id,
            l.ItemId,
            l.Description,
            l.SnapshotSku,
            l.SnapshotItemName,
            l.SnapshotSupplierCode,
            l.PackagingLevelId,
            l.UomCode,
            l.BaseUomCode,
            l.ConversionFactor,
            l.QuantityInBaseUom,
            l.Quantity,
            l.UnitPrice,
            l.DiscountPct,
            l.DiscountAmount,
            l.FreightAllocated,
            l.OtherCostsAllocated,
            l.TotalLineCost,
            l.LandedUnitCost,
            l.TaxableBase,
            l.VatCode,
            l.VatRate,
            l.VatAmount,
            l.SnapshotVatName,
            l.IceCode,
            l.IceRate,
            l.IceAmount,
            l.SnapshotIceName,
            l.IrbpnrCode,
            l.IrbpnrRate,
            l.IrbpnrAmount,
            l.SnapshotIrbpnrName,
            l.Taxes.Select(MapTax).ToList(),
            l.TaxInclusiveTotal,
            l.SnapshotItemPvp,
            l.WarehouseId,
            l.SnapshotWarehouseCode,
            l.PurchaseOrderDetailId,
            l.OrderedQuantity,
            l.PurchaseReceptionLineId,
            l.Notes,
            l.SortOrder,
            xmlSource,
            l.XmlOriginPackagingLevelId,
            l.XmlOriginFactor,
            l.XmlAllocatedSubtotal,
            unitCostDecimals is int decimals ? l.AcquisitionCosts(decimals).LandedUnitCost : null
        );

    public static PurchasePaymentScheduleDto MapSchedule(PurchasePaymentSchedule s) =>
        new(s.Id, s.InstallmentNumber, s.DueDate, s.Amount, s.Notes);

    public static PurchaseInvoiceDetailTaxDto MapTax(PurchaseInvoiceDetailTax t) =>
        new(
            t.TaxCode,
            t.TaxRateCode,
            t.TaxName,
            t.Rate,
            t.CalculationType.ToString(),
            t.TaxableBase,
            t.TaxAmount,
            t.Source.ToString(),
            t.PurchaseReceptionLineTaxId
        );
}
