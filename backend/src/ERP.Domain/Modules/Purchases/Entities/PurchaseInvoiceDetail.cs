using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Modules.Purchases.Entities;

public sealed class PurchaseInvoiceDetail : IMustHaveTenant
{
    public const int DescriptionMaxLen = 300;
    public const int NotesMaxLen = 300;
    public const int VatCodeMaxLen = 10;
    public const int IceCodeMaxLen = 10;
    public const int SkuMaxLen = 50;
    public const int ItemNameMaxLen = ItemCode.DescriptionMaxLength;
    public const int SupplierCodeMaxLen = 50;
    public const int UomCodeMaxLen = 10;
    public const int BaseUomCodeMaxLen = 10;
    public const int VatNameMaxLen = 100;
    public const int IceNameMaxLen = 100;
    public const int WarehouseCodeMaxLen = 20;

    // ── Identity ────────────────────────────────────────────────────────
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InvoiceId { get; private set; }

    // ── Product Snapshot (immutable after creation) ─────────────────────
    public Guid? ItemId { get; private set; }
    public string Description { get; private set; } = null!;
    public string? SnapshotSku { get; private set; }
    public string? SnapshotItemName { get; private set; }
    public string? SnapshotSupplierCode { get; private set; }

    // ── UoM ─────────────────────────────────────────────────────────────
    public Guid? PackagingLevelId { get; private set; }
    public string UomCode { get; private set; } = "UNIT";
    public string BaseUomCode { get; private set; } = "UNIT";
    public decimal ConversionFactor { get; private set; } = 1m;
    public decimal QuantityInBaseUom { get; private set; }

    // FASE 5 PURCHASE-UX — presentación con la que se interpreta la unidad del documento del
    // proveedor (línea XML), separada de la presentación OPERATIVA (PackagingLevelId): una línea XML
    // editada puede persistirse en unidad base sin perder "2 CAJA = 2 × PACA x12". XmlOriginFactor
    // es el snapshot del factor usado para esa interpretación. No implica aprender la presentación
    // del proveedor (eso sigue siendo "Guardar presentación"). Null en líneas manuales y borradores
    // anteriores.
    public Guid? XmlOriginPackagingLevelId { get; private set; }
    public decimal? XmlOriginFactor { get; private set; }

    // ── Quantity & Price ────────────────────────────────────────────────
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal DiscountAmount { get; private set; }

    // ── Distributed Costs (derivados de PurchaseInvoice.CostDistributions — nunca editables) ──
    public PurchaseInvoice? Invoice { get; private set; }
    public decimal FreightAllocated => AllocatedCost(PurchaseCostType.Freight);
    public decimal OtherCostsAllocated => AllocatedCost(PurchaseCostType.OtherCost);
    private decimal AllocatedCost(PurchaseCostType costType) => Invoice?.CostDistributions
        .Where(d => d.CostType == costType).SelectMany(d => d.Allocations)
        .Where(a => a.TargetInvoiceDetailId == Id).Sum(a => a.Amount) ?? 0;

    /// <summary>Base neta de transporte XML transferida desde esta línea fiscal a los productos.</summary>
    private decimal DistributedSourceAmount => Invoice?.CostDistributions
        .Where(d => d.SourceInvoiceDetailId == Id).Sum(d => d.Amount) ?? 0;
    internal void BindInvoice(PurchaseInvoice invoice) => Invoice = invoice;
    internal void RecalculateDistributedCosts() { if (!IsFrozen) RecalcCosts(); }

    // ── Landed Cost (frozen on Confirm — single source of truth) ───────
    public decimal TotalLineCost { get; private set; }
    public decimal LandedUnitCost { get; private set; }
    public bool IsFrozen { get; private set; }

    // ── VAT (fiscal snapshot) ───────────────────────────────────────────
    public string VatCode { get; private set; } = null!;
    public decimal VatRate { get; private set; }
    public decimal VatAmount { get; private set; }
    public string? SnapshotVatName { get; private set; }

    // ── ICE — TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Fase 3) ────────
    // Legacy compatibility mirror: solo lectura, derivados de _taxes — mismo patrón exacto que
    // IrbpnrCode/IrbpnrRate/IrbpnrAmount (abajo). Nunca se escriben directamente; ApplyTaxes()/
    // RecalcTaxes() escriben únicamente a _taxes vía UpsertTaxRow/RemoveTaxRow.
    public string? IceCode => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.TaxRateCode;
    public decimal IceRate => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.Rate ?? 0m;
    public decimal IceAmount => _taxes.Where(t => t.TaxCode == IceSriTaxCode).Sum(t => t.TaxAmount);
    public string? SnapshotIceName =>
        _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.TaxName;

    /// <summary>
    /// FLOW-READY-02F.1 — cómo se obtuvo <see cref="IceAmount"/>: <c>Percentage</c> (default,
    /// comportamiento histórico) recalcula siempre <c>TaxableBase * IceRate / 100</c>;
    /// <c>Specific</c> (p. ej. ICE código 3053, bebidas azucaradas) fija <see cref="IceAmount"/> al
    /// monto exacto del XML y nunca lo recalcula desde una tarifa porcentual.
    /// </summary>
    public SriTaxCalculationType IceCalculationType =>
        _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.CalculationType
        ?? SriTaxCalculationType.Percentage;

