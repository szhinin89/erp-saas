using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Application.Common.Services;

/// <summary>
/// Regla única de operabilidad de una tarifa de impuesto especial del catálogo SRI (ICE/IRBPNR):
/// la comparten la configuración tributaria del ítem (al guardarla) y la línea de venta (al
/// aplicarla), para que una configuración aceptada sea siempre calculable (ADR-032, ADR-053).
/// </summary>
internal static class SriTaxCatalogEntryRules
{
    /// <summary>
    /// Error de configuración del catálogo oficial: tipo de cálculo sin cálculo operativo (mixto) o
    /// ausencia del valor que su tipo exige (porcentaje o valor unitario). null = operable.
    /// </summary>
    public static string? OperationalError(this SriTaxCatalogEntry entry, string taxName) =>
        entry.CalculationType switch
        {
            SriTaxCalculationType.Percentage when entry.Percentage is null =>
                $"El {taxName} '{entry.Code}' no tiene porcentaje en el catálogo SRI.",
            SriTaxCalculationType.Specific when entry.UnitValue is null =>
                $"El {taxName} '{entry.Code}' no tiene valor unitario en el catálogo SRI.",
            SriTaxCalculationType.Percentage or SriTaxCalculationType.Specific => null,
            _ => $"El {taxName} '{entry.Code}' no habilita cálculo operativo ({entry.CalculationType}).",
        };
}
