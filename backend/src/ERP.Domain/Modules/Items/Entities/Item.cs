using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Items.Events;
using ERP.Domain.Modules.Items.ValueObjects;

namespace ERP.Domain.Modules.Items.Entities;

/// <summary>
/// Aggregate Root del catálogo de ítems.
/// Scope: Tenant + Company; las sucursales comparten el catálogo de su empresa.
/// REGLA: SKU es inmutable. Stock y costo de inventario pertenecen a Inventory.
/// </summary>
public sealed class Item : MasterEntity, ITenantScopedEntity, ICompanyScopedEntity
{
    private readonly List<ItemVariant> _variants = new();
    private readonly List<ItemImage> _images = new();
    private readonly List<ItemUnitConversion> _unitConversions = new();
    private readonly List<ItemSubstitute> _substitutes = new();
    private readonly List<ItemPackagingLevel> _packagingLevels = new();
    private readonly List<ItemSupplierCode> _supplierCodes = new();
    private readonly List<ItemSpecialTaxConfiguration> _specialTaxConfigurations = new();

    // ── Identidad ─────────────────────────────────────────────────────────
    public Guid CompanyId { get; private set; }
    public ItemNature Nature { get; private set; }
    public bool ParticipatesInInventory => Nature == ItemNature.Product;
    public bool RequiresStockAvailability(bool companyControlEnabled) =>
        ParticipatesInInventory && companyControlEnabled && StockConfig.StockControlEnabled;

    public ItemCode Code { get; private set; } = null!;
    public Guid ItemTypeId { get; private set; }
    public string? Observations { get; private set; }

    // ── Clasificación ─────────────────────────────────────────────────────
    public Guid? CategoryNodeId { get; private set; }
    public Guid? BrandId { get; private set; }

    // ── Unidad base ───────────────────────────────────────────────────────
    public string DefaultUomCode { get; private set; } = null!;

    // ── Precio base (SSOT, Motor de Pricing v2) ──────────────────────────
    // Único dueño del precio base del ítem. Las PriceList/PricingRule transforman
    // este valor — nunca lo reemplazan como fuente de verdad. Null = sin precio
    // configurado (error de configuración para PricingResolver, no un valor a inventar).
    public decimal? BaseSalePrice { get; private set; }

    // ── Value Objects ─────────────────────────────────────────────────────
    public ItemTaxConfig TaxConfig { get; private set; } = null!;
    public ItemSaleConfig SaleConfig { get; private set; } = null!;
    public ItemStockConfig StockConfig { get; private set; } = null!;

    // ── Colecciones ───────────────────────────────────────────────────────
    public IReadOnlyList<ItemVariant> Variants => _variants.AsReadOnly();
    public IReadOnlyList<ItemImage> Images => _images.AsReadOnly();
    public IReadOnlyList<ItemUnitConversion> UnitConversions => _unitConversions.AsReadOnly();
    public IReadOnlyList<ItemSubstitute> Substitutes => _substitutes.AsReadOnly();
    public IReadOnlyList<ItemPackagingLevel> PackagingLevels => _packagingLevels.AsReadOnly();
    public IReadOnlyList<ItemSupplierCode> SupplierCodes => _supplierCodes.AsReadOnly();
    public IReadOnlyList<ItemSpecialTaxConfiguration> SpecialTaxConfigurations =>
        _specialTaxConfigurations.AsReadOnly();

    private Item() { }

    // ── Factory ───────────────────────────────────────────────────────────

