using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// ADR-053 etapa 5 — proyección única de los importes declarados de Factura y Nota de Crédito al
/// modelo de comprobante electrónico. No calcula: cada línea llega ya declarada por el dominio
/// (<see cref="SriTaxCalculator.DeclareLine"/> sobre valores persistidos) y el resumen tributario sale
/// de <see cref="SriTaxCalculator.Summarize"/>. Verifica que detalle, resumen y totales del documento
/// cuadren exactamente: una diferencia es una violación de invariante, nunca se compensa.
/// </summary>
internal static class SalesElectronicDocumentProjection
{
    /// <summary>Etiqueta que <c>SriTaxCategoryCodeResolver</c> traduce a código SRI ("VAT"→"2", "ICE"→"3", "IRBPNR"→"5").</summary>
    private static readonly IReadOnlyDictionary<string, string> TaxLabelByCode = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        [SriTaxCategoryCodes.Vat] = "VAT",
        [SriTaxCategoryCodes.Ice] = "ICE",
        [SriTaxCategoryCodes.Irbpnr] = "IRBPNR",
    };

    /// <summary>Orden canónico del nodo &lt;impuesto&gt; por línea: IVA, ICE, IRBPNR, cualquier otro código.</summary>
    private static readonly IReadOnlyDictionary<string, int> TaxSortOrder = new Dictionary<string, int>(
        StringComparer.Ordinal
    )
    {
        [SriTaxCategoryCodes.Vat] = 0,
        [SriTaxCategoryCodes.Ice] = 1,
        [SriTaxCategoryCodes.Irbpnr] = 2,
    };

    public sealed record DeclaredLine(
        string Code,
        string Description,
        decimal Quantity,
        decimal UnitPrice,
        FiscalLineResult Declared
    );

    public sealed record Projection(
        IReadOnlyList<ElectronicDocumentDetailLine> Details,
        IReadOnlyList<ElectronicDocumentTaxSummary> TaxSummary,
        ElectronicDocumentTotals Totals
    );

    /// <param name="totalWithoutTaxes">Total sin impuestos del documento (Σ precio total sin impuestos).</param>
    /// <param name="totalDiscount">Descuento total del documento.</param>
    /// <param name="grandTotal">Importe total del documento.</param>
    public static Projection Project(
        IReadOnlyList<DeclaredLine> lines,
        decimal totalWithoutTaxes,
        decimal totalDiscount,
        decimal grandTotal,
        string currencyCode
    )
    {
        var summary = SriTaxCalculator.Summarize(lines.Select(l => l.Declared));
        var totalTax = summary.Sum(g => g.Amount);

        if (lines.Sum(l => l.Declared.TaxableBase) != totalWithoutTaxes)
            throw new InvalidOperationException(
                "Invariante violada: el total sin impuestos del documento no es la suma de los precios totales de sus líneas."
            );
        if (lines.Sum(l => l.Declared.DiscountAmount) != totalDiscount)
            throw new InvalidOperationException(
                "Invariante violada: el descuento total del documento no es la suma de los descuentos de sus líneas."
            );
        if (totalWithoutTaxes + totalTax != grandTotal)
            throw new InvalidOperationException(
                "Invariante violada: el importe total no es el total sin impuestos más los impuestos declarados."
            );

        return new Projection(
            lines.Select(ToDetail).ToList(),
            summary
                .Select(g => new ElectronicDocumentTaxSummary(Label(g.TaxCode), g.RateCode, g.TaxableBase, g.Amount))
                .ToList(),
            new ElectronicDocumentTotals(totalWithoutTaxes, totalDiscount, totalTax, grandTotal, currencyCode)
        );
    }

    private static ElectronicDocumentDetailLine ToDetail(DeclaredLine line) =>
        new(
            Code: line.Code,
            Description: line.Description,
            Quantity: line.Quantity,
            UnitPrice: line.UnitPrice,
            Discount: line.Declared.DiscountAmount,
            PriceTotalWithoutTax: line.Declared.TaxableBase,
            Taxes: line
                .Declared.Taxes.OrderBy(t => TaxSortOrder.TryGetValue(t.TaxCode, out var order) ? order : int.MaxValue)
                .Select(t => new ElectronicDocumentDetailTax(
                    Label(t.TaxCode),
                    t.RateCode,
                    t.TaxableBase,
                    t.Rate,
                    t.Amount
                ))
                .ToList()
        );

    private static string Label(string taxCode) =>
        TaxLabelByCode.TryGetValue(taxCode, out var label) ? label : taxCode;
}
