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
        Resolve(
            Configured(item, SriTaxCategoryCodes.Ice),
            Configured(item, SriTaxCategoryCodes.Irbpnr),
            companyResponsibleCodes
        );

    /// <summary>
    /// Misma regla para una configuración aún no guardada (la que el usuario está editando): cada
    /// impuesto configurado se aplica solo si la empresa es responsable de él en ventas.
    /// </summary>
    public static (string? IceCode, string? IrbpnrCode) Resolve(
        string? configuredIceCode,
        string? configuredIrbpnrCode,
        IReadOnlyCollection<string> companyResponsibleCodes
    ) =>
        (
            Applicable(configuredIceCode, SriTaxCategoryCodes.Ice, companyResponsibleCodes),
            Applicable(configuredIrbpnrCode, SriTaxCategoryCodes.Irbpnr, companyResponsibleCodes)
        );

    private static string? Configured(Item item, string category) =>
        item.SpecialTaxConfigurations.FirstOrDefault(c => c.IsActive && c.SriTaxCategoryCode == category)
            ?.TaxCatalogCode;

    private static string? Applicable(
        string? configuredCode,
        string category,
        IReadOnlyCollection<string> companyResponsibleCodes
    ) =>
        !string.IsNullOrWhiteSpace(configuredCode) && companyResponsibleCodes.Contains(category)
            ? configuredCode.Trim()
            : null;
}

/// <summary>
/// Resuelve en el catálogo SRI la configuración tributaria de una línea (IVA, ICE e IRBPNR) y la
/// aplica a la línea. Única implementación, compartida por el borrador de factura, su emisión y la
/// Orden de Pedido; no calcula importes (ADR-053).
/// </summary>
internal static class SalesLineTaxResolver
{
    /// <summary>
    /// TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1) — <paramref name="irbpnrCatalogCode"/> ya
    /// viene decidido por <see cref="SalesItemSpecialTaxCodes"/> (ItemSpecialTaxConfiguration del ítem AND
    /// CompanySpecialTaxResponsibility de la empresa); este helper solo resuelve el catálogo SRI y
    /// aplica a la línea su configuración tributaria — nunca decide si aplica ni calcula importes
    /// (ADR-053: los calcula el documento completo). Un dato de catálogo ausente o un tipo de cálculo
    /// sin cálculo operativo es un error de configuración (sin valores de respaldo).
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

        decimal icePercentage = 0;
        decimal? iceUnitValue = null;
        string? iceName = null;
        var iceCalculationType = SriTaxCalculationType.Percentage;
        if (!string.IsNullOrWhiteSpace(line.IceCode))
        {
            // Paridad con Compras (PurchaseDraftUseCases.TaxHelper) — usa el catálogo completo (no
            // el legacy GetIceRateWithNameAsync, que exige Percentage) para soportar también ICE
            // "específico" en Ventas (ADR-032 §3.3).
            var iceEntry = await tax.GetIceCatalogEntryAsync(line.IceCode, ct);
            if (iceEntry is null)
                return $"Código ICE '{line.IceCode}' no encontrado o inactivo.";
            var iceError = iceEntry.OperationalError("ICE");
            if (iceError is not null)
                return iceError;
            iceName = iceEntry.Name;
            iceCalculationType = iceEntry.CalculationType;
            if (iceEntry.CalculationType == SriTaxCalculationType.Specific)
                iceUnitValue = iceEntry.UnitValue;
            else
                icePercentage = iceEntry.Percentage!.Value;
        }

        line.ApplyTaxes(
            line.VatCode,
            vatResult.Rate,
            vatResult.Name,
            line.IceCode,
            icePercentage,
            iceName,
            iceCalculationType,
            iceUnitValue
        );

        if (string.IsNullOrWhiteSpace(irbpnrCatalogCode))
        {
            line.ApplyIrbpnr(null, null, SriTaxCalculationType.Percentage, null);
            return null;
        }

        var irbpnrEntry = await tax.GetIrbpnrCatalogEntryAsync(irbpnrCatalogCode, ct);
        if (irbpnrEntry is null)
            return $"Código IRBPNR '{irbpnrCatalogCode}' no encontrado o inactivo.";
        var irbpnrError = irbpnrEntry.OperationalError("IRBPNR");
        if (irbpnrError is not null)
            return irbpnrError;
        line.ApplyIrbpnr(
            irbpnrCatalogCode,
            irbpnrEntry.Name,
            irbpnrEntry.CalculationType,
            irbpnrEntry.CalculationType == SriTaxCalculationType.Specific
                ? irbpnrEntry.UnitValue
                : irbpnrEntry.Percentage
        );
        return null;
    }

}