    // ── Impuestos por línea (FLOW-READY-02F.1) — snapshot fiel del XML, incluye IVA/ICE/IRBPNR ──
    private readonly List<PurchaseInvoiceDetailTax> _taxes = new();
    public IReadOnlyList<PurchaseInvoiceDetailTax> Taxes => _taxes.AsReadOnly();

    private const string IrbpnrSriTaxCode = SriTaxCategoryCodes.Irbpnr;
    private const string VatSriTaxCode = SriTaxCategoryCodes.Vat;
    private const string IceSriTaxCode = SriTaxCategoryCodes.Ice;

    /// <summary>IRBPNR nunca se trata como ICE — código, catálogo y resolución siempre separados.</summary>
    public string? IrbpnrCode =>
        _taxes.FirstOrDefault(t => t.TaxCode == IrbpnrSriTaxCode)?.TaxRateCode;
    public decimal? IrbpnrRate => _taxes.FirstOrDefault(t => t.TaxCode == IrbpnrSriTaxCode)?.Rate;
    public string? SnapshotIrbpnrName =>
        _taxes.FirstOrDefault(t => t.TaxCode == IrbpnrSriTaxCode)?.TaxName;
    public decimal IrbpnrAmount =>
        _taxes.Where(t => t.TaxCode == IrbpnrSriTaxCode).Sum(t => t.TaxAmount);

    /// <summary>Monto exacto de IVA tal como vino en el XML (Source=Xml) — snapshot fiel del comprobante.</summary>
    public decimal? XmlVatAmount =>
        _taxes
            .FirstOrDefault(t => t.TaxCode == VatSriTaxCode && t.Source == PurchaseTaxSource.Xml)
            ?.TaxAmount;

    /// <summary>Monto exacto de ICE tal como vino en el XML (Source=Xml) — snapshot fiel del comprobante.</summary>
    public decimal? XmlIceAmount =>
        _taxes
            .FirstOrDefault(t => t.TaxCode == IceSriTaxCode && t.Source == PurchaseTaxSource.Xml)
            ?.TaxAmount;

    // ── Warehouse (logistic reference) ──────────────────────────────────
    public Guid? WarehouseId { get; private set; }
    public string? SnapshotWarehouseCode { get; private set; }

    // ── Analytic Snapshot (PVP at purchase time — read-only history) ────
    public decimal SnapshotItemPvp { get; private set; }

    // ── Purchase Order Traceability ─────────────────────────────────────
    public Guid? PurchaseOrderDetailId { get; private set; }
    public decimal? OrderedQuantity { get; private set; }

    // ── Purchase Reception Traceability ─────────────────────────────────
    /// <summary>
    /// Id de la <c>PurchaseReceptionLine</c> de origen cuando esta línea se precargó desde
    /// Recepción Electrónica — null en líneas manuales. Permite que la pantalla de Compras
    /// reutilice el mismo backend de Item Matching de Recepción (ADR-028) para vincular/
    /// desvincular sin duplicar lógica. No implica ningún vínculo vivo de datos: el resto de
    /// los campos de esta línea siguen siendo una copia congelada al momento de crear/actualizar
    /// el borrador, igual que el resto del "Product Snapshot".
    /// </summary>
    public Guid? PurchaseReceptionLineId { get; private set; }

    // ── Meta ────────────────────────────────────────────────────────────
    public string? Notes { get; private set; }
    public short SortOrder { get; private set; }

    // Explicit fiscal allocation; quantity and price remain operational values.
    public decimal? XmlAllocatedSubtotal { get; private set; }
    // ── Calculated (NOT persisted) ──────────────────────────────────────
    public bool IsXmlBreakdown => XmlAllocatedSubtotal.HasValue;
    public decimal LineSubtotal => XmlAllocatedSubtotal ?? Quantity * UnitPrice;
    public decimal OperationalCostBase => OperationalCostBaseOf(LineSubtotal, DiscountAmount);

    // ── Fórmulas oficiales de costo (únicas: las usan la línea y la vista previa de Compras) ──

    /// <summary>Descuento de la línea por porcentaje: subtotal × % / 100, a la escala fija de costo.</summary>
    public static decimal DiscountAmountOf(decimal lineSubtotal, decimal discountPct) =>
        discountPct > 0
            ? Math.Round(
                lineSubtotal * discountPct / 100m,
                FiscalPrecision.UnitCost,
                MidpointRounding.AwayFromZero
            )
            : 0;

    /// <summary>Base operativa de costo: subtotal − descuento, a la escala monetaria.</summary>
    public static decimal OperationalCostBaseOf(decimal lineSubtotal, decimal discountAmount) =>
        Math.Round(
            lineSubtotal - discountAmount,
            FiscalPrecision.TaxAmount,
            MidpointRounding.AwayFromZero
        );

