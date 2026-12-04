using ERP.Application.Common.Services;
using ERP.Domain.Common;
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
/// Importes e impuestos del pedido completo con las reglas de la factura (ADR-053): arma las líneas
/// de factura <b>transitorias</b> del pedido (nunca se adjuntan ni se persisten), les aplica el
/// resolutor oficial y calcula el documento entero con <see cref="SalesInvoiceDetail.CalculateDocument"/>,
/// en el mismo orden de líneas que el borrador de factura generado desde el pedido. No contiene
/// fórmulas propias.
/// </summary>
internal static class SalesOrderTaxCalculator
{
    public static async Task<(IReadOnlyList<SalesOrderLineAmounts>? Amounts, string? Error)> CalculateAsync(
        IReadOnlyList<SalesOrderTaxRequest> requests,
        ISriTaxResolver taxes,
        FiscalOperationalScale scale,
        CancellationToken ct
    )
    {
        var lines = new List<SalesInvoiceDetail>(requests.Count);
        foreach (var request in requests)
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
            lines.Add(line);
        }

        SalesInvoiceDetail.CalculateDocument(lines, scale);
        return (lines.Select(AmountsOf).ToList(), null);
    }

    /// <summary>
    /// Importes de una línea ya calculada, en la forma que registra el pedido. Única proyección,
    /// usada también para comparar el borrador de factura con el pedido (DT-2).
    /// </summary>
    public static SalesOrderLineAmounts AmountsOf(SalesInvoiceDetail line) =>
        new(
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
                .ToList(),
            line.QuantityInBaseUom
        );
}
