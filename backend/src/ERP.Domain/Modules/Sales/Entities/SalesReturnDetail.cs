using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Línea de una <see cref="SalesReturn"/>. Hereda el snapshot (producto, presentación, precio,
/// códigos y tarifas) de la línea de factura original — nunca resuelve impuestos contra el ítem
/// vigente (Infraestructura CLOSED — Configuración Tributaria). Sus importes (descuento, base e
/// impuestos) son monetarios: se asignan del saldo declarado pendiente de la línea original (ADR-053
/// §15, <see cref="SriTaxCalculator.AllocatePending"/>), de modo que lo reembolsado nunca supera lo
/// declarado en la factura; nunca se recalculan desde cantidad × precio.
/// </summary>
public sealed class SalesReturnDetail : IMustHaveTenant
{
    public const int DescriptionMaxLen = 300;
    public const int VatCodeMaxLen = 10;
    public const int IceCodeMaxLen = 10;
    public const int SkuMaxLen = 50;
    public const int ItemNameMaxLen = 254;
    public const int UomCodeMaxLen = 10;

    // ── Identity ────────────────────────────────────────────────────────
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ReturnId { get; private set; }

    /// <summary>Trazabilidad línea a línea contra la factura original.</summary>
    public Guid OriginalInvoiceDetailId { get; private set; }

    // ── Product Snapshot (immutable — heredado de la línea original) ────
    public Guid? ItemId { get; private set; }
    public string Description { get; private set; } = null!;
    public string? SnapshotSku { get; private set; }
    public string? SnapshotItemName { get; private set; }
    public Guid? WarehouseId { get; private set; }
    public Guid? PackagingLevelId { get; private set; }
    public string UomCode { get; private set; } = "UNIT";
    public string BaseUomCode { get; private set; } = "UNIT";
    public decimal ConversionFactor { get; private set; } = 1m;
    public decimal QuantityInBaseUom { get; private set; }

    // ── Quantity & Price (snapshot heredado — nunca recalculado contra el ítem) ──
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal DiscountAmount { get; private set; }

    // ── VAT (snapshot heredado de la factura original) ──────────────────
    public string VatCode { get; private set; } = null!;
    public decimal VatRate { get; private set; }
    public decimal VatAmount { get; private set; }

    // ── ICE — TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Fase 3) ────────
    // Solo lectura, derivados de _taxes — mismo patrón que IrbpnrCode/IrbpnrRate/IrbpnrAmount.
    public string? IceCode => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.TaxRateCode;
    public decimal IceRate => _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.Rate ?? 0m;
    public decimal IceAmount => _taxes.Where(t => t.TaxCode == IceSriTaxCode).Sum(t => t.TaxAmount);

    /// <summary>Tipo de cálculo del ICE heredado de la línea de factura original.</summary>
    public SriTaxCalculationType IceCalculationType =>
        _taxes.FirstOrDefault(t => t.TaxCode == IceSriTaxCode)?.CalculationType
        ?? SriTaxCalculationType.Percentage;

    public bool IsFrozen { get; private set; }

    // ── Impuestos por línea (ADR-032 §3.3, Subfase 5D-3) — fuente de verdad; IVA/ICE/IRBPNR ──────
    private readonly List<SalesReturnDetailTax> _taxes = new();
    public IReadOnlyList<SalesReturnDetailTax> Taxes => _taxes.AsReadOnly();

    private const string VatSriTaxCode = SriTaxCategoryCodes.Vat;
    private const string IceSriTaxCode = SriTaxCategoryCodes.Ice;
    private const string IrbpnrSriTaxCode = SriTaxCategoryCodes.Irbpnr;

    /// <summary>IRBPNR nunca se trata como ICE — código, catálogo y resolución siempre separados.</summary>
    public string? IrbpnrCode =>
        _taxes.FirstOrDefault(t => t.TaxCode == IrbpnrSriTaxCode)?.TaxRateCode;
    public decimal? IrbpnrRate => _taxes.FirstOrDefault(t => t.TaxCode == IrbpnrSriTaxCode)?.Rate;
    public decimal IrbpnrAmount =>
        _taxes.Where(t => t.TaxCode == IrbpnrSriTaxCode).Sum(t => t.TaxAmount);

    // ── Importes definitivos (ADR-053 §15) ──────────────────────────────
    /// <summary>
    /// Base comercial de la línea devuelta (precio total sin impuestos, neto de descuento), asignada
    /// del saldo pendiente de la línea original y persistida (<c>sales_return_details.taxable_base</c>,
    /// numeric(18,2)). Las bases tributarias por impuesto se componen de valores persistidos: IVA =
    /// base + ICE; ICE/IRBPNR porcentual = base; específico = unidades base.
    /// </summary>
    public decimal TaxableBase { get; private set; }

    /// <summary>Bruto de la línea devuelta: base + descuento asignados (puede diferir de cantidad × precio, ADR-053 §15).</summary>
    public decimal LineSubtotal => TaxableBase + DiscountAmount;

    /// <summary>Total de la línea: base + impuestos asignados ya redondeados; no vuelve a redondear.</summary>
    public decimal TaxInclusiveTotal => TaxableBase + _taxes.Sum(t => t.TaxAmount);

    /// <summary>Importes asignados de la línea (cantidad, descuento, base e impuestos por código y tarifa).</summary>
    public FiscalLineBalance FiscalBalance =>
        new(
            Quantity,
            DiscountAmount,
            TaxableBase,
            _taxes.Select(t => new FiscalTaxBalance(t.TaxCode, t.TaxRateCode, t.TaxAmount)).ToList()
        );

    /// <summary>
    /// ADR-053 — línea reconstruida de sus importes asignados y persistidos
    /// (<see cref="SriTaxCalculator.PersistedLine"/>): entrada de la proyección de la Nota de Crédito,
    /// que la declara tal cual (sus importes ya son centavos). Las unidades del impuesto específico son
    /// las de la presentación heredada de la venta original.
    /// </summary>
    public FiscalExactLine ExactFiscalLine(int lineNumber) =>
        SriTaxCalculator.PersistedLine(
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

    private SalesReturnDetail() { }

    /// <summary>
    /// ADR-053 §15 — única regla de importes de una línea devuelta: parte asignada a
    /// <paramref name="quantity"/> del saldo declarado pendiente (<paramref name="originalDeclared"/>,
    /// <c>SalesInvoice.DeclaredBalance</c>, − <paramref name="alreadyReturned"/>). La consumen
    /// <see cref="Create"/> y la revalidación bajo lock al autorizar.
    /// </summary>
    public static FiscalLineBalance Allocate(
        FiscalLineBalance originalDeclared,
        FiscalLineBalance alreadyReturned,
        decimal quantity
    )
    {
        ArgumentNullException.ThrowIfNull(originalDeclared);
        ArgumentNullException.ThrowIfNull(alreadyReturned);
        return SriTaxCalculator.AllocatePending(originalDeclared.Minus(alreadyReturned), quantity);
    }

    // ── Factory ─────────────────────────────────────────────────────────
    /// <summary>
    /// ADR-053 §15 — crea la línea devuelta de <paramref name="quantity"/> unidades de
    /// <paramref name="originalLine"/>. Hereda su snapshot (producto, presentación, precio,
    /// porcentaje de descuento, códigos y tarifas) y recibe los importes que
    /// <see cref="SriTaxCalculator.AllocatePending"/> asigna del saldo declarado pendiente:
    /// <paramref name="originalDeclared"/> − <paramref name="alreadyReturned"/> (devoluciones
    /// autorizadas). Nunca recalcula desde el precio, el descuento ni el catálogo vigente.
    /// </summary>
    public static SalesReturnDetail Create(
        Guid returnId,
        Guid tenantId,
        SalesInvoiceDetail originalLine,
        FiscalLineBalance originalDeclared,
        FiscalLineBalance alreadyReturned,
        decimal quantity,
        int quantityDecimals
    )
    {
        ArgumentNullException.ThrowIfNull(originalLine);
        ArgumentNullException.ThrowIfNull(originalDeclared);
        ArgumentNullException.ThrowIfNull(alreadyReturned);
        if (quantity <= 0)
            throw new ArgumentException(
                "La cantidad devuelta debe ser mayor a cero.",
                nameof(quantity)
            );

        var assigned = Allocate(originalDeclared, alreadyReturned, quantity);

        var line = new SalesReturnDetail
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ReturnId = returnId,
            OriginalInvoiceDetailId = originalLine.Id,
            ItemId = originalLine.ItemId,
            WarehouseId = originalLine.WarehouseId,
            PackagingLevelId = originalLine.PackagingLevelId,
            Description = originalLine.Description,
            SnapshotSku = originalLine.SnapshotSku,
            SnapshotItemName = originalLine.SnapshotItemName,
            UomCode = originalLine.UomCode,
            BaseUomCode = originalLine.BaseUomCode,
            ConversionFactor = originalLine.ConversionFactor,
            // ERP-PRECISION-OPERATIONAL-05B: ver SalesInvoiceDetail.Create.
            QuantityInBaseUom = Math.Round(
                quantity * originalLine.ConversionFactor,
                quantityDecimals,
                MidpointRounding.AwayFromZero
            ),
            Quantity = quantity,
            UnitPrice = originalLine.UnitPrice,
            DiscountPct = originalLine.DiscountPct,
            DiscountAmount = assigned.DiscountAmount,
            TaxableBase = assigned.TaxableBase,
            VatCode = originalLine.VatCode,
            VatRate = originalLine.VatRate,
            IsFrozen = false,
        };

        foreach (var tax in originalLine.Taxes)
        {
            var amount = assigned.AmountOf(tax.TaxCode, tax.TaxRateCode);
            line._taxes.Add(
                SalesReturnDetailTax.Create(
                    line.Id,
                    tenantId,
                    tax.TaxCode,
                    tax.TaxRateCode,
                    tax.TaxName,
                    tax.Rate,
                    tax.CalculationType,
                    amount
                )
            );
            if (tax.TaxCode == VatSriTaxCode)
                line.VatAmount = amount;
        }

        return line;
    }

    // ── Freeze (called once on SalesReturn.Authorize — irreversible) ────
    internal void Freeze()
    {
        IsFrozen = true;
    }
}