    /// <summary>
    /// Costo total de la línea (base + costos asignados netos) y costo unitario en unidad base
    /// (costo total ÷ cantidad base exacta, a <paramref name="unitCostDecimals"/>).
    /// </summary>
    public static (decimal TotalLineCost, decimal LandedUnitCost) CostsOf(
        decimal costBase,
        decimal allocatedCosts,
        decimal quantityInBaseUom,
        int unitCostDecimals
    )
    {
        var total = Math.Round(
            costBase + allocatedCosts,
            FiscalPrecision.UnitCost,
            MidpointRounding.AwayFromZero
        );
        var landed =
            quantityInBaseUom > 0
                ? Math.Round(
                    total / quantityInBaseUom,
                    unitCostDecimals,
                    MidpointRounding.AwayFromZero
                )
                : 0;
        return (total, landed);
    }

    /// <summary>
    /// ADR-054 — ICE porcentual de una línea de compra manual: la misma fórmula del cálculo de la
    /// línea (<see cref="SriTaxCalculator.Compute"/>), expuesta para la vista previa.
    /// </summary>
    public static decimal PercentageIceOf(decimal taxableBase, decimal iceRate) =>
        SriTaxCalculator.Compute(taxableBase, 0m, iceRate).IceAmount;

    /// <summary>
    /// ADR-054 — impuestos no recuperables de la línea (ICE + IRBPNR fiscales completos, alcance V1).
    /// Solo forman parte del costo inventariable si la línea entra al inventario.
    /// </summary>
    public decimal NonRecoverableTaxAmount => IceAmount + IrbpnrAmount;

    /// <summary>Costo de adquisición de la línea (sin impuestos no recuperables): base + asignados.</summary>
    private (decimal TotalLineCost, decimal LandedUnitCost) AcquisitionCosts() =>
        AcquisitionCosts(_unitCostDecimals);

    /// <summary>
    /// Costo de compra derivado de los componentes persistidos, a la precisión de presentación
    /// solicitada. No modifica el costo inventariable congelado ni recalcula impuestos.
    /// </summary>
    public (decimal TotalLineCost, decimal LandedUnitCost) AcquisitionCosts(int unitCostDecimals) =>
        CostsOf(TaxableBase, AllocatedCostAmount, QuantityInBaseUom, unitCostDecimals);

    private decimal AllocatedCostAmount =>
        FreightAllocated + OtherCostsAllocated - DistributedSourceAmount;

    /// <summary>
    /// ADR-054 — regla única del costo inventariable: costo de adquisición (<see cref="CostsOf"/> con la
    /// base y los costos asignados netos) más, si <paramref name="capitalizeNonRecoverableTaxes"/>, el ICE
    /// y el IRBPNR fiscales de la línea. La usan la línea (congelamiento, control de margen, derivación
    /// histórica) y la vista previa de Compras.
    /// </summary>
    public static (decimal TotalLineCost, decimal LandedUnitCost) InventoriableCostsOf(
        decimal taxableBase,
        decimal allocatedCosts,
        decimal iceAmount,
        decimal irbpnrAmount,
        bool capitalizeNonRecoverableTaxes,
        decimal quantityInBaseUom,
        int unitCostDecimals
    ) =>
        CostsOf(
            taxableBase,
            allocatedCosts + (capitalizeNonRecoverableTaxes ? iceAmount + irbpnrAmount : 0m),
            quantityInBaseUom,
            unitCostDecimals
        );

    /// <summary>ADR-054 — costo inventariable de esta línea (<see cref="InventoriableCostsOf(decimal, decimal, decimal, decimal, bool, decimal, int)"/>).</summary>
    public (decimal TotalLineCost, decimal LandedUnitCost) InventoriableCostsOf(
        bool capitalizeNonRecoverableTaxes
    ) =>
        InventoriableCostsOf(
            TaxableBase,
            AllocatedCostAmount,
            IceAmount,
            IrbpnrAmount,
            capitalizeNonRecoverableTaxes,
            QuantityInBaseUom,
            _unitCostDecimals
        );

    /// <summary>
    /// ADR-054 — si la línea congelada capitalizó sus impuestos no recuperables. Se deriva del
    /// <see cref="TotalLineCost"/> congelado comparándolo con las dos únicas formas posibles (costo de
    /// adquisición, o adquisición + ICE + IRBPNR): ambas son exactas porque la base y los impuestos
    /// tienen 2 decimales y los asignados 6, y el total se redondea a 6. Una línea anterior a la
    /// capitalización coincide con el costo de adquisición (false). Cualquier otro valor es una
    /// inconsistencia y se rechaza: nunca se infiere.
    /// </summary>
    public bool NonRecoverableTaxesCapitalized
    {
        get
        {
            if (!IsFrozen || NonRecoverableTaxAmount == 0m)
                return false;
            if (TotalLineCost == AcquisitionCosts().TotalLineCost)
                return false;
            if (TotalLineCost == InventoriableCostsOf(true).TotalLineCost)
                return true;
            throw new DomainRuleViolationException(
                $"Línea '{Description}': el costo congelado no corresponde al costo de adquisición "
                    + "ni al costo con impuestos no recuperables."
            );
        }
    }

