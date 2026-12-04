using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Common;

/// <summary>
/// ADR-053 §2/§5 — importes definitivos (declarados) de un documento de venta calculados por
/// <see cref="SriTaxCalculator.CalculateDocument"/>. Todos los importes tienen la escala fiscal
/// <see cref="FiscalPrecision.TaxAmount"/>. Invariantes garantizadas por construcción:
/// Σ líneas = grupo por (código, codigoPorcentaje); Subtotal = Σ <see cref="FiscalLineResult.TaxableBase"/>;
/// Total = Subtotal + TotalTax; en cada línea GrossAmount − DiscountAmount = TaxableBase.
/// </summary>
public sealed record FiscalDocumentResult(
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
/// ADR-053 etapa 7 — precio unitario sin impuestos derivado de un total objetivo y el resultado
/// oficial que produce. <see cref="Representable"/> es falso cuando, con la escala de precio de la
/// política, ningún precio de esa derivación reproduce exactamente el objetivo.
/// </summary>
public sealed record FiscalUnitPriceQuote(decimal UnitPrice, FiscalDocumentResult Result, bool Representable);