    public static Item Create(
        Guid tenantId,
        string sku,
        string shortName,
        string description,
        Guid itemTypeId,
        string defaultUomCode,
        ItemTaxConfig taxConfig,
        ItemSaleConfig saleConfig,
        ItemStockConfig stockConfig,
        Guid createdBy,
        Guid? categoryNodeId = null,
        Guid? brandId = null,
        string? observations = null,
        decimal? baseSalePrice = null,
        Guid companyId = default,
        ItemNature nature = ItemNature.Product
    )
    {
        if (tenantId == Guid.Empty || companyId == Guid.Empty)
            throw new ArgumentException("Tenant y empresa son obligatorios para el ítem.");
        if (!Enum.IsDefined(nature))
            throw new ArgumentException("Naturaleza operativa inválida.", nameof(nature));
        if (nature == ItemNature.Service)
            stockConfig = ItemStockConfig.Create(stockControlEnabled: false, allowDecimalQty: stockConfig.AllowDecimalQty, allowDecimalSale: stockConfig.AllowDecimalSale);
        if (string.IsNullOrWhiteSpace(defaultUomCode))
            throw new ArgumentException(
                "La unidad de medida base es obligatoria.",
                nameof(defaultUomCode)
            );
        if (itemTypeId == Guid.Empty)
            throw new ArgumentException("El tipo de ítem es obligatorio.", nameof(itemTypeId));
        if (baseSalePrice.HasValue && baseSalePrice.Value < 0)
            throw new ArgumentException(
                "El precio base no puede ser negativo.",
                nameof(baseSalePrice)
            );

        var code = ItemCode.Create(sku, shortName, description);

        var item = new Item
        {
            TenantId = tenantId,
            CompanyId = companyId,
            Nature = nature,
            Code = code,
            ItemTypeId = itemTypeId,
            DefaultUomCode = defaultUomCode.Trim().ToUpperInvariant(),
            TaxConfig = taxConfig,
            SaleConfig = saleConfig,
            StockConfig = stockConfig,
            CategoryNodeId = categoryNodeId,
            BrandId = brandId,
            Observations = observations?.Trim(),
            BaseSalePrice = baseSalePrice,
        };

        item.SetCreated(createdBy);
        item.RaiseDomainEvent(new ItemCreatedEvent(item.Id, code.SKU, itemTypeId, tenantId));
        return item;
    }

    // ── Actualización ─────────────────────────────────────────────────────

    /// <summary>
    /// Punto único de auditoría "Item actualizado": <c>UpdateItemCommandHandler</c> siempre
    /// invoca este método exactamente una vez por edición completa, junto a los demás
    /// <c>Update*</c> — levantar el evento aquí evita múltiples filas de auditoría para una
    /// sola acción de "Guardar" (ver <see cref="ItemUpdatedEvent"/>).
    /// </summary>
    public void UpdateIdentity(
        string shortName,
        string description,
        string? observations,
        Guid updatedBy
    )
    {
        Code = ItemCode.Create(Code.SKU, shortName, description);
        Observations = observations?.Trim();
        SetUpdated(updatedBy);
        RaiseDomainEvent(new ItemUpdatedEvent(Id, TenantId));
    }

    /// <summary>
    /// El SKU es un atributo de negocio único pero editable — el identificador
    /// relacional real del agregado es Id (Guid), del cual dependen todas las
    /// relaciones (variantes, precios, barcodes, líneas de documentos). Editar
    /// el SKU no afecta el SKU ya asignado de variantes existentes (independiente).
    /// </summary>
    public void UpdateSku(string sku, Guid updatedBy)
    {
        Code = ItemCode.Create(sku, Code.ShortName, Code.Description);
        SetUpdated(updatedBy);
    }

    public void UpdateClassification(Guid? categoryNodeId, Guid? brandId, Guid updatedBy)
    {
        CategoryNodeId = categoryNodeId;
        BrandId = brandId;
        SetUpdated(updatedBy);
    }

    public void UpdateDefaultUom(string uomCode, Guid updatedBy)
    {
        if (string.IsNullOrWhiteSpace(uomCode))
            throw new ArgumentException(
                "La unidad de medida no puede estar vacía.",
                nameof(uomCode)
            );
        DefaultUomCode = uomCode.Trim().ToUpperInvariant();
        SetUpdated(updatedBy);
    }

    public void UpdateTaxConfig(ItemTaxConfig taxConfig, Guid updatedBy)
    {
        TaxConfig = taxConfig;
        SetUpdated(updatedBy);
    }

    public void UpdateSaleConfig(ItemSaleConfig saleConfig, Guid updatedBy)
    {
        SaleConfig = saleConfig;
        SetUpdated(updatedBy);
    }