    /// <summary>ICE incluido en el costo inventariable de la línea congelada (0 si no se capitalizó).</summary>
    public decimal CapitalizedIceAmount => NonRecoverableTaxesCapitalized ? IceAmount : 0m;

    /// <summary>IRBPNR incluido en el costo inventariable de la línea congelada (0 si no se capitalizó).</summary>
    public decimal CapitalizedIrbpnrAmount => NonRecoverableTaxesCapitalized ? IrbpnrAmount : 0m;

    // The XML remains in reception. These normal tax rows carry the reconciled fiscal allocation.
    public decimal TaxableBase => IsXmlBreakdown || PurchaseReceptionLineId is null ? OperationalCostBase
        : TaxableBaseOf(OperationalCostBase,
            _taxes.FirstOrDefault(t => t.TaxCode == VatSriTaxCode && t.Source == PurchaseTaxSource.Xml)?.TaxableBase,
            IceAmount);

    /// <summary>
    /// Base de costo de una línea de Recepción (no desglosada): la base de su fila de IVA del XML menos
    /// el ICE (esa base lo incluye); sin fila de IVA del XML, la base operativa. Regla única de
    /// <see cref="TaxableBase"/> y de la vista previa de Compras.
    /// </summary>
    public static decimal TaxableBaseOf(decimal operationalCostBase, decimal? xmlVatTaxableBase, decimal iceAmount) =>
        xmlVatTaxableBase is { } vatBase ? vatBase - iceAmount : operationalCostBase;

    public void ReconcileXmlTaxes(IReadOnlyList<PurchaseInvoiceDetailTax> taxes)
    {
        EnsureNotFrozen();
        if (PurchaseReceptionLineId is null || IsXmlBreakdown || taxes.Count(t => t.TaxCode == VatSriTaxCode) != 1
            || taxes.Any(t => t.PurchaseInvoiceDetailId != Id || t.TenantId != TenantId
                || t.Source != PurchaseTaxSource.Xml || t.TaxableBase < 0 || t.TaxAmount < 0))
            throw new DomainRuleViolationException("La conciliaci\u00f3n fiscal XML es inv\u00e1lida.");
        ReplaceTaxes(taxes);
        var vat = taxes.Single(t => t.TaxCode == VatSriTaxCode);
        VatAmount = vat.TaxAmount;
        RecalcCosts();
    }

    public decimal TaxInclusiveTotal =>
        Math.Round(
            // FLOW-READY-02F.2 — IRBPNR forma parte del valor real del XML y de la cuenta por
            // pagar al proveedor: se incluye aquí, propagando automáticamente a GrandTotal/
            // ConfirmedGrandTotal/AccountsPayable sin tocar esos call sites.
            TaxableBase + IceAmount + VatAmount + IrbpnrAmount,
            FiscalPrecision.TaxAmount,
            MidpointRounding.AwayFromZero
        );

    // ── Constructor ─────────────────────────────────────────────────────
    private PurchaseInvoiceDetail() { }

