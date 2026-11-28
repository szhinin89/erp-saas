using ERP.Application.Common.Services;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// Configuración Tributaria CLOSED (ADR-032): ICE e IRBPNR se aplican solo si el ítem tiene la
/// configuración activa <b>y</b> la empresa es responsable de aplicarlos en ventas.
/// </summary>
internal static class SalesItemSpecialTaxCodes
{
    public static (string? IceCode, string? IrbpnrCode) Resolve(
        Item item,
        IReadOnlyCollection<string> companyResponsibleCodes
    ) =>
        (
            Applicable(item, companyResponsibleCodes, SriTaxCategoryCodes.Ice),
            Applicable(item, companyResponsibleCodes, SriTaxCategoryCodes.Irbpnr)
        );

    private static string? Applicable(
        Item item,
        IReadOnlyCollection<string> companyResponsibleCodes,
        string category
    )
    {
        var config = item.SpecialTaxConfigurations.FirstOrDefault(c =>
            c.IsActive && c.SriTaxCategoryCode == category
        );
        return config is not null && companyResponsibleCodes.Contains(category)
            ? config.TaxCatalogCode
            : null;
    }
}

/// <summary>
/// Resuelve en el catálogo SRI y escribe en la línea sus impuestos (IVA, ICE e IRBPNR). Única
/// implementación, compartida por el borrador de factura y la Orden de Pedido.
/// </summary>
internal static class SalesLineTaxResolver
{
    /// <summary>
    /// TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1) — <paramref name="irbpnrCatalogCode"/> ya
    /// viene decidido por <see cref="SalesItemSpecialTaxCodes"/> (ItemSpecialTaxConfiguration del ítem AND
    /// CompanySpecialTaxResponsibility de la empresa); este helper solo resuelve el catálogo SRI y
    /// escribe el snapshot — nunca decide si aplica.
    /// </summary>
    public static async Task<string?> ResolveTaxesAsync(
        SalesInvoiceDetail line,
        ISriTaxResolver tax,
        string? irbpnrCatalogCode,
        CancellationToken ct
    )
    {
        var vatResult = await tax.GetVatRateWithNameAsync(line.VatCode, ct);
        if (vatResult is null)
            return $"Código IVA '{line.VatCode}' no encontrado o inactivo.";

        decimal iceRate = 0;
        string? iceName = null;
        var iceCalculationType = SriTaxCalculationType.Percentage;
        decimal? iceExactAmount = null;
        if (!string.IsNullOrWhiteSpace(line.IceCode))
        {
            // Paridad con Compras (PurchaseDraftUseCases.TaxHelper) — usa el catálogo completo (no
            // el legacy GetIceRateWithNameAsync, que exige Percentage) para soportar también ICE
            // "específico" en Ventas (ADR-032 §3.3, cierra el gap detectado en la auditoría previa).
            var iceEntry = await tax.GetIceCatalogEntryAsync(line.IceCode, ct);
            if (iceEntry is null)
                return $"Código ICE '{line.IceCode}' no encontrado o inactivo.";
            iceName = iceEntry.Name;
            iceCalculationType = iceEntry.CalculationType;
            if (iceEntry.CalculationType == SriTaxCalculationType.Specific)
                iceExactAmount = Math.Round(
                    (iceEntry.UnitValue ?? 0m) * line.QuantityInBaseUom,
                    ERP.Domain.Common.FiscalPrecision.TaxAmount,
                    MidpointRounding.AwayFromZero
                );
            else
                iceRate = iceEntry.Percentage ?? 0m;
        }

        line.ApplyTaxes(
            line.VatCode,
            vatResult.Rate,
            vatResult.Name,
            line.IceCode,
            iceRate,
            iceName,
            iceCalculationType,
            iceExactAmount
        );

        // IRBPNR no tiene campos escalares legacy — vive únicamente en Taxes, fijado vía
        // ReplaceTaxes (nunca toca la fila de VAT/ICE que ApplyTaxes acaba de sincronizar).
        if (!string.IsNullOrWhiteSpace(irbpnrCatalogCode))
        {
            var irbpnrEntry = await tax.GetIrbpnrCatalogEntryAsync(irbpnrCatalogCode, ct);
            if (irbpnrEntry is null)
                return $"Código IRBPNR '{irbpnrCatalogCode}' no encontrado o inactivo.";

            var irbpnrAmount =
                irbpnrEntry.CalculationType == SriTaxCalculationType.Specific
                    ? Math.Round(
                        (irbpnrEntry.UnitValue ?? 0m) * line.QuantityInBaseUom,
                        ERP.Domain.Common.FiscalPrecision.TaxAmount,
                        MidpointRounding.AwayFromZero
                    )
                    : Math.Round(
                        line.TaxableBase * (irbpnrEntry.Percentage ?? 0m) / 100m,
                        ERP.Domain.Common.FiscalPrecision.TaxAmount,
                        MidpointRounding.AwayFromZero
                    );

            line.ReplaceTaxes([
                ERP.Domain.Modules.Sales.Entities.SalesInvoiceDetailTax.Create(
                    line.Id,
                    line.TenantId,
                    SriTaxCategoryCodes.Irbpnr,
                    irbpnrCatalogCode,
                    irbpnrEntry.Name,
                    irbpnrEntry.Percentage ?? irbpnrEntry.UnitValue,
                    irbpnrEntry.CalculationType,
                    line.TaxableBase,
                    irbpnrAmount,
                    SalesTaxSource.Calculated
                ),
            ]);
        }

        return null;
    }
}
