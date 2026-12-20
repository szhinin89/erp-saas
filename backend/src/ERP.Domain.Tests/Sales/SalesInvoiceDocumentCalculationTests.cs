using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>
/// ADR-053 etapa 2A — la factura de venta calcula el documento completo con el motor fiscal común
/// (<see cref="SriTaxCalculator.CalculateDocument"/>, criterio Eh) al reemplazar líneas, aplicar el
/// descuento global y recalcular antes de emitir; la emisión congela esos importes sin recalcular.
/// </summary>
public sealed class SalesInvoiceDocumentCalculationTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly FiscalOperationalScale HighPrecision = new(
        PrecisionPolicyDefinitions.HighPrecision.QuantityDecimals,
        PrecisionPolicyDefinitions.HighPrecision.SalesUnitPriceDecimals,
        PrecisionPolicyDefinitions.HighPrecision.PercentageDecimals
    );
    private static readonly FiscalOperationalScale Standard = new(
        PrecisionPolicyDefinitions.Standard.QuantityDecimals,
        PrecisionPolicyDefinitions.Standard.SalesUnitPriceDecimals,
        PrecisionPolicyDefinitions.Standard.PercentageDecimals
    );

    private static SalesInvoice Draft() =>
        SalesInvoice.CreateDraft(
            TenantId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            CustomerSnapshot.Create("Cliente Test", "0999999999", "05"),
            "DRAFT-EH",
            new DateOnly(2026, 11, 30),
            UserId,
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Physical
        );

    private static SalesInvoiceDetail Line(
        SalesInvoice invoice,
        decimal quantity,
        decimal unitPrice,
        decimal vatRate = 15m,
        decimal discountPct = 0m,
        string vatCode = "4"
    )
    {
        var line = SalesInvoiceDetail.Create(
            invoice.Id,
            TenantId,
            "Producto",
            quantity,
            unitPrice,
            vatCode,
            "UNIT",
            discountPct: discountPct
        );
        line.ApplyTaxes(vatCode, vatRate, $"IVA {vatRate}%", null, 0m, null);
        return line;
    }

    /// <summary>
    /// Cabecera = proyección declarada de las líneas; las líneas conservan sus importes exactos, que son
    /// la capa exacta de esa misma proyección.
    /// </summary>
    private static void AssertSquares(SalesInvoice invoice)
    {
        var declared = invoice.FiscalDocument();
        (invoice.Subtotal - invoice.TotalDiscount).Should().Be(declared.Lines.Sum(l => l.TaxableBase));
        invoice.GrandTotal.Should().Be(declared.Lines.Sum(l => l.Total));
        invoice.GrandTotal.Should()
            .Be(invoice.Subtotal - invoice.TotalDiscount + invoice.TotalTax + invoice.TotalIrbpnr);
        invoice.Lines.Sum(l => l.TaxableBase).Should().Be(declared.Exact.Subtotal);
        invoice.Lines.Sum(l => l.TaxInclusiveTotal).Should().Be(declared.Exact.Total);
        foreach (var line in invoice.Lines)
            line.Taxes.Should().OnlyContain(t => t.TaxableBase == line.TaxableBase);
    }

    [Fact]
    public void Precio_2_4348_base_2_43_IVA_0_37_total_2_80()
    {
        var inv = Draft();

        inv.ReplaceLines([Line(inv, 1m, 2.4348m)], HighPrecision, UserId);

        (inv.Subtotal, inv.TotalDiscount, inv.TotalVat, inv.GrandTotal).Should().Be((2.43m, 0m, 0.37m, 2.80m));
        var line = inv.Lines.Single();
        (line.TaxableBase, line.VatAmount, line.TaxInclusiveTotal).Should().Be((2.4348m, 0.36522m, 2.80002m));
        AssertSquares(inv);
    }

    [Theory]
    [InlineData(2.4348, 0.36522, 5.60)] // Pilsener
    [InlineData(0.4348, 0.06522, 1.00)] // Tropical
    public void Lineas_equivalentes_presentan_el_mismo_IVA_exacto_y_el_total_declarado_del_documento(
        decimal price,
        decimal exactVat,
        decimal documentTotal
    )
    {
        // ADR-053 §20: factura y pedido muestran por línea el resultado exacto (sin centavos
        // redistribuidos) y, como total del documento, la proyección declarada.
        var inv = Draft();
        var lines = new[] { Line(inv, 1m, price), Line(inv, 1m, price) };

        inv.ReplaceLines(lines, HighPrecision, UserId);

        lines.Select(l => l.VatAmount).Should().Equal(exactVat, exactVat);
        inv.GrandTotal.Should().Be(documentTotal);
        var orderTotals = SalesOrderTotals.From(
            lines.Select(l => new SalesOrderLineAmounts(
                l.DiscountAmount,
                l.TaxableBase,
                l.TaxInclusiveTotal,
                l.Taxes.Select(t => new SalesOrderTaxData(t.TaxCode, t.TaxRateCode, t.TaxName, t.Rate, t.CalculationType, t.TaxableBase, t.TaxAmount)).ToList(),
                l.QuantityInBaseUom
            ))
        );
        orderTotals.TotalAmount.Should().Be(documentTotal, "el pedido presenta el mismo total declarado que la factura");
    }

    [Fact]
    public void Dos_lineas_de_0_10_consolidan_el_IVA_por_documento_0_03_total_0_23()
    {
        var inv = Draft();

        inv.ReplaceLines([Line(inv, 1m, 0.10m), Line(inv, 1m, 0.10m)], Standard, UserId);

        inv.TotalVat.Should().Be(0.03m);
        inv.GrandTotal.Should().Be(0.23m);
        inv.Lines.OrderBy(l => l.SortOrder).Select(l => l.VatAmount).Should().Equal(0.015m, 0.015m);
        inv.FiscalDocument().Lines.Select(l => l.TotalTax).Should().Equal(0.02m, 0.01m);
        AssertSquares(inv);
    }

    [Fact]
    public void La_factura_produce_exactamente_el_resultado_del_motor_comun()
    {
        var inv = Draft();
        var lines = new[]
        {
            Line(inv, 1.255m, 2.434783m),
            Line(inv, 3m, 0.95m, vatRate: 5m, vatCode: "5"),
            Line(inv, 2m, 4.10m, vatRate: 0m, vatCode: "0"),
            Line(inv, 0.333333m, 0.335m, discountPct: 7.25m),
        };
        var scale = new FiscalOperationalScale(6, 6, 2);
        var expected = SriTaxCalculator.CalculateDocument(
            lines
                .Select((l, i) =>
                    new FiscalLineInput(
                        i + 1,
                        l.Quantity,
                        l.QuantityInBaseUom,
                        l.UnitPrice,
                        l.DiscountPct,
                        new FiscalVatInput(l.VatCode, l.VatRate)
                    )
                )
                .ToList(),
            scale
        );

        inv.ReplaceLines(lines, scale, UserId);

        (inv.Subtotal, inv.TotalDiscount, inv.TotalTax, inv.GrandTotal)
            .Should()
            .Be((expected.GrossAmount, expected.TotalDiscount, expected.TotalTax, expected.Total));
        AssertSquares(inv);
    }

    [Fact]
    public void El_descuento_global_recalcula_el_documento_incluido_un_IRBPNR_porcentual()
    {
        var inv = Draft();
        var line = Line(inv, 1m, 100m);
        line.ApplyIrbpnr("5009", "IRBPNR", SriTaxCalculationType.Percentage, 2.5m);
        inv.ReplaceLines([line], Standard, UserId);
        line.IrbpnrAmount.Should().Be(2.50m);

        inv.ApplyGlobalDiscount(10m, Standard, UserId);

        line.DiscountAmount.Should().Be(10m);
        line.TaxableBase.Should().Be(90m);
        line.VatAmount.Should().Be(13.50m);
        line.IrbpnrAmount.Should().Be(2.25m, "el IRBPNR porcentual se recalcula sobre la base con descuento");
        line.Taxes.Single(t => t.TaxCode == "5").TaxableBase.Should().Be(90m);
        AssertSquares(inv);
    }

    [Fact]
    public void Emitir_congela_los_importes_calculados_sin_recalcular()
    {
        var inv = Draft();
        inv.ReplaceLines([Line(inv, 1m, 0.10m), Line(inv, 1m, 0.10m)], Standard, UserId);
        var before = inv.Lines.Select(l => (l.TaxableBase, l.VatAmount, l.TaxInclusiveTotal)).ToList();
        inv.ReplacePayments(
            [SalesInvoicePayment.Create(inv.Id, TenantId, Guid.NewGuid(), "01", "Efectivo", inv.GrandTotal)],
            UserId
        );

        inv.Authorize(UserId);

        inv.Lines.Select(l => (l.TaxableBase, l.VatAmount, l.TaxInclusiveTotal)).Should().Equal(before);
        (inv.AuthorizedSubtotal, inv.AuthorizedTotalTax, inv.AuthorizedGrandTotal).Should().Be((0.20m, 0.03m, 0.23m));
        var recalculate = () => inv.RecalculateFiscalAmounts(Standard);
        recalculate.Should().Throw<DomainRuleViolationException>("un documento emitido no se recalcula");
    }

    [Fact]
    public void Un_precio_fuera_de_la_escala_de_la_politica_se_rechaza_no_se_redondea()
    {
        var inv = Draft();

        var act = () => inv.ReplaceLines([Line(inv, 1m, 2.4348m)], Standard, UserId);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*precio unitario admite hasta 2 decimales*");
    }
}