    // ── Factory ─────────────────────────────────────────────────────────
    public static PurchaseInvoiceDetail Create(
        Guid invoiceId,
        Guid tenantId,
        string description,
        decimal quantity,
        decimal unitPrice,
        string vatCode,
        string uomCode,
        Guid? itemId = null,
        Guid? warehouseId = null,
        string? notes = null,
        decimal discountPct = 0,
        string? iceCode = null,
        string? snapshotSku = null,
        string? snapshotItemName = null,
        string? snapshotSupplierCode = null,
        decimal conversionFactor = 1m,
        string? snapshotWarehouseCode = null,
        Guid? purchaseOrderDetailId = null,
        decimal? orderedQuantity = null,
        Guid? purchaseReceptionLineId = null,
        string? baseUomCode = null,
        Guid? packagingLevelId = null,
        int unitCostDecimals = FiscalPrecision.UnitCost,
        decimal? exactDiscountAmount = null,
        Guid? id = null
    )
    {
        if (id == Guid.Empty)
            throw new ArgumentException("El identificador de la línea no es válido.", nameof(id));
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException(
                "La descripción de la línea es obligatoria.",
                nameof(description)
            );
        if (quantity <= 0)
            throw new ArgumentException("La cantidad debe ser mayor a cero.", nameof(quantity));
        if (unitPrice < 0)
            throw new ArgumentException(
                "El precio unitario no puede ser negativo.",
                nameof(unitPrice)
            );
        if (discountPct is < 0 or > 100)
            throw new ArgumentException(
                "El descuento debe estar entre 0 y 100.",
                nameof(discountPct)
            );
        if (string.IsNullOrWhiteSpace(vatCode))
            throw new ArgumentException("El código IVA es obligatorio.", nameof(vatCode));
        if (string.IsNullOrWhiteSpace(uomCode))
            throw new ArgumentException("La unidad de medida es obligatoria.", nameof(uomCode));
        if (string.IsNullOrWhiteSpace(baseUomCode ?? uomCode))
            throw new ArgumentException(
                "La unidad base de inventario es obligatoria.",
                nameof(baseUomCode)
            );
        if (conversionFactor <= 0)
            throw new ArgumentException(
                "El factor de conversión debe ser mayor a cero.",
                nameof(conversionFactor)
            );
        if (packagingLevelId == Guid.Empty)
            throw new ArgumentException(
                "El nivel de empaque no es válido.",
                nameof(packagingLevelId)
            );

        var line = new PurchaseInvoiceDetail
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            InvoiceId = invoiceId,
            ItemId = itemId,
            Description = description.Trim(),
            SnapshotSku = snapshotSku?.Trim(),
            SnapshotItemName = snapshotItemName?.Trim(),
            SnapshotSupplierCode = snapshotSupplierCode?.Trim(),
            PackagingLevelId = packagingLevelId,
            UomCode = uomCode.Trim().ToUpperInvariant(),
            BaseUomCode = (baseUomCode ?? uomCode).Trim().ToUpperInvariant(),
            ConversionFactor = conversionFactor,
            Quantity = quantity,
            QuantityInBaseUom = BaseUnitQuantity.FromPresentation(quantity, conversionFactor),
            UnitPrice = unitPrice,
            DiscountPct = discountPct,
            VatCode = vatCode.Trim(),
            WarehouseId = warehouseId,
            SnapshotWarehouseCode = snapshotWarehouseCode?.Trim(),
            PurchaseOrderDetailId = purchaseOrderDetailId,
            OrderedQuantity = orderedQuantity,
            PurchaseReceptionLineId = purchaseReceptionLineId,
            Notes = notes?.Trim(),
            IsFrozen = false,
            _unitCostDecimals = unitCostDecimals,
        };
        if (exactDiscountAmount.HasValue)
        {
            // XML discounts are fiscal money. A 100% promotion may declare 19.00
            // against 24 * 0.7915 = 18.9960; compare at the SAME fiscal precision,
            // without changing the supplier's unit price or exact discount.
            var discountLimit = purchaseReceptionLineId.HasValue
                ? Math.Round(line.LineSubtotal, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                : line.LineSubtotal;
            if (exactDiscountAmount.Value < 0 || exactDiscountAmount.Value > discountLimit)
                throw new ArgumentOutOfRangeException(
                    nameof(exactDiscountAmount),
                    "El descuento exacto debe estar entre cero y el subtotal de la línea."
                );

            line.DiscountAmount = exactDiscountAmount.Value;
        }
        else
        {
            line.RecalcDiscount();
        }

        line.RecalcCosts();
        // Mismo criterio que el objeto-initializer anterior: solo el código se conoce en Create()
        // (tarifa/nombre/monto llegan después vía ApplyTaxes) — se registra igual como fila inicial
        // para que IceCode ya sea consultable inmediatamente tras Create(), sin esperar ApplyTaxes.
        var normalizedIceCode = OptionalCode.Normalize(iceCode);
        if (!string.IsNullOrWhiteSpace(normalizedIceCode))
            line.UpsertTaxRow(
                IceSriTaxCode,
                normalizedIceCode,
                "ICE",
                null,
                SriTaxCalculationType.Percentage,
                0m,
                PurchaseTaxSource.Calculated
            );
        return line;
    }

