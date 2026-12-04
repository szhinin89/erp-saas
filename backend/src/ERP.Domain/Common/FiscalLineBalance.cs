namespace ERP.Domain.Common;

/// <summary>
/// ADR-053 §7/§15 — importes exactos de una línea de venta (fórmula oficial, sin redondear), tal como
/// están persistidos: cantidad, descuento, base comercial (precio total sin impuestos) y cada impuesto
/// por código y tarifa. Describe la línea original de una factura, lo ya devuelto contra ella, su
/// saldo pendiente o la parte asignada a una devolución. El bruto no se guarda: es base + descuento.
/// </summary>
public sealed record FiscalLineBalance(
    decimal Quantity,
    decimal DiscountAmount,
    decimal TaxableBase,
    IReadOnlyList<FiscalTaxBalance> Taxes
)
{
    public static FiscalLineBalance None { get; } = new(0m, 0m, 0m, []);

    public decimal GrossAmount => TaxableBase + DiscountAmount;

    public decimal AmountOf(string taxCode, string rateCode) =>
        Taxes.Where(t => t.TaxCode == taxCode && t.RateCode == rateCode).Sum(t => t.Amount);

    /// <summary>Suma de dos saldos de la misma línea (impuestos por código y tarifa).</summary>
    public FiscalLineBalance Plus(FiscalLineBalance other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var taxes = Taxes
            .Concat(other.Taxes)
            .GroupBy(t => (t.TaxCode, t.RateCode))
            .Select(g => new FiscalTaxBalance(g.Key.TaxCode, g.Key.RateCode, g.Sum(t => t.Amount)))
            .OrderBy(t => t.TaxCode, StringComparer.Ordinal)
            .ThenBy(t => t.RateCode, StringComparer.Ordinal)
            .ToList();
        return new(
            Quantity + other.Quantity,
            DiscountAmount + other.DiscountAmount,
            TaxableBase + other.TaxableBase,
            taxes
        );
    }

    /// <summary>
    /// Saldo pendiente = este importe original − lo ya aplicado. Lo aplicado nunca puede superar el
    /// original en ningún componente ni contener un impuesto que el original no tiene.
    /// </summary>
    public FiscalLineBalance Minus(FiscalLineBalance applied)
    {
        ArgumentNullException.ThrowIfNull(applied);
        var foreign = applied.Taxes.FirstOrDefault(a =>
            !Taxes.Any(t => t.TaxCode == a.TaxCode && t.RateCode == a.RateCode)
        );
        if (foreign is not null && foreign.Amount != 0m)
            throw new InvalidOperationException(
                $"Invariante violada: lo aplicado contiene el impuesto {foreign.TaxCode}/{foreign.RateCode}, ausente en el importe original."
            );

        var pending = new FiscalLineBalance(
            Quantity - applied.Quantity,
            DiscountAmount - applied.DiscountAmount,
            TaxableBase - applied.TaxableBase,
            Taxes
                .Select(t => t with { Amount = t.Amount - applied.AmountOf(t.TaxCode, t.RateCode) })
                .ToList()
        );
        if (
            pending.Quantity < 0m
            || pending.DiscountAmount < 0m
            || pending.TaxableBase < 0m
            || pending.Taxes.Any(t => t.Amount < 0m)
        )
            throw new InvalidOperationException(
                "Invariante violada: lo aplicado supera el importe original de la línea."
            );
        return pending;
    }

    /// <summary>¿Mismos importes componente a componente (cantidad, descuento, base e impuestos por código y tarifa)?</summary>
    public bool HasSameAmounts(FiscalLineBalance other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Quantity == other.Quantity
            && DiscountAmount == other.DiscountAmount
            && TaxableBase == other.TaxableBase
            && Taxes.Count == other.Taxes.Count
            && Taxes.All(t => other.Taxes.Any(o =>
                o.TaxCode == t.TaxCode && o.RateCode == t.RateCode && o.Amount == t.Amount
            ));
    }
}

/// <summary>Importe exacto de un impuesto de la línea por código SRI y codigoPorcentaje.</summary>
public sealed record FiscalTaxBalance(string TaxCode, string RateCode, decimal Amount);

/// <summary>
/// ADR-053 — impuesto persistido de una línea (código, codigoPorcentaje, tipo de cálculo, tarifa o
/// valor unitario e importe exacto): entrada de <see cref="SriTaxCalculator.PersistedLine"/>.
/// </summary>
public sealed record FiscalPersistedTax(
    string TaxCode,
    string RateCode,
    ERP.Domain.Modules.SriCatalogs.Enums.SriTaxCalculationType CalculationType,
    decimal Rate,
    decimal Amount
);
