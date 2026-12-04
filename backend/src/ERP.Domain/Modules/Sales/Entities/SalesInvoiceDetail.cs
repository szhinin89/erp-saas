using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Modules.Sales.Entities;

public sealed class SalesInvoiceDetail : IMustHaveTenant
{
    public const int DescriptionMaxLen = 300;
    public const int NotesMaxLen = 300;
    public const int VatCodeMaxLen = 10;
    public const int IceCodeMaxLen = 10;
    public const int SkuMaxLen = 50;
    public const int ItemNameMaxLen = 254;
    public const int UomCodeMaxLen = 10;
    public const int VatNameMaxLen = 100;
    public const int IceNameMaxLen = 100;
    public const int WarehouseNameMaxLen = 150;
    public const int PriceListNameMaxLen = 150;
    public const int PricingSourceMaxLen = 50;
    public const int DiscountSourceMaxLen = 50;
    public const int DiscountDescriptionMaxLen = 300;
    public const int SelectionSourceMaxLen = 20;

    // ── Identity ────────────────────────────────────────────────────────
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InvoiceId { get; private set; }

    // ── Product Snapshot (immutable after creation) ─────────────────────
    public Guid? ItemId { get; private set; }
    public string Description { get; private set; } = null!;
    public string? SnapshotSku { get; private set; }
    public string? SnapshotItemName { get; private set; }

    // ── Bodega de despacho — obligatoria para ítems que controlan inventario;
    // una misma factura puede despachar líneas desde bodegas distintas. ──────
    public Guid? WarehouseId { get; private set; }

    // ── SALES-HISTORICAL-PRICING-SNAPSHOT-01 ────────────────────────────
    // Snapshot comercial histórico de la línea, congelado en el Draft (nunca recalculado en
    // Authorize — ver AuthorizeSalesInvoiceHandler, que solo toca impuestos vía ApplyTaxes).
    // Todos nullable: una línea creada antes de esta fase, o sin dato disponible al momento de
    // vender (p. ej. sin costo Kardex resuelto), queda null — nunca se fabrica un valor al leer.
    /// <summary>Nombre de la bodega de despacho al momento de vender (independiente de que la
    /// bodega luego cambie de nombre o se desactive).</summary>
    public string? WarehouseName { get; private set; }

    /// <summary>Costo unitario promedio (Kardex) vigente al momento de vender — solo lectura de
    /// <c>IAverageCostService</c>, nunca escribe/recalcula el costeo promedio.</summary>
    public decimal? UnitCostAtSale { get; private set; }

    /// <summary>Costo total de la línea (UnitCostAtSale × QuantityInBaseUom) al momento de vender.</summary>
    public decimal? TotalCostAtSale { get; private set; }

    /// <summary>Precio base/lista (PVP) resuelto por <c>IPricingResolver</c> ANTES de CUALQUIER
    /// descuento — automático (regla del Pricing Engine v2) o manual de línea
    /// (<see cref="DiscountPct"/>/<see cref="DiscountAmount"/>) — y antes de cualquier edición
    /// manual del precio facturado. Puede ser mayor que <see cref="UnitPrice"/> cuando aplicó un
    /// descuento (de regla y/o manual); son iguales solo cuando no hubo ningún descuento.</summary>
    public decimal? ListPriceAtSale { get; private set; }

    /// <summary>FK opcional a <c>PriceList</c> (Pricing Engine v2) — la lista efectivamente
    /// resuelta para esta línea al momento de vender.</summary>
    public Guid? PriceListId { get; private set; }

    /// <summary>Nombre visible de la lista de precios usada (snapshot — sobrevive a que la lista
    /// cambie de nombre después).</summary>
    public string? PriceListName { get; private set; }

    /// <summary>Origen del precio resuelto (p. ej. <c>PricingResult.RuleApplied</c> del Pricing
    /// Engine v2 — null cuando fue el precio base sin ajuste).</summary>
    public string? PricingSource { get; private set; }

