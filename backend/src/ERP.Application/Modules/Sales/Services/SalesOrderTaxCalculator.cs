using ERP.Application.Common.Services;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Application.Modules.Sales.Services;

internal sealed record SalesOrderTaxRequest(
    Guid TenantId,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    string VatCode,
    string? IceCode,
    string? IrbpnrCode,
    SalesLinePackagingSnapshot Packaging,
    decimal ConversionFactor,
    int QuantityDecimals
);

/// <summary>
/// Importes e impuestos de una línea de pedido con las reglas de la factura: arma una línea de
/// factura <b>transitoria</b> (nunca se adjunta ni se persiste), le aplica el resolutor oficial y
/// copia el resultado. No contiene fórmulas propias.
/// </summary>
internal static class SalesOrderTaxCalculator
{
    public static async Task<(SalesOrderLineAmounts? Amounts, string? Error)> CalculateAsync(
        SalesOrderTaxRequest request,
        ISriTaxResolver taxes,
        CancellationToken ct
    )
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            request.TenantId,
            request.Description,
            request.Quantity,
            request.UnitPrice,
            request.VatCode,
            request.Packaging.UomCode,
            request.ItemId,
            discountPct: request.DiscountPct,
            iceCode: request.IceCode,
            conversionFactor: request.ConversionFactor,
            baseUomCode: request.Packaging.BaseUomCode,
            packagingLevelId: request.Packaging.PackagingLevelId,
            quantityDecimals: request.QuantityDecimals
        );
        var error = await SalesLineTaxResolver.ResolveTaxesAsync(
            line,
            taxes,
            request.IrbpnrCode,
            ct
        );
        if (error is not null)
            return (null, error);

        return (
            new SalesOrderLineAmounts(
                line.DiscountAmount,
                line.TaxableBase,
                line.TaxInclusiveTotal,
                line
                    .Taxes.OrderBy(t => t.TaxCode, StringComparer.Ordinal)
                    .Select(t => new SalesOrderTaxData(
                        t.TaxCode,
                        t.TaxRateCode,
                        t.TaxName,
                        t.Rate,
                        t.CalculationType,
                        t.TaxableBase,
                        t.TaxAmount
                    ))
                    .ToList()
            ),
            null
        );
    }
}
