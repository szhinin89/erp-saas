using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Application.Modules.Sales;

internal static class SalesReturnMapper
{
    public static SalesReturnDto ToDto(SalesReturn r)
    {
        // ADR-053 — importes monetarios de las líneas: proyección declarada de la Nota de Crédito.
        var declared = r.FiscalDocument();
        return new(
            r.Id,
            r.SalesInvoiceId,
            r.CustomerId,
            r.ReturnNumber,
            r.Reason,
            r.Status.ToString(),
            r.Subtotal,
            r.TotalVat,
            r.TotalIce,
            r.TotalDiscount,
            r.GrandTotal,
            r.Lines
                .Select(l => MapDetail(l, declared.Lines.Single(d => d.LineNumber == r.FiscalLineNumber(l))))
                .ToList(),
            r.RefundAllocations.Select(MapAllocation).ToList(),
            r.CreatedAt,
            r.UpdatedAt,
            r.TotalIrbpnr
        );
    }

    public static SalesReturnListDto ToListDto(
        SalesReturn r,
        string invoiceNumber,
        string customerName,
        string customerTaxId,
        string electronicStatus
    ) =>
        new(
            r.Id,
            r.ReturnNumber,
            r.SalesInvoiceId,
            r.CustomerId,
            r.Status.ToString(),
            r.Lines.Count,
            r.GrandTotal,
            r.CreatedAt,
            r.CreditNoteDocumentNumber,
            invoiceNumber,
            customerName,
            customerTaxId,
            electronicStatus
        );

    private static SalesReturnDetailDto MapDetail(SalesReturnDetail d, FiscalLineResult declared) =>
        new(
            d.Id,
            d.OriginalInvoiceDetailId,
            d.ItemId,
            d.Description,
            d.SnapshotSku,
            d.SnapshotItemName,
            d.WarehouseId,
            d.UomCode,
            d.Quantity,
            d.UnitPrice,
            d.DiscountPct,
            declared.DiscountAmount,
            d.VatCode,
            d.VatRate,
            DeclaredTax(declared, SriTaxCategoryCodes.Vat),
            d.IceCode,
            d.IceRate,
            DeclaredTax(declared, SriTaxCategoryCodes.Ice),
            declared.GrossAmount,
            declared.TaxableBase,
            declared.Total,
            d.IsFrozen,
            d.PackagingLevelId,
            d.BaseUomCode,
            d.ConversionFactor,
            d.QuantityInBaseUom
        );

    private static decimal DeclaredTax(FiscalLineResult declared, string taxCode) =>
        declared.Taxes.Where(t => t.TaxCode == taxCode).Sum(t => t.Amount);

    private static SalesReturnRefundAllocationDto MapAllocation(SalesReturnRefundAllocation a) =>
        new(a.Id, a.Method.ToString(), a.Amount);
}