    /// <summary>Origen del descuento aplicado a la línea (p. ej. "Manual" — descuento de línea
    /// ingresado por el cajero; este dominio no tiene hoy descuentos automáticos por regla/
    /// promoción, ver <see cref="DiscountPct"/>).</summary>
    public string? DiscountSource { get; private set; }

    /// <summary>Texto comercial legible del descuento aplicado (p. ej. "Descuento manual 5%") —
    /// distinto de <see cref="PricingSource"/>/<c>RuleDescription</c> del Pricing Engine, que
    /// describe el origen del PRECIO, no del descuento manual de línea.</summary>
    public string? DiscountDescription { get; private set; }

    /// <summary>
    /// SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: de qué candidato salió <see cref="PriceListId"/>/
    /// <see cref="PriceListName"/> — <c>"Customer"</c> (lista propia asignada al cliente),
    /// <c>"CompanyDefault"</c> (fallback a la lista default de la empresa) o <c>null</c> (PVP, sin
    /// ninguna lista aplicable al ítem). Snapshot de solo texto (nunca un enum de Pricing) a
    /// propósito — ERP.Domain no puede depender de ERP.Application.Modules.Pricing; el mapeo desde
    /// <c>PricingResult.SelectionSource</c> ocurre en <c>SalesLineBuilder</c> (capa Application),
    /// el único lugar que conoce ambos tipos. Es un dato independiente de
    /// <see cref="PriceListId"/>/<see cref="PriceListName"/>: sin él, no se puede distinguir
    /// históricamente "la lista propia del cliente" de "la lista default de la empresa que
    /// coincidió con esa asignación en ese momento" — una distinción que la configuración actual
    /// de <c>PriceList.IsDefault</c> no puede reconstruir después.
    /// </summary>
    public string? SelectionSource { get; private set; }

    // ── UoM ─────────────────────────────────────────────────────────────
    public Guid? PackagingLevelId { get; private set; }
    public string UomCode { get; private set; } = "UNIT";
    public string BaseUomCode { get; private set; } = "UNIT";
    public decimal ConversionFactor { get; private set; } = 1m;
    public decimal QuantityInBaseUom { get; private set; }

    // ── Quantity & Price (snapshot — never recalculated from master) ────
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal DiscountAmount { get; private set; }

    // ── VAT (fiscal snapshot) ───────────────────────────────────────────
    public string VatCode { get; private set; } = null!;
    public decimal VatRate { get; private set; }
    public decimal VatAmount { get; private set; }
    public string? SnapshotVatName { get; private set; }

    // ── ICE — TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Fase 3) ────────
    // Legacy compatibility mirror: solo lectura, derivados de _taxes — mismo patrón exacto que
    // IrbpnrCode/IrbpnrRate/IrbpnrAmount (abajo). Nunca se escriben directamente; ApplyTaxes() y
    // CalculateDocument() escriben únicamente a _taxes vía SetTaxRow/RemoveTaxRow.
    public string? IceCode => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.TaxRateCode;
    public decimal IceRate => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.Rate ?? 0m;
    public decimal IceAmount => _taxes.Where(t => t.TaxCode == IceSriTaxCode).Sum(t => t.TaxAmount);
    public string? SnapshotIceName =>
        _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.TaxName;

    /// <summary>
    /// TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3) — paridad con
    /// <see cref="ERP.Domain.Modules.Purchases.Entities.PurchaseInvoiceDetail.IceCalculationType"/>:
    /// <c>Percentage</c> (default) recalcula siempre <c>TaxableBase * IceRate / 100</c>; <c>Specific</c>
    /// fija <see cref="IceAmount"/> al monto exacto resuelto (p. ej. tarifa por unidad del catálogo
    /// SRI) y nunca lo recalcula desde una tarifa porcentual.
    /// </summary>
    public SriTaxCalculationType IceCalculationType =>
        _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.CalculationType
        ?? SriTaxCalculationType.Percentage;

