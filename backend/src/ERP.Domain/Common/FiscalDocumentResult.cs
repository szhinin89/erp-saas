using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Common;

/// <summary>
/// ADR-053 §2/§5 — resultado de <see cref="SriTaxCalculator.DeclareDocument"/> (también al final de
/// <see cref="SriTaxCalculator.CalculateDocument"/>), con dos conceptos separados y nunca intercambiables:
/// <list type="bullet">
/// <item><see cref="Exact"/> — resultado matemático de la fórmula oficial, en decimal y sin ningún
/// redondeo ni traslado de centavos: la autoridad comercial que se persiste en las líneas.</item>
/// <item>El resto de miembros — proyección declarada (monetaria) del comprobante, con la escala fiscal
/// <see cref="FiscalPrecision.TaxAmount"/>. Invariantes garantizadas por construcción:
/// Σ líneas = grupo por (código, codigoPorcentaje); Subtotal = Σ <see cref="FiscalLineResult.TaxableBase"/>;
/// Total = Subtotal + TotalTax; en cada línea GrossAmount − DiscountAmount = TaxableBase. El total
/// declarado puede diferir del total matemático redondeado (<see cref="FiscalExactDocument.RoundedTotal"/>):
/// su conciliación está pendiente de decisión (ADR-053).</item>
/// </list>
/// </summary>
public sealed record FiscalDocumentResult(
    FiscalExactDocument Exact,
    IReadOnlyList<FiscalLineResult> Lines,
    IReadOnlyList<FiscalTaxGroupResult> TaxGroups,
    decimal GrossAmount,
    decimal TotalDiscount,
    decimal Subtotal,
    decimal TotalTax,
    decimal Total
);

/// <summary>Importes declarados de una línea.</summary>
/// <param name="LineNumber">Ordinal de la línea en la entrada.</param>
/// <param name="GrossAmount">r2(cantidad × precio).</param>
/// <param name="DiscountAmount">GrossAmount − TaxableBase (≥ 0; 0 sin descuento).</param>
/// <param name="TaxableBase">Precio total sin impuestos: r2(base interna exacta).</param>
/// <param name="Taxes">Impuestos de la línea, repartidos desde su grupo (orden: código SRI).</param>
public sealed record FiscalLineResult(
    int LineNumber,
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal TaxableBase,
    IReadOnlyList<FiscalTaxResult> Taxes
)
{
    public decimal TotalTax => Taxes.Sum(t => t.Amount);
    public decimal Total => TaxableBase + TotalTax;
}

/// <summary>Impuesto de una línea.</summary>
/// <param name="TaxCode">Código de impuesto SRI (<c>SriTaxCategoryCodes</c>).</param>
/// <param name="RateCode">codigoPorcentaje del catálogo.</param>
/// <param name="CalculationType">Tipo de cálculo del catálogo (IVA: siempre porcentual).</param>
/// <param name="Rate">Porcentaje (impuesto porcentual) o valor unitario (impuesto específico) del catálogo.</param>
/// <param name="TaxableBase">Base declarada monetaria: TaxableBase de la línea; para el IVA, más el ICE declarado de la línea.</param>
/// <param name="SpecificUnits">Unidades base sobre las que se aplicó el valor unitario (solo impuestos específicos).</param>
/// <param name="Amount">Monto repartido desde el grupo.</param>
public sealed record FiscalTaxResult(
    string TaxCode,
    string RateCode,
    SriTaxCalculationType CalculationType,
    decimal Rate,
    decimal TaxableBase,
    decimal? SpecificUnits,
    decimal Amount
);

/// <summary>Impuesto consolidado del documento por (código, codigoPorcentaje).</summary>
/// <param name="TaxCode">Código de impuesto SRI (<c>SriTaxCategoryCodes</c>).</param>
/// <param name="RateCode">codigoPorcentaje del catálogo.</param>
/// <param name="CalculationType">Tipo de cálculo del catálogo.</param>
/// <param name="Rate">Porcentaje o valor unitario del catálogo.</param>
/// <param name="TaxableBase">Σ bases declaradas de sus líneas.</param>
/// <param name="Amount">r2(Σ impuesto interno exacto de sus líneas).</param>
public sealed record FiscalTaxGroupResult(
    string TaxCode,
    string RateCode,
    SriTaxCalculationType CalculationType,
    decimal Rate,
    decimal TaxableBase,
    decimal Amount
);

/// <summary>
/// ADR-053 §3 — resultado matemático exacto del documento (fórmula oficial, decimal, sin redondeos):
/// bruto = precio × cantidad; descuento = bruto × % / 100; base = bruto − descuento; ICE e IRBPNR
/// según su modalidad; IVA = (base + ICE) × tarifa / 100; total de línea = base + ICE + IVA + IRBPNR;
/// cada importe del documento = Σ de sus líneas exactas.
/// </summary>
public sealed record FiscalExactDocument(
    IReadOnlyList<FiscalExactLine> Lines,
    IReadOnlyList<FiscalExactTaxGroup> TaxGroups,
    decimal GrossAmount,
    decimal TotalDiscount,
    decimal Subtotal,
    decimal TotalTax,
    decimal Total
)
{
    /// <summary>
    /// Total matemático redondeado: un único redondeo monetario del total exacto. No es el total
    /// declarado del comprobante (<see cref="FiscalDocumentResult.Total"/>).
    /// </summary>
    public decimal RoundedTotal => Math.Round(Total, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero);
}

/// <summary>Línea exacta: importes de la fórmula oficial, sin redondear.</summary>
public sealed record FiscalExactLine(
    int LineNumber,
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal TaxableBase,
    IReadOnlyList<FiscalExactTax> Taxes
)
{
    public decimal TotalTax => Taxes.Sum(t => t.Amount);
    public decimal Total => TaxableBase + TotalTax;
}

/// <summary>Impuesto exacto de una línea.</summary>
/// <param name="TaxableBase">Base exacta del impuesto: para el IVA, base + ICE exacto; IRBPNR específico: unidades base.</param>
/// <param name="Amount">Importe exacto según la modalidad del catálogo.</param>
public sealed record FiscalExactTax(
    string TaxCode,
    string RateCode,
    SriTaxCalculationType CalculationType,
    decimal Rate,
    decimal TaxableBase,
    decimal? SpecificUnits,
    decimal Amount
);

/// <summary>Impuesto exacto del documento por (código, codigoPorcentaje): Σ bases y Σ importes exactos de sus líneas.</summary>
public sealed record FiscalExactTaxGroup(
    string TaxCode,
    string RateCode,
    SriTaxCalculationType CalculationType,
    decimal Rate,
    decimal TaxableBase,
    decimal Amount
);

/// <summary>
/// ADR-053 etapa 7 — precio unitario sin impuestos derivado de un total objetivo y el resultado
/// oficial que produce. <see cref="Representable"/> es falso cuando, con la escala de precio de la
/// política, ningún precio de esa derivación reproduce exactamente el objetivo.
/// </summary>
public sealed record FiscalUnitPriceQuote(decimal UnitPrice, FiscalDocumentResult Result, bool Representable);
