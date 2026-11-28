using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>Impuesto de una línea ya resuelto con los mecanismos oficiales de Facturación.</summary>
public sealed record SalesOrderTaxData(
    string TaxCode,
    string TaxRateCode,
    string TaxName,
    decimal? Rate,
    SriTaxCalculationType CalculationType,
    decimal TaxableBase,
    decimal TaxAmount
);

/// <summary>Importes de una línea calculados por Application; el dominio solo los conserva.</summary>
public sealed record SalesOrderLineAmounts(
    decimal DiscountAmount,
    decimal TaxableBase,
    decimal TaxInclusiveTotal,
    IReadOnlyList<SalesOrderTaxData> Taxes
);

/// <summary>Un impuesto y tarifa sumados sobre las líneas del documento.</summary>
public sealed record SalesOrderTaxSummary(
    string TaxCode,
    string TaxRateCode,
    string TaxName,
    decimal? Rate,
    decimal TaxableBase,
    decimal TaxAmount
);

/// <summary>
/// Totales del pedido: sumas de importes de línea ya redondeados, igual que la factura. Es la única
/// agregación usada por el documento guardado, su historial y el cálculo en pantalla.
/// </summary>
public sealed record SalesOrderTotals(
    decimal Subtotal,
    decimal TotalDiscount,
    decimal TaxableBase,
    decimal TotalTax,
    decimal TotalAmount,
    IReadOnlyList<SalesOrderTaxSummary> Taxes
)
{
    public static SalesOrderTotals From(IEnumerable<SalesOrderLineAmounts> lines)
    {
        var all = lines.ToList();
        var taxes = all.SelectMany(l => l.Taxes)
            .GroupBy(t => (t.TaxCode, t.TaxRateCode, t.TaxName, t.Rate))
            .Select(g => new SalesOrderTaxSummary(
                g.Key.TaxCode,
                g.Key.TaxRateCode,
                g.Key.TaxName,
                g.Key.Rate,
                g.Sum(t => t.TaxableBase),
                g.Sum(t => t.TaxAmount)
            ))
            .OrderBy(t => t.TaxCode, StringComparer.Ordinal)
            .ThenBy(t => t.Rate)
            .ThenBy(t => t.TaxRateCode, StringComparer.Ordinal)
            .ToList();
        return new SalesOrderTotals(
            all.Sum(l => l.TaxableBase + l.DiscountAmount),
            all.Sum(l => l.DiscountAmount),
            all.Sum(l => l.TaxableBase),
            taxes.Sum(t => t.TaxAmount),
            all.Sum(l => l.TaxInclusiveTotal),
            taxes
        );
    }
}

/// <summary>
/// Fotografía de un impuesto de una línea del pedido. Se escribe al guardar y no se recalcula al
/// consultar ni al cancelar.
/// </summary>
public sealed class SalesOrderLineTax : ITenantScopedEntity, ICompanyOperationalEntity
{
    public const int TaxCodeMaxLen = 10;
    public const int TaxNameMaxLen = 200;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid OrderLineId { get; private set; }

    /// <summary>Código SRI del impuesto: «2» IVA, «3» ICE, «5» IRBPNR.</summary>
    public string TaxCode { get; private set; } = null!;
    public string TaxRateCode { get; private set; } = null!;
    public string TaxName { get; private set; } = null!;
    public decimal? Rate { get; private set; }
    public SriTaxCalculationType CalculationType { get; private set; }
    public decimal TaxableBase { get; private set; }
    public decimal TaxAmount { get; private set; }

    private SalesOrderLineTax() { }

    internal static SalesOrderLineTax Create(SalesOrderLine line, SalesOrderTaxData data)
    {
        var tax = new SalesOrderLineTax
        {
            Id = Guid.NewGuid(),
            TenantId = line.TenantId,
            CompanyId = line.CompanyId,
            BranchId = line.BranchId,
            OrderLineId = line.Id,
            TaxCode = data.TaxCode,
        };
        tax.Apply(data);
        return tax;
    }

    internal void Apply(SalesOrderTaxData data)
    {
        if (string.IsNullOrWhiteSpace(data.TaxRateCode) || string.IsNullOrWhiteSpace(data.TaxName))
            throw new DomainRuleViolationException("El impuesto de la línea está incompleto.");
        if (data.TaxableBase < 0 || data.TaxAmount < 0)
            throw new DomainRuleViolationException("Los importes del impuesto no pueden ser negativos.");

        TaxRateCode = data.TaxRateCode.Trim();
        TaxName = data.TaxName.Trim();
        Rate = data.Rate;
        CalculationType = data.CalculationType;
        TaxableBase = data.TaxableBase;
        TaxAmount = data.TaxAmount;
    }

    public SalesOrderTaxData ToData() =>
        new(TaxCode, TaxRateCode, TaxName, Rate, CalculationType, TaxableBase, TaxAmount);
}