    // ── Impuestos por línea (ADR-032 §3.3) — fuente de verdad; IVA/ICE/IRBPNR ──────────────────
    private readonly List<SalesInvoiceDetailTax> _taxes = new();
    public IReadOnlyList<SalesInvoiceDetailTax> Taxes => _taxes.AsReadOnly();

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

    // ── Meta ────────────────────────────────────────────────────────────
    public string? Notes { get; private set; }
    public short SortOrder { get; private set; }
    public bool IsFrozen { get; private set; }

    /// <summary>
    /// ADR-053 — la línea cambió su configuración tributaria o su descuento y sus importes aún no
    /// se han recalculado con el documento. No se persiste: una línea cargada conserva los importes
    /// con que fue guardada. La factura no se emite con líneas pendientes de cálculo.
    /// </summary>
    public bool RequiresCalculation => _requiresCalculation;

    private bool _requiresCalculation;

    // ── Calculated (NOT persisted) ──────────────────────────────────────
    public decimal LineSubtotal => Quantity * UnitPrice;

    /// <summary>
    /// Subtotal BRUTO (antes de descuento) de la línea: base + descuento persistidos. Mantiene el
    /// "waterfall" Subtotal → Descuento → impuestos → Total que consumen el recibo y el XML, y
    /// garantiza <c>SalesInvoice.Subtotal − SalesInvoice.TotalDiscount = Σ TaxableBase</c>.
    /// </summary>
    public decimal LineSubtotalRounded => TaxableBase + DiscountAmount;

    /// <summary>
    /// ADR-053 §8 — base comercial definitiva de la línea, leída de su fila de IVA persistida
    /// (única fuente; nunca se recalcula desde cantidad, precio o descuento). La fila de IVA guarda
    /// siempre la base comercial de la línea (sin ICE): así la escribe <see cref="CalculateDocument"/>
    /// y así la escribía el cálculo anterior, que la reescribía al congelar la línea.
    /// </summary>
    public decimal TaxableBase =>
        (_taxes.FirstOrDefault(t => t.TaxCode == VatSriTaxCode)
            ?? throw new InvalidOperationException(
                "Invariante violada: la línea de venta no tiene configuración ni importes de IVA."
            )).TaxableBase;

    /// <summary>
    /// Total de la línea: base + impuestos definitivos ya redondeados (IRBPNR incluido, ADR-032
    /// §3.3). Suma de importes fiscales: no vuelve a redondear.
    /// </summary>
    public decimal TaxInclusiveTotal => TaxableBase + IceAmount + VatAmount + IrbpnrAmount;

    /// <summary>
    /// ADR-053 §15 — importes definitivos persistidos de la línea (cantidad, descuento, base y cada
    /// impuesto por código y tarifa): punto de partida del saldo devolvible. Nunca se recalculan.
    /// </summary>
    public FiscalLineBalance FiscalBalance =>
        _requiresCalculation
            ? throw new InvalidOperationException(
                $"Invariante violada: la línea '{Description}' tiene importes sin calcular."
            )
            : new FiscalLineBalance(
                Quantity,
                DiscountAmount,
                TaxableBase,
                _taxes.Select(t => new FiscalTaxBalance(t.TaxCode, t.TaxRateCode, t.TaxAmount)).ToList()
            );

    /// <summary>
    /// ADR-053 etapa 5 — importes que la línea declara en el comprobante electrónico, leídos de sus
    /// valores persistidos (<see cref="SriTaxCalculator.DeclareLine"/>): nunca se recalculan.
    /// </summary>
    public FiscalLineResult DeclaredFiscalLine(int lineNumber) =>
        SriTaxCalculator.DeclareLine(
            lineNumber,
            DiscountAmount,
            TaxableBase,
            QuantityInBaseUom,
            _taxes
                .Select(t => new FiscalPersistedTax(
                    t.TaxCode,
                    t.TaxRateCode,
                    t.CalculationType,
                    t.Rate
                        ?? throw new InvalidOperationException(
                            $"Invariante violada: el impuesto {t.TaxCode}/{t.TaxRateCode} de la línea '{Description}' no tiene tarifa."
                        ),
                    t.TaxAmount
                ))
                .ToList()
        );

