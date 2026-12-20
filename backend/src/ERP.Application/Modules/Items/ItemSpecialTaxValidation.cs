using ERP.Application.Common.Services;
using ERP.Domain.Modules.Purchases;

namespace ERP.Application.Items;

/// <summary>
/// ADR-032 / ADR-053 §18 — impuestos especiales del ítem (ICE e IRBPNR), única fuente de verdad
/// (<c>ItemSpecialTaxConfiguration</c>). Cada código indicado debe existir activo en su catálogo SRI
/// oficial y habilitar cálculo operativo; nada se asume ni se convierte en cero. Sin código = el
/// ítem no está gravado con ese impuesto. Una tarifa ya configurada en el ítem que no cambia se
/// conserva tal cual (configuración histórica): no se valida de nuevo ni se modifica automáticamente.
/// </summary>
internal static class ItemSpecialTaxValidation
{
    public static async Task<(IReadOnlyList<(string SriTaxCategoryCode, string TaxCatalogCode)> Configurations, string? Error)>
        ResolveAsync(
            ISriTaxResolver tax,
            string? iceCode,
            string? irbpnrCode,
            CancellationToken ct,
            IReadOnlyDictionary<string, string>? current = null
        )
    {
        var configurations = new List<(string, string)>();
        bool Unchanged(string category, string code) =>
            current is not null && current.TryGetValue(category, out var kept) && kept == code;
        if (!string.IsNullOrWhiteSpace(iceCode) && Unchanged(SriTaxCategoryCodes.Ice, iceCode.Trim()))
            configurations.Add((SriTaxCategoryCodes.Ice, iceCode.Trim()));
        else if (!string.IsNullOrWhiteSpace(iceCode))
        {
            var ice = await tax.GetIceCatalogEntryAsync(iceCode.Trim(), ct);
            var error = ice is null
                ? $"El ICE '{iceCode.Trim()}' no existe o no está activo en el catálogo SRI."
                : ice.OperationalError("ICE");
            if (error is not null)
                return ([], error);
            configurations.Add((SriTaxCategoryCodes.Ice, iceCode.Trim()));
        }
        if (!string.IsNullOrWhiteSpace(irbpnrCode) && Unchanged(SriTaxCategoryCodes.Irbpnr, irbpnrCode.Trim()))
            configurations.Add((SriTaxCategoryCodes.Irbpnr, irbpnrCode.Trim()));
        else if (!string.IsNullOrWhiteSpace(irbpnrCode))
        {
            var irbpnr = await tax.GetIrbpnrCatalogEntryAsync(irbpnrCode.Trim(), ct);
            var error = irbpnr is null
                ? $"El IRBPNR '{irbpnrCode.Trim()}' no existe o no está activo en el catálogo SRI."
                : irbpnr.OperationalError("IRBPNR");
            if (error is not null)
                return ([], error);
            configurations.Add((SriTaxCategoryCodes.Irbpnr, irbpnrCode.Trim()));
        }
        return (configurations, null);
    }
}