    public void UpdateStockConfig(ItemStockConfig stockConfig, Guid updatedBy)
    {
        StockConfig = Nature == ItemNature.Service
            ? ItemStockConfig.Create(stockControlEnabled: false, allowDecimalQty: stockConfig.AllowDecimalQty, allowDecimalSale: stockConfig.AllowDecimalSale)
            : stockConfig;
        SetUpdated(updatedBy);
    }

    public void UpdateBaseSalePrice(decimal? baseSalePrice, Guid updatedBy)
    {
        if (baseSalePrice.HasValue && baseSalePrice.Value < 0)
            throw new ArgumentException(
                "El precio base no puede ser negativo.",
                nameof(baseSalePrice)
            );

        var oldPrice = BaseSalePrice;
        if (oldPrice == baseSalePrice)
            return; // Sin cambio real — no genera auditoría ni evento.

        BaseSalePrice = baseSalePrice;
        SetUpdated(updatedBy);
        RaiseDomainEvent(new ItemPriceChangedEvent(Id, TenantId, oldPrice, baseSalePrice));
    }

    // ── Variantes ─────────────────────────────────────────────────────────

    public string ResolveVariantSku(IReadOnlyList<(Guid AttributeDefinitionId, string Value)> axisAttributes,
        string? skuOverride) => skuOverride?.Trim() ?? (axisAttributes.Count > 0
            ? $"{Code.SKU}-{string.Join("-", axisAttributes.Select(a => a.Value.ToUpperInvariant()))}"
            : Code.SKU);

    public ItemVariant AddVariant(
        IReadOnlyList<(Guid AttributeDefinitionId, string Value)> axisAttributes,
        string? skuOverride,
        int sortOrder,
        Guid updatedBy
    )
    {
        var variantSku = ResolveVariantSku(axisAttributes, skuOverride);

        if (_variants.Any(v => v.IsActive && v.SKU == variantSku))
            throw new DomainRuleViolationException(
                $"Ya existe una variante con SKU '{variantSku}'."
            );

        // Validar unicidad de combinación de atributos de eje
        var newCombo = axisAttributes
            .OrderBy(a => a.AttributeDefinitionId)
            .Select(a => $"{a.AttributeDefinitionId}:{a.Value.ToUpperInvariant()}")
            .ToList();

        var duplicate = _variants.Any(v =>
            v.IsActive
            && v.Attributes.OrderBy(a => a.AttributeDefinitionId)
                .Select(a => $"{a.AttributeDefinitionId}:{a.Value.ToUpperInvariant()}")
                .SequenceEqual(newCombo)
        );

        if (duplicate)
            throw new DomainRuleViolationException(
                "Ya existe una variante con la misma combinación de atributos."
            );

        var isDefault = !_variants.Any(v => v.IsActive);
        var variant = ItemVariant.Create(
            Id,
            TenantId,
            variantSku,
            axisAttributes,
            isDefault,
            sortOrder,
            updatedBy
        );
        _variants.Add(variant);
        SetUpdated(updatedBy);
        RaiseDomainEvent(new ItemVariantAddedEvent(Id, variant.Id, variant.SKU, TenantId));
        return variant;
    }

    public void DisableVariant(Guid variantId, Guid updatedBy)
    {
        var variant =
            _variants.FirstOrDefault(v => v.Id == variantId)
            ?? throw new DomainRuleViolationException("Variante no encontrada.");

        variant.Disable(updatedBy);
        SetUpdated(updatedBy);
        RaiseDomainEvent(new ItemVariantDisabledEvent(Id, variantId, TenantId));
    }

    public void EnableVariant(Guid variantId, Guid updatedBy)
    {
        var variant =
            _variants.FirstOrDefault(v => v.Id == variantId)
            ?? throw new DomainRuleViolationException("Variante no encontrada.");

        variant.Enable(updatedBy);
        SetUpdated(updatedBy);
    }

    // ── Imágenes ──────────────────────────────────────────────────────────

