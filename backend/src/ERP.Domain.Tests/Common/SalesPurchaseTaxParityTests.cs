using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Sales.Entities;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// P1-02 (ERP_CORE_SUMAK_READINESS_AUDIT.md) — Ventas y Compras aplican las mismas reglas
/// tributarias de <see cref="ERP.Domain.Common.SriTaxCalculator"/> (ICE porcentual sobre la base,
/// IVA sobre base + ICE, tarifas del catálogo, redondeo AwayFromZero). Invariante compartida: para
/// una línea, los importes declarados de Ventas (proyección del documento) son los que Compras registra
/// del proveedor. Diferencias intencionales (ADR-053 §6/§9): la línea de Ventas persiste sus importes
/// exactos y declara el documento completo con consolidación por código y tarifa; Compras registra por
/// línea los valores fiscales del proveedor (<c>Compute</c>). En documentos de varias líneas los
/// importes declarados de Ventas son los consolidados, no la suma de líneas redondeadas.
/// </summary>
public sealed class SalesPurchaseTaxParityTests
{
    private static SalesInvoiceDetail CreateSalesLine(
        decimal quantity,
        decimal unitPrice,
        decimal discountPct,
        string vatCode,
        decimal vatRate,
        string? iceCode,
        decimal iceRate
    )
    {
        var line = SalesInvoiceDetail.Create(
            invoiceId: Guid.NewGuid(),
            tenantId: Guid.NewGuid(),
            description: "Línea test",
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: vatCode,
            uomCode: "UNIT",
            discountPct: discountPct,
            iceCode: iceCode
        );
        line.ApplyTaxes(vatCode, vatRate, "IVA", iceCode, iceRate, iceCode is null ? null : "ICE");
        return line;
    }

    /// <summary>Importes declarados de una venta de una sola línea (proyección del documento).</summary>
    private static FiscalLineResult DeclaredSalesLine(
        decimal quantity,
        decimal unitPrice,
        decimal discountPct,
        string vatCode,
        decimal vatRate,
        string? iceCode,
        decimal iceRate
    )
    {
        var line = CreateSalesLine(quantity, unitPrice, discountPct, vatCode, vatRate, iceCode, iceRate);
        return SalesInvoiceDetail.CalculateDocument([line], SalesTestFiscalScale.Maximum).Lines.Single();
    }

    private static decimal Tax(FiscalLineResult line, string taxCode) =>
        line.Taxes.Where(t => t.TaxCode == taxCode).Sum(t => t.Amount);

    private static PurchaseInvoiceDetail CreatePurchaseLine(
        decimal quantity,
        decimal unitPrice,
        decimal discountPct,
        string vatCode,
        decimal vatRate,
        string? iceCode,
        decimal iceRate
    )
    {
        var line = PurchaseInvoiceDetail.Create(
            invoiceId: Guid.NewGuid(),
            tenantId: Guid.NewGuid(),
            description: "Línea test",
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: vatCode,
            uomCode: "UNIT",
            discountPct: discountPct,
            iceCode: iceCode
        );
        line.ApplyTaxes(vatCode, vatRate, "IVA", iceCode, iceRate, iceCode is null ? null : "ICE");
        return line;
    }

    [Theory]
    // qty, unitPrice, discountPct, vatCode, vatRate, iceCode, iceRate
    [InlineData(1, 100, 0, "4", 15, null, 0)] // IVA 15%, sin ICE
    [InlineData(3, 33.33, 0, "4", 15, null, 0)] // fuerza redondeo AwayFromZero
    [InlineData(2, 50, 10, "4", 15, "ICE01", 10)] // con descuento + ICE + IVA
    [InlineData(5, 20, 0, "0", 0, null, 0)] // sin IVA (tarifa 0%)
    [InlineData(1, 1000, 25, "4", 15, "ICE01", 30)] // ICE alto + descuento alto
    public void Sales_y_Purchases_calculan_los_mismos_montos_tributarios_para_los_mismos_insumos(
        decimal quantity,
        decimal unitPrice,
        decimal discountPct,
        string vatCode,
        decimal vatRate,
        string? iceCode,
        decimal iceRate
    )
    {
        var salesLine = DeclaredSalesLine(
            quantity,
            unitPrice,
            discountPct,
            vatCode,
            vatRate,
            iceCode,
            iceRate
        );
        var purchaseLine = CreatePurchaseLine(
            quantity,
            unitPrice,
            discountPct,
            vatCode,
            vatRate,
            iceCode,
            iceRate
        );

        // Precondición: ambas líneas parten de la misma base imponible (mismo Quantity/UnitPrice/
        // DiscountPct) — si esto difiere, la comparación de impuestos de abajo no sería válida.
        salesLine.TaxableBase.Should().Be(purchaseLine.TaxableBase);

        purchaseLine.IceAmount.Should().Be(Tax(salesLine, SriTaxCategoryCodes.Ice));
        purchaseLine.VatAmount.Should().Be(Tax(salesLine, SriTaxCategoryCodes.Vat));
        purchaseLine.TaxInclusiveTotal.Should().Be(salesLine.Total);
    }

    [Fact]
    public void El_descuento_produce_los_mismos_impuestos_en_Sales_y_Purchases()
    {
        var salesLine = DeclaredSalesLine(4, 25m, 20m, "4", 15, "ICE01", 10);
        var purchaseLine = CreatePurchaseLine(4, 25m, 0, "4", 15, "ICE01", 10);

        purchaseLine.ApplyDiscount(20m);

        purchaseLine.TaxableBase.Should().Be(salesLine.TaxableBase);
        purchaseLine.IceAmount.Should().Be(Tax(salesLine, SriTaxCategoryCodes.Ice));
        purchaseLine.VatAmount.Should().Be(Tax(salesLine, SriTaxCategoryCodes.Vat));
    }

    [Fact]
    public void Ventas_consolida_por_documento_y_Compras_registra_por_linea()
    {
        // Dos líneas de base 0.10 con IVA 15 %: IVA exacto 0.015 por línea.
        var sales = new[]
        {
            CreateSalesLine(1, 0.10m, 0, "4", 15, null, 0),
            CreateSalesLine(1, 0.10m, 0, "4", 15, null, 0),
        };
        var purchases = new[]
        {
            CreatePurchaseLine(1, 0.10m, 0, "4", 15, null, 0),
            CreatePurchaseLine(1, 0.10m, 0, "4", 15, null, 0),
        };

        var declared = SalesInvoiceDetail.CalculateDocument(sales, SalesTestFiscalScale.Maximum);

        sales.Sum(l => l.VatAmount).Should().Be(0.03m, "Ventas persiste el IVA exacto: 0.015 por línea");
        declared.Lines.Sum(l => Tax(l, SriTaxCategoryCodes.Vat)).Should().Be(0.03m, "Ventas declara r2(0.03) consolidado y repartido");
        purchases.Sum(l => l.VatAmount).Should().Be(0.04m, "Compras: r2(0.015) por línea del proveedor");
    }
}