    // ── Constructor ─────────────────────────────────────────────────────
    private SalesInvoiceDetail() { }

    // ── Factory ─────────────────────────────────────────────────────────
    public static SalesInvoiceDetail Create(
        Guid invoiceId,
        Guid tenantId,
        string description,
        decimal quantity,
        decimal unitPrice,
        string vatCode,
        string uomCode,
        Guid? itemId = null,
        string? notes = null,
        decimal discountPct = 0,
        string? iceCode = null,
        string? snapshotSku = null,
        string? snapshotItemName = null,
        decimal conversionFactor = 1m,
        Guid? warehouseId = null,
        string? baseUomCode = null,
        Guid? packagingLevelId = null,
        int quantityDecimals = FiscalPrecision.Quantity
    )
    {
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
        if (conversionFactor <= 0)
            throw new ArgumentException(
                "El factor de conversión debe ser mayor a cero.",
                nameof(conversionFactor)
            );
        if (string.IsNullOrWhiteSpace(baseUomCode ?? uomCode))
            throw new ArgumentException(
                "La unidad base de inventario es obligatoria.",
                nameof(baseUomCode)
            );
        if (packagingLevelId == Guid.Empty)
            throw new ArgumentException(
                "El nivel de empaque no es válido.",
                nameof(packagingLevelId)
            );

        var line = new SalesInvoiceDetail
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            InvoiceId = invoiceId,
            ItemId = itemId,
            WarehouseId = warehouseId,
            Description = description.Trim(),
            SnapshotSku = snapshotSku?.Trim(),
            SnapshotItemName = snapshotItemName?.Trim(),
            PackagingLevelId = packagingLevelId,
            UomCode = uomCode.Trim().ToUpperInvariant(),
            BaseUomCode = (baseUomCode ?? uomCode).Trim().ToUpperInvariant(),
            ConversionFactor = conversionFactor,
            Quantity = quantity,
            // ERP-PRECISION-OPERATIONAL-05B: escala de cantidad operativa = quantityDecimals de la
            // política de la empresa (la resuelve Application; el default preserva el histórico).
            QuantityInBaseUom = Math.Round(
                quantity * conversionFactor,
                quantityDecimals,
                MidpointRounding.AwayFromZero
            ),
            UnitPrice = unitPrice,
            DiscountPct = discountPct,
            VatCode = vatCode.Trim(),
            Notes = notes?.Trim(),
            IsFrozen = false,
        };
        // Solo el código se conoce en Create() (tarifa/nombre llegan con ApplyTaxes): se registra
        // como fila inicial sin tarifa para que IceCode sea consultable de inmediato. Sin ApplyTaxes
        // la línea no puede calcularse (CalculateDocument rechaza un ICE sin tarifa del catálogo).
        var normalizedIceCode = OptionalCode.Normalize(iceCode);
        if (!string.IsNullOrWhiteSpace(normalizedIceCode))
            line.SetTaxRow(
                IceSriTaxCode,
                normalizedIceCode,
                "ICE",
                null,
                SriTaxCalculationType.Percentage,
                0m,
                0m
            );
        return line;
    }

    // ── Tax configuration (ADR-053 §5) ──────────────────────────────────
    /// <summary>
    /// ADR-053 §5 — aplica a la línea la configuración tributaria resuelta del catálogo oficial
    /// (IVA y, si corresponde, ICE): códigos, nombres, tipo de cálculo y tarifa — porcentaje, o valor
    /// unitario por unidad base para un ICE específico. No calcula importes: los calcula únicamente
    /// <see cref="CalculateDocument"/> sobre el documento completo; hasta entonces la línea queda sin
    /// importes. Un ICE mixto o sin su valor de catálogo se rechaza (sin valores de respaldo).
    /// </summary>
    public void ApplyTaxes(
        string vatCode,
        decimal vatRate,
        string? vatName,
        string? iceCode,
        decimal iceRate,
        string? iceName,
        SriTaxCalculationType iceCalculationType = SriTaxCalculationType.Percentage,
        decimal? iceUnitValue = null
    )
    {
        EnsureNotFrozen();
        if (string.IsNullOrWhiteSpace(vatCode))
            throw new ArgumentException("El código IVA es obligatorio.", nameof(vatCode));
        if (vatRate < 0)
            throw new ArgumentException("La tasa IVA no puede ser negativa.", nameof(vatRate));
        if (iceRate < 0)
            throw new ArgumentException("La tasa ICE no puede ser negativa.", nameof(iceRate));

        VatCode = vatCode.Trim();
        VatRate = vatRate;
        SnapshotVatName = vatName?.Trim();
        VatAmount = 0m;
        DiscountAmount = 0m;
        _requiresCalculation = true;
        SetTaxRow(
            VatSriTaxCode,
            VatCode,
            string.IsNullOrWhiteSpace(SnapshotVatName) ? "IVA" : SnapshotVatName,
            VatRate,
            SriTaxCalculationType.Percentage,
            0m,
            0m
        );

        var normalizedIceCode = OptionalCode.Normalize(iceCode);
        if (string.IsNullOrWhiteSpace(normalizedIceCode))
        {
            RemoveTaxRow(IceSriTaxCode);
            return;
        }
        SetTaxRow(
            IceSriTaxCode,
            normalizedIceCode,
            string.IsNullOrWhiteSpace(iceName) ? "ICE" : iceName.Trim(),
            CatalogRate(IceSriTaxCode, iceCalculationType, iceRate, iceUnitValue),
            iceCalculationType,
            0m,
            0m
        );
    }

    /// <summary>
    /// ADR-053 §5 — aplica la configuración del IRBPNR resuelta del catálogo oficial (o la retira
    /// con <paramref name="irbpnrCode"/> nulo). <paramref name="rate"/> es el porcentaje o el valor
    /// unitario según <paramref name="calculationType"/>. No calcula importes.
    /// </summary>
    public void ApplyIrbpnr(
        string? irbpnrCode,
        string? irbpnrName,
        SriTaxCalculationType calculationType,
        decimal? rate
    )
    {
        EnsureNotFrozen();
        _requiresCalculation = true;
        var normalizedCode = OptionalCode.Normalize(irbpnrCode);
        if (string.IsNullOrWhiteSpace(normalizedCode))
        {
            RemoveTaxRow(IrbpnrSriTaxCode);
            return;
        }
        SetTaxRow(
            IrbpnrSriTaxCode,
            normalizedCode,
            string.IsNullOrWhiteSpace(irbpnrName) ? "IRBPNR" : irbpnrName.Trim(),
            CatalogRate(
                IrbpnrSriTaxCode,
                calculationType,
                calculationType == SriTaxCalculationType.Percentage ? rate : null,
                calculationType == SriTaxCalculationType.Specific ? rate : null
            ),
            calculationType,
            0m,
            0m
        );
    }

    /// <summary>Tarifa de catálogo según el tipo de cálculo (porcentaje o valor unitario); nunca un valor de respaldo.</summary>
    private static decimal CatalogRate(
        string taxCode,
        SriTaxCalculationType calculationType,
        decimal? percentage,
        decimal? unitValue
    )
    {
        var rate = calculationType switch
        {
            SriTaxCalculationType.Percentage => percentage,
            SriTaxCalculationType.Specific => unitValue,
            _ => throw new DomainRuleViolationException(
                $"El impuesto {taxCode} de cálculo {calculationType} no habilita cálculo operativo."
            ),
        };
        if (rate is null or < 0)
            throw new DomainRuleViolationException(
                $"El impuesto {taxCode} no tiene una tarifa válida en el catálogo para el cálculo {calculationType}."
            );
        return rate.Value;
    }

    // ── Discount ────────────────────────────────────────────────────────
    /// <summary>Fija el porcentaje de descuento; el importe lo calcula el documento (<see cref="CalculateDocument"/>).</summary>
    internal void SetDiscountPct(decimal pct)
    {
        EnsureNotFrozen();
        if (pct is < 0 or > 100)
            throw new ArgumentException("El descuento debe estar entre 0 y 100.", nameof(pct));
        DiscountPct = pct;
        _requiresCalculation = true;
    }

    // ── Document calculation (ADR-053) ──────────────────────────────────
    /// <summary>
    /// ADR-053 — único punto en que las líneas de venta (factura o pedido) obtienen sus importes:
    /// calcula el documento completo con <see cref="SriTaxCalculator.CalculateDocument"/> (criterio
    /// Eh: precisión interna exacta, impuestos consolidados por código y tarifa, un redondeo fiscal
    /// por importe definitivo, reparto determinista) y escribe en cada línea su descuento, su base y
    /// sus impuestos. El número de línea es la posición en <paramref name="lines"/>.
    /// </summary>
    public static FiscalDocumentResult CalculateDocument(
        IReadOnlyList<SalesInvoiceDetail> lines,
        FiscalOperationalScale scale
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        var result = SriTaxCalculator.CalculateDocument(
            lines.Select((line, index) => line.ToFiscalInput(index + 1)).ToList(),
            scale
        );
        for (var index = 0; index < lines.Count; index++)
            lines[index].ApplyFiscalResult(result.Lines.Single(r => r.LineNumber == index + 1));
        return result;
    }

    /// <summary>
    /// ADR-053 etapa 7 — precio unitario sin impuestos que, con la cantidad y la configuración
    /// tributaria de <paramref name="line"/>, se acerca al total objetivo
    /// (<see cref="SriTaxCalculator.QuoteUnitPriceForTotal"/>). No modifica la línea.
    /// </summary>
    public static FiscalUnitPriceQuote QuoteUnitPriceForTotal(
        SalesInvoiceDetail line,
        decimal targetTotal,
        FiscalOperationalScale scale
    )
    {
        ArgumentNullException.ThrowIfNull(line);
        return SriTaxCalculator.QuoteUnitPriceForTotal(targetTotal, line.ToFiscalInput(1), scale);
    }

    private FiscalLineInput ToFiscalInput(int lineNumber)
    {
        EnsureNotFrozen();
        var vat =
            _taxes.FirstOrDefault(t => t.TaxCode == VatSriTaxCode)
            ?? throw new InvalidOperationException(
                $"Invariante violada: la línea '{Description}' no tiene configuración tributaria de IVA."
            );
        return new FiscalLineInput(
            lineNumber,
            Quantity,
            QuantityInBaseUom,
            UnitPrice,
            DiscountPct,
            new FiscalVatInput(
                vat.TaxRateCode,
                vat.Rate
                    ?? throw new InvalidOperationException(
                        $"Invariante violada: la línea '{Description}' no tiene tarifa de IVA."
                    )
            ),
            SpecialTaxInput(IceSriTaxCode),
            SpecialTaxInput(IrbpnrSriTaxCode)
        );
    }

    private FiscalSpecialTaxInput? SpecialTaxInput(string taxCode)
    {
        var row = _taxes.FirstOrDefault(t => t.TaxCode == taxCode);
        return row is null
            ? null
            : new FiscalSpecialTaxInput(
                row.TaxRateCode,
                row.CalculationType,
                row.CalculationType == SriTaxCalculationType.Percentage ? row.Rate : null,
                row.CalculationType == SriTaxCalculationType.Specific ? row.Rate : null
            );
    }

    /// <summary>
    /// Escribe los importes definitivos. Toda fila de impuesto guarda como base la base comercial de
    /// la línea (mismo significado que en los documentos históricos); la base declarada del IVA
    /// (base + ICE) la componen sus consumidores con valores persistidos.
    /// </summary>
    private void ApplyFiscalResult(FiscalLineResult result)
    {
        DiscountAmount = result.DiscountAmount;
        _requiresCalculation = false;
        foreach (var tax in result.Taxes)
        {
            var row = _taxes.First(t => t.TaxCode == tax.TaxCode);
            SetTaxRow(
                tax.TaxCode,
                row.TaxRateCode,
                row.TaxName,
                row.Rate,
                row.CalculationType,
                result.TaxableBase,
                tax.Amount
            );
            if (tax.TaxCode == VatSriTaxCode)
                VatAmount = tax.Amount;
        }
    }

    // ── Historical Commercial Snapshot (SALES-HISTORICAL-PRICING-SNAPSHOT-01) ──────────────
    /// <summary>
    /// Congela en la línea el snapshot comercial resuelto en el momento de capturar/recalcular el
    /// Draft (pricing/costing/bodega vigentes en ese instante) — llamado únicamente desde
    /// <c>SalesLineBuilder</c> (Create/Update Draft). <b>Nunca</b> se invoca desde Authorize: una
    /// vez fijado aquí, el valor queda tal cual hasta que la línea se reemplace (nueva línea del
    /// mismo Draft) o se congele (<see cref="Freeze"/>, que no lo modifica). Todos los parámetros
    /// nullable — ausencia de dato real nunca se rellena con un valor inventado.
    /// </summary>
    public void SetHistoricalSnapshot(
        string? warehouseName,
        decimal? unitCostAtSale,
        decimal? totalCostAtSale,
        decimal? listPriceAtSale,
        Guid? priceListId,
        string? priceListName,
        string? pricingSource,
        string? discountSource,
        string? discountDescription,
        string? selectionSource = null
    )
    {
        EnsureNotFrozen();
        WarehouseName = string.IsNullOrWhiteSpace(warehouseName) ? null : warehouseName.Trim();
        UnitCostAtSale = unitCostAtSale;
        TotalCostAtSale = totalCostAtSale;
        ListPriceAtSale = listPriceAtSale;
        PriceListId = priceListId;
        PriceListName = string.IsNullOrWhiteSpace(priceListName) ? null : priceListName.Trim();
        PricingSource = string.IsNullOrWhiteSpace(pricingSource) ? null : pricingSource.Trim();
        DiscountSource = string.IsNullOrWhiteSpace(discountSource) ? null : discountSource.Trim();
        DiscountDescription = string.IsNullOrWhiteSpace(discountDescription)
            ? null
            : discountDescription.Trim();
        SelectionSource = string.IsNullOrWhiteSpace(selectionSource)
            ? null
            : selectionSource.Trim();
    }

    // ── Sort ────────────────────────────────────────────────────────────
    internal void SetSortOrder(short order)
    {
        EnsureNotFrozen();
        SortOrder = order;
    }

    // ── Freeze (called once on Authorize — irreversible) ────────────────
    internal void Freeze()
    {
        if (IsFrozen)
            return;
        IsFrozen = true;
    }

    // ── Invariant Guards ────────────────────────────────────────────────
    private void EnsureNotFrozen()
    {
        if (IsFrozen)
            throw new DomainRuleViolationException(
                "La línea de venta está autorizada y no puede ser modificada."
            );
    }

    private void SetTaxRow(
        string taxCode,
        string taxRateCode,
        string taxName,
        decimal? rate,
        SriTaxCalculationType calculationType,
        decimal taxableBase,
        decimal taxAmount
    )
    {
        _taxes.RemoveAll(t => t.TaxCode == taxCode);
        _taxes.Add(
            SalesInvoiceDetailTax.Create(
                Id,
                TenantId,
                taxCode,
                taxRateCode,
                taxName,
                rate,
                calculationType,
                taxableBase,
                taxAmount,
                SalesTaxSource.Calculated
            )
        );
    }

    private void RemoveTaxRow(string taxCode) => _taxes.RemoveAll(t => t.TaxCode == taxCode);
}