    public void ReplaceImages(
        IEnumerable<(
            Guid StorageObjectId,
            string? AltText,
            bool IsMain,
            bool IsEcommerce,
            int SortOrder
        )> images,
        Guid updatedBy
    )
    {
        var list = images.ToList();
        if (list.Count(i => i.IsMain) > 1)
            throw new DomainRuleViolationException("Solo una imagen puede ser principal.");

        _images.Clear();
        foreach (var i in list.OrderBy(x => x.SortOrder))
            _images.Add(
                ItemImage.Create(
                    Id,
                    TenantId,
                    i.StorageObjectId,
                    i.AltText,
                    i.IsMain,
                    i.IsEcommerce,
                    i.SortOrder,
                    updatedBy
                )
            );

        SetUpdated(updatedBy);
    }

    // ── Conversiones de UOM ───────────────────────────────────────────────

    public void ReplaceUnitConversions(
        IEnumerable<(string FromUomCode, string ToUomCode, decimal Factor)> conversions,
        Guid updatedBy
    )
    {
        _unitConversions.Clear();
        foreach (var c in conversions)
            _unitConversions.Add(
                ItemUnitConversion.Create(
                    Id,
                    TenantId,
                    c.FromUomCode,
                    c.ToUomCode,
                    c.Factor,
                    updatedBy
                )
            );
        SetUpdated(updatedBy);
    }

    // ── Sustitutos ────────────────────────────────────────────────────────

    public void ReplaceSubstitutes(
        IEnumerable<(Guid SubstituteItemId, int Priority, string? Note)> substitutes,
        Guid updatedBy
    )
    {
        _substitutes.Clear();
        foreach (var s in substitutes)
            _substitutes.Add(
                ItemSubstitute.Create(
                    Id,
                    TenantId,
                    s.SubstituteItemId,
                    s.Priority,
                    s.Note,
                    updatedBy
                )
            );
        SetUpdated(updatedBy);
    }

    // ── Impuestos especiales (ICE/IRBPNR) — TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.2) ────────────
    /// <summary>
    /// Fija el conjunto completo de impuestos especiales del ítem: cada impuesto indicado queda activo
    /// con su tarifa y los no indicados se desactivan (nunca se borran: una fila por impuesto y su
    /// historial de auditoría). A lo sumo una configuración por <c>SriTaxCategoryCode</c>. No actualiza
    /// automáticamente desde una discrepancia XML de Compras (ADR-032 §4.3) — el llamador siempre es
    /// una acción explícita del usuario sobre el maestro de ítems. Las tarifas las valida el llamador
    /// contra el catálogo SRI oficial.
    /// </summary>
    public void ReplaceSpecialTaxConfigurations(
        IEnumerable<(string SriTaxCategoryCode, string TaxCatalogCode)> configurations,
        Guid updatedBy
    )
    {
        var list = configurations.ToList();
        var duplicated = list.GroupBy(c => c.SriTaxCategoryCode.Trim())
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicated is not null)
            throw new ArgumentException(
                $"El impuesto especial '{duplicated.Key}' está duplicado — solo se admite una configuración por impuesto.",
                nameof(configurations)
            );

