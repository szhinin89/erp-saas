using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Models;

namespace ERP.Domain.Modules.Items.Interfaces;

/// <summary>All reads/writes are scoped to Tenant + authenticated Company; absent company context fails closed.</summary>
public interface IItemRepository
{
    /// <summary>Requires an open transaction. Locks the scoped item before loading fresh images.
    /// Rejects pretracked item/images to prevent decisions from stale tracked state.</summary>
    Task<Item?> GetWithImagesForUpdateAsync(Guid id, Guid tenantId, CancellationToken cancellationToken = default);

    Task<ItemCodeOwner?> FindCodeOwnerAsync(ItemCodeLookup lookup, Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloquea la fila del ítem (<c>FOR UPDATE</c>) dentro del tenant y la empresa actuales hasta el fin de
    /// la transacción abierta. Serializa las mutaciones que comparten invariantes entre entidades del ítem
    /// (presentaciones, asignaciones a listas, precios por presentación): debe invocarse antes de cargar
    /// los datos que se validan. False si el ítem no existe en la empresa.
    /// </summary>
    Task<bool> LockForUpdateAsync(Guid id, Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Carga completa con variantes, imágenes, conversiones, sustitutos y empaques.</summary>
    Task<Item?> GetByIdAsync(Guid id, Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Carga ligera: solo propiedades escalares (sin colecciones).</summary>
    Task<Item?> GetByIdLightAsync(
        Guid id,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Carga ligera + únicamente la colección SpecialTaxConfigurations (ICE/IRBPNR) — para
    /// consumidores que solo necesitan datos escalares del ítem (código, config de venta/tax)
    /// más esa colección puntual, sin pagar el costo de las 7 colecciones que carga
    /// <see cref="GetByIdAsync"/> (Variants+Attributes/Barcodes, Images, UnitConversions,
    /// Substitutes, PackagingLevels, SupplierCodes). Un único Include: nunca dispara el warning
    /// de EF Core "multiple collection navigation" (SALES-ITEM-PRICING-EF-MULTIPLE-COLLECTION-
    /// WARNING-01).
    /// </summary>
    Task<Item?> GetByIdWithSpecialTaxConfigurationsAsync(
        Guid id,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Presentaciones e impuestos para pricing de venta.</summary>
    Task<Item?> GetByIdForSalesPricingAsync(Guid id, Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Carga ligera en batch (una sola query, sin N+1) — para read-models que necesitan varios ítems por Id.</summary>
    Task<IReadOnlyList<Item>> GetByIdsLightAsync(
        IReadOnlyCollection<Guid> ids,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// ADR-053 etapa 7 — carga en batch con <c>SpecialTaxConfigurations</c> (ICE/IRBPNR), para
    /// resolver la configuración tributaria de venta igual que la factura (una sola query).
    /// </summary>
    Task<IReadOnlyList<Item>> GetByIdsWithSpecialTaxConfigurationsAsync(
        IReadOnlyCollection<Guid> ids,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Identidad comercial en batch, solo lectura y sin seguimiento: variantes con sus barcodes,
    /// presentaciones e impuestos especiales (ICE/IRBPNR). Una consulta por colección, nunca por ítem.
    /// </summary>
    Task<IReadOnlyList<Item>> GetByIdsWithCommercialIdentityAsync(
        IReadOnlyCollection<Guid> ids,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    Task<Item?> GetBySkuAsync(
        string sku,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    Task<bool> ExistsBySkuAsync(
        string sku,
        Guid tenantId,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Código de barras único por tenant + company (todo el catálogo, no solo el ítem actual).</summary>
    Task<bool> BarcodeExistsAsync(
        string code,
        Guid tenantId,
        Guid companyId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Código de proveedor único por (tenant, company, supplier) en todo el catálogo.</summary>
    Task<bool> SupplierCodeExistsAsync(
        Guid supplierId,
        string code,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>SKU de variante único por tenant + company (todo el catálogo, no solo el ítem actual).</summary>
    Task<bool> VariantSkuExistsAsync(
        string sku,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Resuelve el código de proveedor de un ítem para un proveedor específico (Fase 8).
    /// Prefiere el marcado como principal si existen varios; null si el ítem no tiene
    /// ningún código registrado para ese proveedor.
    /// </summary>
    Task<string?> GetSupplierCodeAsync(
        Guid itemId,
        Guid supplierId,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Resuelve el código del proveedor con su presentación logística opcional. Aditivo al lookup
    /// histórico que solo devuelve ItemId.
    /// </summary>
    Task<ItemSupplierCodeMatch?> GetSupplierCodeMatchAsync(
        Guid supplierId,
        string code,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    Task<bool> PackagingLevelBelongsToItemAsync(
        Guid itemId,
        Guid packagingLevelId,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    Task UpdateSupplierCodePackagingLevelAsync(
        Guid itemId,
        Guid supplierId,
        string code,
        Guid? packagingLevelId,
        Guid tenantId,
        Guid updatedBy,
        CancellationToken cancellationToken = default
    );

    Task<(IReadOnlyList<Item> Items, int TotalCount)> GetPageAsync(
        Guid tenantId,
        ItemReportFilter filter,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<Item>> GetAllActiveAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    Task<Item?> ResolveByAnyCodeAsync(
        string code,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Item Matching (Purchase Reception): resuelve el ítem que ya tiene un código de proveedor
    /// exacto registrado para (supplierId, code). Null si no hay ninguno activo.
    /// </summary>
    Task<Guid?> FindItemIdBySupplierCodeAsync(
        Guid supplierId,
        string code,
        Guid tenantId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Item Matching (Purchase Reception): candidatos por similitud de texto (pg_trgm) contra
    /// SKU/nombre corto/descripción, ordenados por score descendente. Solo activos.
    /// </summary>
    Task<IReadOnlyList<ItemSimilarityMatch>> SearchBySimilarityAsync(
        string text,
        Guid tenantId,
        int maxResults,
        double minScore,
        CancellationToken cancellationToken = default
    );

    Task AddAsync(Item item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Explicitly registers a new ItemVariant with the change tracker.
    /// Required because EF Core cannot detect entities added to private backing fields (List&lt;T&gt;).
    /// </summary>
    Task TrackVariantAsync(ItemVariant variant, CancellationToken cancellationToken = default);

    // ── Replace operations (bypass backing field limitation) ──────────────

    Task ReplaceImagesAsync(
        Guid itemId,
        IEnumerable<ItemImage> newImages,
        CancellationToken cancellationToken = default
    );
    Task ReplaceUnitConversionsAsync(
        Guid itemId,
        IEnumerable<ItemUnitConversion> newConversions,
        CancellationToken cancellationToken = default
    );
    Task ReplaceSubstitutesAsync(
        Guid itemId,
        IEnumerable<ItemSubstitute> newSubstitutes,
        CancellationToken cancellationToken = default
    );
    Task ReplacePackagingLevelsAsync(
        Guid itemId,
        IEnumerable<ItemPackagingLevel> newLevels,
        CancellationToken cancellationToken = default
    );

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