    // ── Tax Application ─────────────────────────────────────────────────
    public void ApplyTaxes(
        string vatCode,
        decimal vatRate,
        string? vatName,
        string? iceCode,
        decimal iceRate,
        string? iceName,
        SriTaxCalculationType iceCalculationType = SriTaxCalculationType.Percentage,
        decimal? iceExactAmount = null
    )
    {
        EnsureNotFrozen();
        if (IsXmlBreakdown)
            return; // Allocations are checked against their documentary source, never recalculated.
        if (string.IsNullOrWhiteSpace(vatCode))
            throw new ArgumentException("El código IVA es obligatorio.", nameof(vatCode));
        if (vatRate < 0)
            throw new ArgumentException("La tasa IVA no puede ser negativa.", nameof(vatRate));
        if (iceRate < 0)
            throw new ArgumentException("La tasa ICE no puede ser negativa.", nameof(iceRate));

        // FLOW-READY-02F.1 — capturados ANTES de tocar _taxes: si la línea ya tiene un monto exacto
        // documental (Source=Xml) para IVA/ICE, ese monto prevalece sobre cualquier recálculo por
        // tarifa hecho más abajo — evita que redondeos o diferencias de tarifa entre el XML y el
        // catálogo SRI hagan que la compra deje de cuadrar contra el comprobante original. Aplica en
        // Create/Update/Confirm/DistributeCost por igual, sin tocar esos call sites.
        var xmlVatAmount = XmlVatAmount;
        var xmlIceAmount =
            XmlIceAmount;

        VatCode = vatCode.Trim();
        VatRate = _taxes.FirstOrDefault(t => t.TaxCode == VatSriTaxCode && t.Source == PurchaseTaxSource.Xml)?.Rate ?? vatRate;
        SnapshotVatName = vatName?.Trim();

        var normalizedIceCode = OptionalCode.Normalize(iceCode);
        var iceSource =
            _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.Source
            ?? PurchaseTaxSource.Calculated;
        if (!string.IsNullOrWhiteSpace(normalizedIceCode))
        {
            // ICE mixto sin snapshot XML no tiene cálculo operativo: nunca se degrada a porcentual.
            if (iceCalculationType == SriTaxCalculationType.Mixed && iceSource != PurchaseTaxSource.Xml)
                throw new DomainRuleViolationException(
                    "ICE mixto requiere el monto declarado en el XML SRI.");
            // ICE "específico" (p. ej. código 3053) no se recalcula desde una tarifa porcentual — se
            // fija aquí al monto exacto del XML; RecalcTaxes lo preserva y solo recalcula VatAmount
            // sobre él.
            var initialIceAmount =
                iceCalculationType == SriTaxCalculationType.Specific ? (iceExactAmount ?? throw new DomainRuleViolationException("Falta el monto ICE específico explícito.")) : 0m;
            UpsertTaxRow(
                IceSriTaxCode,
                normalizedIceCode,
                string.IsNullOrWhiteSpace(iceName) ? "ICE" : iceName.Trim(),
                iceRate,
                iceCalculationType,
                initialIceAmount,
                iceSource
            );
        }
        else
        {
            RemoveTaxRow(IceSriTaxCode);
        }

        RecalcTaxes();

        if (xmlVatAmount.HasValue)
            VatAmount = xmlVatAmount.Value;
        if (xmlIceAmount.HasValue)
        {
            var iceRow = _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode);
            if (iceRow is not null)
                UpsertTaxRow(
                    IceSriTaxCode,
                    iceRow.TaxRateCode,
                    iceRow.TaxName,
                    iceRow.Rate,
                    iceRow.CalculationType,
                    xmlIceAmount.Value,
                    iceRow.Source
                );
        }

