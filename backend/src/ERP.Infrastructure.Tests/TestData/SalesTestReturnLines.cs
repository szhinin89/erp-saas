using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Infrastructure.Tests;

/// <summary>
/// ADR-053 §15 — líneas de devolución de prueba construidas como en producción: desde una línea de
/// factura calculada por el motor del documento y su saldo pendiente.
/// </summary>
internal static class SalesTestReturnLines
{
    /// <summary>Línea de factura con IVA, calculada como documento de una sola línea.</summary>
    public static SalesInvoiceDetail Original(
        decimal quantity,
        decimal unitPrice,
        string vatCode = "0",
        decimal vatRate = 0m,
        decimal discountPct = 0m,
        Guid? tenantId = null
    )
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            tenantId ?? Guid.NewGuid(),
            "Producto Test",
            quantity,
            unitPrice,
            vatCode,
            "UNIT",
            discountPct: discountPct
        );
        line.ApplyTaxes(vatCode, vatRate, $"IVA {vatRate}%", null, 0m, null);
        SalesInvoiceDetail.CalculateDocument([line], SalesTestFiscalScale.Maximum);
        return line;
    }

    /// <summary>
    /// Saldo declarado de una línea calculada como documento de una sola línea (ADR-053 §15:
    /// <c>SalesInvoice.DeclaredBalance</c> para una factura de esa única línea).
    /// </summary>
    public static FiscalLineBalance Declared(SalesInvoiceDetail original) =>
        SriTaxCalculator.DeclaredBalance(
            SriTaxCalculator.DeclareDocument([original.ExactFiscalLine(1)]).Lines.Single(),
            original.Quantity
        );

    /// <summary>Devolución de <paramref name="quantity"/> unidades de una línea sin devoluciones previas.</summary>
    public static SalesReturnDetail Return(
        Guid returnId,
        Guid tenantId,
        SalesInvoiceDetail original,
        decimal quantity
    ) =>
        SalesReturnDetail.Create(
            returnId,
            tenantId,
            original,
            Declared(original),
            FiscalLineBalance.None,
            quantity,
            SalesTestFiscalScale.Maximum.QuantityDecimals
        );

    /// <summary>Devolución completa de una línea de factura nueva (cantidad × precio, IVA opcional).</summary>
    public static SalesReturnDetail Return(
        Guid returnId,
        Guid tenantId,
        decimal quantity,
        decimal unitPrice,
        string vatCode = "0",
        decimal vatRate = 0m
    ) => Return(returnId, tenantId, Original(quantity, unitPrice, vatCode, vatRate, tenantId: tenantId), quantity);
}
