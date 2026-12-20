using ERP.Application.Common;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;

namespace ERP.Application.Items.Commercial;

/// <summary>Producto, variante y presentación elegidos. Null en variante = variante predeterminada; en presentación = unidad base.</summary>
public sealed record ItemSelectionReference(Guid ItemId, Guid? VariantId, Guid? PackagingLevelId);

/// <summary>Barcode tal como está registrado en Ítems: valor sin normalizar y código del catálogo <c>barcode_types</c>.</summary>
public sealed record ItemRegisteredBarcode(string Value, string TypeCode);

/// <summary>
/// Identidad comercial de una selección válida. <paramref name="Barcode"/> es null cuando no existe un barcode
/// utilizable para la presentación elegida; <paramref name="BarcodeIssue"/> explica el motivo.
/// </summary>
public sealed record ItemCommercialIdentity(
    Guid ItemId,
    Guid VariantId,
    Guid? PackagingLevelId,
    string Name,
    string Sku,
    string? Brand,
    string? PresentationName,
    decimal BaseQuantity,
    ItemRegisteredBarcode? Barcode,
    string? BarcodeIssue
);

/// <summary>Exactamente uno de los dos valores; el error es un rechazo explícito de la selección.</summary>
public sealed record ItemCommercialIdentityResult(ItemCommercialIdentity? Identity, string? Error);

/// <summary>
/// Fachada de lectura de Ítems para consumidores autorizados (Labels). Resuelve en lote, con el alcance
/// tenant/empresa del repositorio, y devuelve un resultado por referencia en el mismo orden. No escribe.
/// </summary>
public interface IItemCommercialIdentityReader
{
    Task<IReadOnlyList<ItemCommercialIdentityResult>> ReadAsync(
        IReadOnlyList<ItemSelectionReference> references,
        bool includeBrand,
        CancellationToken ct
    );
}

internal sealed class ItemCommercialIdentityReader(
    IItemRepository items,
    IItemCatalogRepository catalog,
    ICurrentTenant tenant
) : IItemCommercialIdentityReader
{
    internal const string NotFound = "El producto no existe en la empresa.";

    public async Task<IReadOnlyList<ItemCommercialIdentityResult>> ReadAsync(
        IReadOnlyList<ItemSelectionReference> references,
        bool includeBrand,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(references);
        ct.ThrowIfCancellationRequested();
        if (references.Count == 0)
            return [];
        var loaded = (
            await items.GetByIdsWithCommercialIdentityAsync(
                references.Select(r => r.ItemId).Distinct().ToArray(),
                tenant.TenantId,
                ct
            )
        ).ToDictionary(i => i.Id);
        var brands = includeBrand && loaded.Values.Any(i => i.BrandId.HasValue)
            ? (await catalog.GetBrandsAsync(tenant.TenantId, ct)).ToDictionary(b => b.Id)
            : [];
        return references
            .Select(r => loaded.TryGetValue(r.ItemId, out var item)
                ? Resolve(item, r, includeBrand ? BrandName(item, brands) : null)
                : new ItemCommercialIdentityResult(null, NotFound))
            .ToArray();
    }

    /// <summary>La marca sistema «No aplica» significa ausencia de marca, no un texto a imprimir.</summary>
    private static string? BrandName(Item item, Dictionary<Guid, Brand> brands) =>
        item.BrandId is { } id && brands.TryGetValue(id, out var brand) && brand.Code != Brand.NoAplicaCode
            ? brand.Name
            : null;

    private static ItemCommercialIdentityResult Resolve(Item item, ItemSelectionReference reference, string? brand)
    {
        if (!item.IsActive)
            return new(null, "El producto está inactivo.");
        var variant = reference.VariantId is { } variantId
            ? item.Variants.FirstOrDefault(v => v.Id == variantId && v.IsActive)
            : item.Variants.FirstOrDefault(v => v.IsDefault && v.IsActive);
        if (variant is null)
            return new(null, reference.VariantId.HasValue
                ? "La variante no pertenece al producto o está inactiva."
                : "El producto no tiene una variante predeterminada activa.");
        ItemPackagingLevel? packaging = null;
        if (reference.PackagingLevelId is { } packagingId)
        {
            packaging = item.PackagingLevels.FirstOrDefault(p => p.Id == packagingId && p.IsActive);
            if (packaging is null)
                return new(null, "La presentación no pertenece al producto o está inactiva.");
        }
        var presentationName = packaging?.Name
            ?? item.PackagingLevels.FirstOrDefault(p => p.IsBaseUnit && p.IsActive)?.Name;
        var (barcode, issue) = packaging is { IsBaseUnit: false }
            ? PresentationBarcode(packaging)
            : UnitBarcode(variant);
        return new(new(item.Id, variant.Id, packaging?.Id, item.Code.ShortName, variant.SKU, brand,
            presentationName, packaging?.BaseQuantity ?? 1m, barcode, issue), null);
    }

    /// <summary>
    /// Barcode de la unidad: el principal activo de la variante o, sin principal, su único barcode activo.
    /// Varios candidatos sin principal son ambiguos: nunca se elige uno arbitrariamente.
    /// </summary>
    private static (ItemRegisteredBarcode?, string?) UnitBarcode(ItemVariant variant)
    {
        var active = variant.Barcodes.Where(b => b.IsActive).ToArray();
        var chosen = active.FirstOrDefault(b => b.IsPrimary) ?? (active.Length == 1 ? active[0] : null);
        if (chosen is not null)
            return (new(chosen.Code, chosen.BarcodeType), null);
        return (null, active.Length == 0
            ? "La variante no tiene código de barras activo."
            : "La variante tiene varios códigos de barras activos y ninguno principal.");
    }

    /// <summary>
    /// Una presentación nunca usa el barcode de la unidad. Ítems registra su código sin tipo de catálogo:
    /// la simbología no se infiere, por lo que ese código no es utilizable para etiquetas.
    /// </summary>
    private static (ItemRegisteredBarcode?, string?) PresentationBarcode(ItemPackagingLevel packaging) =>
        (null, string.IsNullOrWhiteSpace(packaging.Barcode)
            ? "La presentación no tiene código de barras registrado."
            : "El código de barras de la presentación no tiene tipo registrado en Ítems.");
}