        foreach (var existing in _specialTaxConfigurations)
            if (existing.IsActive && !list.Any(c => c.SriTaxCategoryCode.Trim() == existing.SriTaxCategoryCode))
                existing.Disable(updatedBy);
        foreach (var c in list)
        {
            var existing = _specialTaxConfigurations.FirstOrDefault(s =>
                s.SriTaxCategoryCode == c.SriTaxCategoryCode.Trim()
            );
            if (existing is not null)
                existing.Configure(c.TaxCatalogCode, updatedBy);
            else
                _specialTaxConfigurations.Add(
                    ItemSpecialTaxConfiguration.Create(
                        Id,
                        TenantId,
                        c.SriTaxCategoryCode,
                        c.TaxCatalogCode,
                        updatedBy
                    )
                );
        }
        SetUpdated(updatedBy);
    }

    // ── Niveles de empaque ────────────────────────────────────────────────

    public void ReplacePackagingLevels(
        IEnumerable<(
            string Name,
            int Level,
            decimal BaseQuantity,
            string UomCode,
            string? Barcode,
            decimal? Weight,
            bool IsBaseUnit,
            bool IsPurchaseDefault,
            bool IsSaleDefault
        )> levels,
        Guid updatedBy
    )
    {
        var list = levels.ToList();
        var baseCount = list.Count(l => l.IsBaseUnit);
        if (ParticipatesInInventory && baseCount != 1)
            throw new DomainRuleViolationException(
                "Debe existir exactamente un nivel base (IsBaseUnit=true)."
            );
        if (!ParticipatesInInventory && baseCount > 1)
            throw new DomainRuleViolationException(
                "No puede existir más de un nivel base (IsBaseUnit=true)."
            );
        if (list.Any(l => l.IsBaseUnit && l.BaseQuantity != 1m))
            throw new DomainRuleViolationException(
                "La presentación base debe tener cantidad base 1."
            );

        _packagingLevels.Clear();
        foreach (var l in list.OrderBy(x => x.Level))
            _packagingLevels.Add(
                ItemPackagingLevel.Create(
                    Id,
                    TenantId,
                    null,
                    l.Name,
                    l.Level,
                    l.BaseQuantity,
                    l.UomCode,
                    l.Barcode,
                    l.Weight,
                    l.IsBaseUnit,
                    l.IsPurchaseDefault,
                    l.IsSaleDefault,
                    updatedBy
                )
            );
        SetUpdated(updatedBy);
    }

    // ── Códigos de proveedor ──────────────────────────────────────────────

    public ItemSupplierCode AddSupplierCode(
        string code,
        bool isPrimary,
        Guid supplierId,
        Guid updatedBy,
        Guid? packagingLevelId = null
    )
    {
        if (
            packagingLevelId.HasValue
            && !_packagingLevels.Any(p => p.Id == packagingLevelId.Value && p.IsActive)
        )
        {
            throw new DomainRuleViolationException(
                "El nivel de empaque asociado al código de proveedor no pertenece al ítem."
            );
        }

        var supplierCode = ItemSupplierCode.Create(
            Id,
            TenantId,
            supplierId,
            code,
            updatedBy,
            isPrimary,
            packagingLevelId
        );
        _supplierCodes.Add(supplierCode);
        SetUpdated(updatedBy);
        return supplierCode;
    }

    /// <summary>
    /// Desactiva (soft-disable, nunca elimina) un código de proveedor previamente registrado por
    /// una conciliación automática de Item Matching que resultó incorrecta — nunca toca códigos
    /// marcados como primarios, que se asumen curados manualmente por el usuario. No-op si el
    /// código no existe o ya está inactivo.
    /// </summary>
    public void DisableSupplierCode(Guid supplierId, string code, Guid updatedBy)
    {
        var supplierCode = _supplierCodes.FirstOrDefault(sc =>
            sc.SupplierId == supplierId && sc.Code == code.Trim() && sc.IsActive && !sc.IsPrimary
        );
        if (supplierCode is null)
            return;

        supplierCode.Disable();
        SetUpdated(updatedBy);
    }

    public void SetSupplierCodePackagingLevel(
        Guid supplierId,
        string code,
        Guid? packagingLevelId,
        Guid updatedBy
    )
    {
        var supplierCode = _supplierCodes.FirstOrDefault(sc =>
            sc.SupplierId == supplierId && sc.Code == code.Trim() && sc.IsActive
        );
        if (supplierCode is null)
            throw new DomainRuleViolationException("El código de proveedor no pertenece al ítem.");

        if (
            packagingLevelId.HasValue
            && !_packagingLevels.Any(p => p.Id == packagingLevelId.Value && p.IsActive)
        )
        {
            throw new DomainRuleViolationException(
                "El nivel de empaque asociado al código de proveedor no pertenece al ítem."
            );
        }

        supplierCode.SetPackagingLevel(packagingLevelId);
        SetUpdated(updatedBy);
    }

    // ── Disable / Enable con invariante de negocio ────────────────────────

    public new void Disable(Guid updatedBy)
    {
        base.Disable(updatedBy);
        RaiseDomainEvent(new ItemDisabledEvent(Id, TenantId));
    }

    public new void Enable(Guid updatedBy)
    {
        base.Enable(updatedBy);
        RaiseDomainEvent(new ItemEnabledEvent(Id, TenantId));
    }
}