        SyncVatIntoCollection();
    }

    /// <summary>
    /// FLOW-READY-02F.1 — reemplaza el detalle fiel de impuestos de la línea (IVA/ICE/IRBPNR, tal
    /// como vinieron en el XML). Aditivo respecto a VAT: no toca <c>VatCode/VatRate/VatAmount</c>
    /// (siguen actualizándose únicamente vía <see cref="ApplyTaxes"/>) — pero SÍ reemplaza la fila
    /// ICE, que desde ADR-032 §3.3/Fase 3 vive únicamente en <c>_taxes</c> (ya no hay escalar
    /// paralelo que preservar). Se llama junto con <see cref="ApplyTaxes"/> al crear/actualizar una
    /// línea desde Recepción Electrónica.
    /// </summary>
    public void ReplaceTaxes(IEnumerable<PurchaseInvoiceDetailTax> taxes)
    {
        EnsureNotFrozen();
        _taxes.Clear();
        _taxes.AddRange(taxes);
    }

    // ── Documentary allocation ─────────────────────────────────────────
    public void ApplyXmlAllocation(decimal subtotal, decimal discount,
        IReadOnlyList<PurchaseInvoiceDetailTax> taxes)
    {
        EnsureNotFrozen();
        if (PurchaseReceptionLineId is null || ItemId is null || subtotal < 0 || discount < 0
            || discount > subtotal || !DecimalScale.Fits(subtotal, FiscalPrecision.TaxAmount)
            || !DecimalScale.Fits(discount, FiscalPrecision.TaxAmount)
            || taxes.Count == 0 || taxes.Count(t => t.TaxCode == VatSriTaxCode) != 1
            || taxes.GroupBy(t => t.TaxCode).Any(g => g.Count() != 1)
            || taxes.Any(t => t.PurchaseInvoiceDetailId != Id || t.TenantId != TenantId
                || t.Source != PurchaseTaxSource.XmlAllocation || t.PurchaseReceptionLineTaxId is null
                || t.TaxableBase < 0 || !DecimalScale.Fits(t.TaxableBase, FiscalPrecision.TaxAmount)
                || !DecimalScale.Fits(t.TaxAmount, FiscalPrecision.TaxAmount)))
            throw new DomainRuleViolationException("La asignación XML es inválida o contiene impuestos duplicados.");
        XmlAllocatedSubtotal = subtotal;
        DiscountAmount = discount;
        ReplaceTaxes(taxes);
        var vat = taxes.Single(t => t.TaxCode == VatSriTaxCode);
        VatCode = vat.TaxRateCode;
        VatRate = vat.Rate ?? 0m;
        VatAmount = vat.TaxAmount;
        SnapshotVatName = vat.TaxName;
        RecalcCosts();
    }

    // ── Discount ────────────────────────────────────────────────────────
    public bool BlocksXmlDiscount(decimal pct) => pct != DiscountPct
        && (IsXmlBreakdown || BlocksSpecificXmlDiscount());

    private bool BlocksSpecificXmlDiscount() => _taxes.Any(t => t.TaxCode == IceSriTaxCode && t.Source == PurchaseTaxSource.Xml
            && t.CalculationType != SriTaxCalculationType.Percentage);

    public void ApplyDiscount(decimal pct)
    {
        EnsureNotFrozen();
        if (pct is < 0 or > 100)
            throw new ArgumentException("El descuento debe estar entre 0 y 100.", nameof(pct));
        if (BlocksXmlDiscount(pct))
            throw new DomainRuleViolationException(IsXmlBreakdown
                ? "El descuento del desglose requiere reasignar y conciliar el grupo documental."
                : "No se puede modificar el descuento del XML con ICE específico o mixto sin bases físicas verificadas.");
        if (pct != DiscountPct)
        {
            var recalculated = _taxes.Select(t => t.Source == PurchaseTaxSource.Xml
                && (t.TaxCode == VatSriTaxCode || (t.TaxCode == IceSriTaxCode
                    && t.CalculationType == SriTaxCalculationType.Percentage))
                ? PurchaseInvoiceDetailTax.Create(Id, TenantId, t.TaxCode, t.TaxRateCode,
                    t.TaxName, t.Rate, t.CalculationType, t.TaxableBase, t.TaxAmount,
                    PurchaseTaxSource.Calculated) : t).ToList();
            ReplaceTaxes(recalculated);
        }
        if (IsXmlBreakdown)
            return;
        DiscountPct = pct;
        RecalcDiscount();
        RecalcTaxes();
        SyncVatIntoCollection();
        RecalcCosts();
    }

    // ── Unit cost precision (ERP-PRECISION-OPERATIONAL-05B) ──────────────
    // Escala de LandedUnitCost = unitCostDecimals de la política de la empresa. Es estado de
    // cálculo NO persistido: Domain no consulta configuración — Application la fija al crear la
    // línea (Create) o tras cargarla (PurchaseInvoice.ApplyUnitCostPrecision) antes de cualquier
    // operación que recalcule costos (ApplyDiscount, prorrateo, Confirm).
    private int _unitCostDecimals = FiscalPrecision.UnitCost;

    internal void UseUnitCostPrecision(int decimals)
    {
        if (decimals is < 0 or > 10)
            throw new ArgumentOutOfRangeException(nameof(decimals));
        _unitCostDecimals = decimals;
        if (!IsFrozen)
            RecalcCosts();
    }

    // ── XML origin presentation ─────────────────────────────────────────
    /// <summary>
    /// FASE 5 PURCHASE-UX — fija (o limpia, con ambos null) la presentación de origen XML. Solo para
    /// líneas con <see cref="PurchaseReceptionLineId"/>; nivel y factor van juntos.
    /// </summary>
    public void SetXmlOrigin(Guid? packagingLevelId, decimal? factor)
    {
        EnsureNotFrozen();
        if (packagingLevelId.HasValue != factor.HasValue)
            throw new ArgumentException(
                "La presentación de origen XML y su factor deben informarse juntos.",
                nameof(factor)
            );
        if (packagingLevelId.HasValue && PurchaseReceptionLineId is null)
            throw new ArgumentException(
                "Solo una línea de Recepción Electrónica tiene presentación de origen XML.",
                nameof(packagingLevelId)
            );
        if (packagingLevelId == Guid.Empty)
            throw new ArgumentException(
                "La presentación de origen XML no es válida.",
                nameof(packagingLevelId)
            );
        if (factor is <= 0)
            throw new ArgumentException(
                "El factor de la presentación de origen XML debe ser mayor a cero.",
                nameof(factor)
            );
        XmlOriginPackagingLevelId = packagingLevelId;
        XmlOriginFactor = factor;
    }

    public void SetItemPvpSnapshot(decimal pvp)
    {
        EnsureNotFrozen();
        if (pvp < 0)
            throw new ArgumentException("El PVP no puede ser negativo.", nameof(pvp));
        SnapshotItemPvp = pvp;
    }

    // ── Sort ────────────────────────────────────────────────────────────
    internal void SetSortOrder(short order) => SortOrder = order;

    // ── Freeze (called once on Confirm — irreversible) ─────────────────
    /// <param name="capitalizeNonRecoverableTaxes">
    /// ADR-054 — la línea entra al inventario: su costo congelado incluye ICE e IRBPNR.
    /// </param>
    internal void FreezeCosts(bool capitalizeNonRecoverableTaxes)
    {
        if (IsFrozen)
            return;
        (TotalLineCost, LandedUnitCost) = InventoriableCostsOf(capitalizeNonRecoverableTaxes);
        IsFrozen = true;
    }

    // ── Invariant Guards ────────────────────────────────────────────────
    private void EnsureNotFrozen()
    {
        if (IsFrozen)
            throw new DomainRuleViolationException(
                "La línea de compra está confirmada y no puede ser modificada."
            );
    }

    // ── Private Calculations ────────────────────────────────────────────
    private void RecalcDiscount() => DiscountAmount = DiscountAmountOf(LineSubtotal, DiscountPct);

    /// <summary>
    /// Recalcula <see cref="VatAmount"/> y la fila ICE en <see cref="_taxes"/> a partir del estado
    /// actual (identidad ICE ya presente en <c>_taxes</c> — código/tarifa/nombre/tipo de cálculo —
    /// más <see cref="TaxableBase"/> vigente). No conoce ni necesita conocer quién la invocó
    /// (<see cref="ApplyTaxes"/> tras fijar una identidad nueva, o <see cref="ApplyDiscount"/> tras
    /// cambiar la base imponible): siempre relee la fila ICE actual, nunca un escalar paralelo.
    /// </summary>
    private void RecalcTaxes()
    {
        if (IsXmlBreakdown)
            return;
        var iceRow = _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode);
        var iceCalculationType = iceRow?.CalculationType ?? SriTaxCalculationType.Percentage;
        decimal iceAmount;

        if (iceRow?.Source == PurchaseTaxSource.Xml || iceCalculationType == SriTaxCalculationType.Specific)
        {
            // El monto exacto ya quedó fijado (en ApplyTaxes, o en la fila ya existente) al valor
            // del XML — un impuesto específico (p. ej. ICE código 3053, USD por cada 100g de azúcar)
            // no es proporcional a la base imponible ni al descuento, así que nunca se recalcula
            // aquí. Solo se recalcula VatAmount, incluyendo ese ICE ya fijo en la base del IVA
            // (regla SRI: IVA se calcula sobre base + ICE, sin importar cómo se determinó el ICE).
            iceAmount = iceRow?.TaxAmount ?? 0m;
            var vatBase = TaxableBase + iceAmount;
            VatAmount =
                VatRate > 0
                    ? Math.Round(
                        vatBase * VatRate / 100m,
                        FiscalPrecision.TaxAmount,
                        MidpointRounding.AwayFromZero
                    )
                    : 0m;
        }
        else
        {
            (iceAmount, VatAmount, _) = SriTaxCalculator.Compute(
                TaxableBase,
                VatRate,
                iceRow is not null ? (iceRow.Rate ?? 0m) : 0m
            );
        }

        if (iceRow is not null)
            UpsertTaxRow(
                IceSriTaxCode,
                iceRow.TaxRateCode,
                iceRow.TaxName,
                iceRow.Rate,
                iceCalculationType,
                iceAmount,
                iceRow.Source
            );
    }

    // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3) ────────────────────────
    /// <summary>
    /// Sincroniza el campo escalar VAT hacia su fila correspondiente en <see cref="_taxes"/> —
    /// upsert por <c>TaxCode</c>, nunca toca otras filas (ICE/IRBPNR, cada una con su propio
    /// mecanismo). Preserva el <c>Source</c> ya presente en la fila existente (Xml si la línea vino
    /// de Recepción Electrónica, Calculated si es manual/catálogo) — nunca lo infiere de nuevo aquí.
    /// </summary>
    private void SyncVatIntoCollection()
    {
        var vatSource =
            _taxes.FirstOrDefault(t => t.TaxCode == VatSriTaxCode)?.Source
            ?? PurchaseTaxSource.Calculated;
        UpsertTaxRow(
            VatSriTaxCode,
            VatCode,
            string.IsNullOrWhiteSpace(SnapshotVatName) ? "IVA" : SnapshotVatName,
            VatRate,
            SriTaxCalculationType.Percentage,
            VatAmount,
            vatSource
        );
    }

    private void UpsertTaxRow(
        string taxCode,
        string taxRateCode,
        string taxName,
        decimal? rate,
        SriTaxCalculationType calculationType,
        decimal taxAmount,
        PurchaseTaxSource source
    )
    {
        if (_taxes.Any(t => t.TaxCode == taxCode && t.Source == PurchaseTaxSource.Xml))
            return;
        // ADR-054 (OV-OBS-07) — la fila de IVA guarda su base imponible fiscal: base comercial + ICE
        // de la línea (regla SRI: el IVA se calcula sobre base + ICE), igual que una fila del XML. La
        // base comercial de la línea (TaxableBase) no cambia; ICE/IRBPNR conservan la suya.
        var rowTaxableBase = taxCode == VatSriTaxCode ? TaxableBase + IceAmount : TaxableBase;
        _taxes.RemoveAll(t => t.TaxCode == taxCode);
        _taxes.Add(
            PurchaseInvoiceDetailTax.Create(
                Id,
                TenantId,
                taxCode,
                taxRateCode,
                taxName,
                rate,
                calculationType,
                rowTaxableBase,
                taxAmount,
                source
            )
        );
    }

    private void RemoveTaxRow(string taxCode) => _taxes.RemoveAll(t => t.TaxCode == taxCode);

    private void RecalcCosts() => (TotalLineCost, LandedUnitCost) = AcquisitionCosts();
}
