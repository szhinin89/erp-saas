using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>
/// ADR-053 §15 — la línea devuelta hereda el snapshot de la línea de factura original y recibe sus
/// importes del saldo declarado pendiente (lo emitido en la factura, proyección de sus líneas exactas):
/// r2(saldo × cantidad devuelta / cantidad pendiente); la cantidad pendiente completa liquida el saldo.
/// Las Notas de Crédito nunca reembolsan más de lo declarado. Nunca recalcula desde cantidad × precio.
/// </summary>
public sealed class SalesReturnDetailTests
{
    private static readonly Guid ReturnId = Guid.NewGuid();
    private static readonly Guid TenantId = Guid.NewGuid();

    private static SalesInvoiceDetail Configured(
        decimal quantity,
        decimal unitPrice,
        decimal vatRate = 15m,
        decimal discountPct = 0m,
        string vatCode = "4"
    )
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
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

    private static SalesInvoiceDetail Calculated(SalesInvoiceDetail line)
    {
        SalesInvoiceDetail.CalculateDocument([line], SalesTestFiscalScale.Maximum);
        return line;
    }

    /// <summary>Saldo declarado de una línea en una factura de esa única línea.</summary>
    private static FiscalLineBalance Declared(SalesInvoiceDetail original) => SalesTestReturnLines.Declared(original);

    /// <summary>Devoluciones sucesivas autorizadas de una factura de una sola línea.</summary>
    private static List<SalesReturnDetail> Successive(SalesInvoiceDetail original, params decimal[] quantities) =>
        Successive(original, Declared(original), quantities);

    /// <summary>Devoluciones sucesivas autorizadas: cada una parte del saldo dejado por las anteriores.</summary>
    private static List<SalesReturnDetail> Successive(
        SalesInvoiceDetail original,
        FiscalLineBalance declared,
        params decimal[] quantities
    )
    {
        var returned = FiscalLineBalance.None;
        var lines = new List<SalesReturnDetail>();
        foreach (var quantity in quantities)
        {
            var line = SalesReturnDetail.Create(
                ReturnId,
                TenantId,
                original,
                declared,
                returned,
                quantity
            );
            returned = returned.Plus(line.FiscalBalance);
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>Σ devoluciones = saldo declarado de la línea original, componente a componente.</summary>
    private static void AssertReproducesOriginal(SalesInvoiceDetail original, IReadOnlyList<SalesReturnDetail> lines)
    {
        var declared = Declared(original);
        lines.Sum(l => l.Quantity).Should().Be(original.Quantity);
        lines.Aggregate(FiscalLineBalance.None, (sum, l) => sum.Plus(l.FiscalBalance))
            .HasSameAmounts(declared).Should().BeTrue();
        lines.Sum(l => l.LineSubtotal).Should().Be(declared.GrossAmount);
        lines.Sum(l => l.TaxInclusiveTotal).Should().Be(declared.TaxableBase + declared.Taxes.Sum(t => t.Amount));
    }

    // ── Devolución total sin devoluciones previas ──────────────────────

    [Fact]
    public void Devolucion_total_reproduce_exactamente_la_linea_original_2_4348_total_2_80()
    {
        var original = Calculated(Configured(1m, 2.4348m));
        original.TaxInclusiveTotal.Should().Be(2.80002m, "la línea de factura conserva su total exacto");

        var line = Successive(original, 1m).Single();

        line.TaxableBase.Should().Be(2.43m);
        line.VatAmount.Should().Be(0.37m);
        line.TaxInclusiveTotal.Should().Be(2.80m);
        line.UnitPrice.Should().Be(2.4348m, "el precio unitario original no se altera");
    }

    [Fact]
    public void Devolucion_total_de_factura_de_dos_lineas_de_0_10_conserva_el_IVA_consolidado_0_03()
    {
        var first = Configured(1m, 0.10m);
        var second = Configured(1m, 0.10m);
        var document = SalesInvoiceDetail.CalculateDocument([first, second], SalesTestFiscalScale.Maximum);
        document.TotalTax.Should().Be(0.03m);

        var returned = Successive(first, SriTaxCalculator.DeclaredBalance(document.Lines[0], 1m), 1m)
            .Concat(Successive(second, SriTaxCalculator.DeclaredBalance(document.Lines[1], 1m), 1m))
            .ToList();

        returned.Sum(l => l.VatAmount).Should().Be(0.03m, "el IVA asignado a cada línea se devuelve tal cual");
        returned.Sum(l => l.TaxInclusiveTotal).Should().Be(document.Total);
    }

    // ── Contraejemplos del control acumulado ────────────────────────────

    [Fact]
    public void Tres_devoluciones_de_0_333333_suman_exactamente_la_base_original_1_00()
    {
        var original = Calculated(Configured(3m, 0.333333m, vatRate: 0m, vatCode: "0"));
        Declared(original).TaxableBase.Should().Be(1.00m);

        var lines = Successive(original, 1m, 1m, 1m);

        lines.Select(l => l.TaxableBase).Should().Equal(0.33m, 0.34m, 0.33m);
        AssertReproducesOriginal(original, lines);
    }

    [Fact]
    public void Tres_devoluciones_de_0_335_suman_exactamente_la_base_original_1_01()
    {
        var original = Calculated(Configured(3m, 0.335m, vatRate: 0m, vatCode: "0"));
        Declared(original).TaxableBase.Should().Be(1.01m);

        var lines = Successive(original, 1m, 1m, 1m);

        lines.Select(l => l.TaxableBase).Should().Equal(0.34m, 0.34m, 0.33m);
        AssertReproducesOriginal(original, lines);
    }

    [Fact]
    public void Importe_asignado_puede_diferir_de_cantidad_por_precio_independiente_y_se_documenta()
    {
        // ADR-053 §15 (N5): la segunda devolución de 0.333333 declara 0.34 aunque r2(1 × 0.333333)
        // = 0.33; la diferencia es la asignación del saldo y garantiza Σ = original.
        var original = Calculated(Configured(3m, 0.333333m, vatRate: 0m, vatCode: "0"));
        var second = Successive(original, 1m, 1m)[1];

        var independent = Math.Round(second.Quantity * second.UnitPrice, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero);
        independent.Should().Be(0.33m);
        second.TaxableBase.Should().Be(0.34m);
        second.LineSubtotal.Should().Be(0.34m, "el bruto declarado es base + descuento asignados");
    }

    // ── Descuento, cantidades fraccionarias y tarifas ──────────────────

    [Fact]
    public void Descuento_se_asigna_del_saldo_sin_crear_descuentos_ficticios()
    {
        var original = Calculated(Configured(3m, 10m, vatRate: 15m, discountPct: 10m));
        (Declared(original).DiscountAmount, Declared(original).TaxableBase, Declared(original).AmountOf("2", "4"))
            .Should().Be((3m, 27m, 4.05m));

        var lines = Successive(original, 1m, 2m);

        lines[0].DiscountAmount.Should().Be(1m);
        lines[0].TaxableBase.Should().Be(9m);
        lines[0].VatAmount.Should().Be(1.35m);
        lines[0].DiscountPct.Should().Be(10m, "el porcentaje se hereda; el importe se asigna");
        AssertReproducesOriginal(original, lines);
    }

    [Fact]
    public void Sin_descuento_original_nunca_asigna_descuento()
    {
        var original = Calculated(Configured(3m, 0.335m));
        Successive(original, 1m, 1m, 1m).Should().OnlyContain(l => l.DiscountAmount == 0m);
    }

    [Fact]
    public void Cantidades_fraccionarias_se_liquidan_exactamente()
    {
        var original = Calculated(Configured(2.5m, 1.99m, vatRate: 15m, discountPct: 3.5m));

        var lines = Successive(original, 0.75m, 0.333m, 1.417m);

        AssertReproducesOriginal(original, lines);
        lines.Should().OnlyContain(l => l.TaxableBase == Math.Round(l.TaxableBase, FiscalPrecision.TaxAmount));
    }

    [Fact]
    public void Tarifas_distintas_conservan_cada_IVA_por_codigo()
    {
        var at15 = Configured(1m, 0.10m, vatRate: 15m, vatCode: "4");
        var at5 = Configured(1m, 0.10m, vatRate: 5m, vatCode: "5");
        var document = SalesInvoiceDetail.CalculateDocument([at15, at5], SalesTestFiscalScale.Maximum);
        var declared15 = SriTaxCalculator.DeclaredBalance(document.Lines[0], 1m);
        var declared5 = SriTaxCalculator.DeclaredBalance(document.Lines[1], 1m);

        var returned15 = Successive(at15, declared15, 1m).Single();
        var returned5 = Successive(at5, declared5, 1m).Single();

        returned15.Taxes.Should().ContainSingle(t => t.TaxRateCode == "4" && t.TaxAmount == declared15.AmountOf("2", "4"));
        returned5.Taxes.Should().ContainSingle(t => t.TaxRateCode == "5" && t.TaxAmount == declared5.AmountOf("2", "5"));
    }

    // ── ICE e IRBPNR ────────────────────────────────────────────────────

    [Fact]
    public void ICE_porcentual_e_IRBPNR_especifico_se_asignan_por_codigo_y_liquidan_exacto()
    {
        var line = SalesInvoiceDetail.Create(Guid.NewGuid(), TenantId, "Licor", 3m, 3.3333m, "4", "UNIT");
        line.ApplyTaxes("4", 15m, "IVA 15%", "3031", 75m, "ICE");
        line.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m);
        var original = Calculated(line);

        var lines = Successive(original, 1m, 1m, 1m);

        lines.Should().OnlyContain(l => l.IceCode == "3031" && l.IrbpnrCode == "5001");
        lines.Should().OnlyContain(l => l.IceCalculationType == SriTaxCalculationType.Percentage);
        AssertReproducesOriginal(original, lines);
    }

    [Fact]
    public void ICE_especifico_hereda_su_valor_unitario_y_asigna_el_importe_original()
    {
        var line = SalesInvoiceDetail.Create(Guid.NewGuid(), TenantId, "Cigarrillos", 3m, 5m, "4", "UNIT");
        line.ApplyTaxes(
            "4",
            15m,
            "IVA 15%",
            "3053",
            0m,
            "ICE",
            SriTaxCalculationType.Specific,
            0.16m
        );
        var original = Calculated(line);

        var lines = Successive(original, 2m, 1m);

        lines.Should().OnlyContain(l =>
            l.IceCalculationType == SriTaxCalculationType.Specific && l.IceRate == 0.16m
        );
        AssertReproducesOriginal(original, lines);
    }

    // ── Control estricto ────────────────────────────────────────────────

    [Fact]
    public void Cantidad_superior_al_pendiente_se_rechaza()
    {
        var original = Calculated(Configured(3m, 1m));
        var first = Successive(original, 2m).Single();

        var act = () =>
            SalesReturnDetail.Create(
                ReturnId,
                TenantId,
                original,
                Declared(original),
                first.FiscalBalance,
                1.5m
            );

        act.Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Lo_devuelto_superior_al_original_viola_el_invariante()
    {
        var original = Calculated(Configured(1m, 1m));
        var excessive = new FiscalLineBalance(1m, 0m, 2m, []);

        var act = () =>
            SalesReturnDetail.Create(
                ReturnId,
                TenantId,
                original,
                Declared(original),
                excessive,
                1m
            );

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada*");
    }

    [Fact]
    public void Linea_original_sin_calcular_no_admite_devolucion()
    {
        var invoice = SalesInvoice.CreateDraft(
            TenantId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            ERP.Domain.Modules.Sales.ValueObjects.CustomerSnapshot.Create("Cliente", "0999999999", "05"),
            "DRAFT-RET",
            new DateOnly(2026, 12, 4),
            Guid.NewGuid(),
            ERP.Domain.Modules.Sales.ValueObjects.PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(),
            emissionType: ERP.Domain.Modules.Company.Enums.EmissionType.Physical
        );
        var line = Configured(1m, 1m);
        invoice.ReplaceLines([line], SalesTestFiscalScale.Maximum, Guid.NewGuid());
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null); // configuración nueva sin recalcular

        var act = () => invoice.DeclaredBalance(line);

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_rechaza_cantidad_cero_o_negativa(decimal quantity)
    {
        var original = Calculated(Configured(1m, 10m));

        var act = () => Successive(original, quantity);

        act.Should().Throw<ArgumentException>();
    }

    // ── Snapshot heredado ───────────────────────────────────────────────

    [Fact]
    public void Create_hereda_snapshot_y_presentacion_de_la_linea_original()
    {
        var packagingLevelId = Guid.NewGuid();
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            TenantId,
            "Caja x12",
            2m,
            120m,
            "4",
            "CAJA",
            conversionFactor: 12m,
            baseUomCode: "UNIT",
            packagingLevelId: packagingLevelId,
            snapshotSku: "SKU-1"
        );
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        var original = Calculated(line);

        var returned = Successive(original, 1m).Single();

        returned.OriginalInvoiceDetailId.Should().Be(original.Id);
        returned.Description.Should().Be("Caja x12");
        returned.SnapshotSku.Should().Be("SKU-1");
        returned.PackagingLevelId.Should().Be(packagingLevelId);
        returned.ConversionFactor.Should().Be(12m);
        returned.QuantityInBaseUom.Should().Be(12m);
        returned.UomCode.Should().Be("CAJA");
        returned.BaseUomCode.Should().Be("UNIT");
        returned.VatCode.Should().Be("4");
        returned.VatRate.Should().Be(15m);
        returned.IsFrozen.Should().BeFalse();
    }
    // ── Unidades base exactas (ADR-053 §21) ─────────────────────────────

    private static SalesInvoiceDetail FractionalPresentation(decimal quantity)
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            TenantId,
            "Tercio",
            quantity,
            1m,
            "4",
            "TER",
            conversionFactor: 0.333333m,
            baseUomCode: "KG",
            packagingLevelId: Guid.NewGuid()
        );
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        return Calculated(line);
    }

    [Theory]
    [InlineData(new[] { 3.0 })]
    [InlineData(new[] { 1.0, 1.0, 1.0 })]
    [InlineData(new[] { 1.5, 1.5 })]
    [InlineData(new[] { 0.5, 2.5 })]
    public void Las_devoluciones_restituyen_exactamente_las_unidades_base_de_la_venta(double[] quantities)
    {
        var original = FractionalPresentation(3m);
        original.QuantityInBaseUom.Should().Be(0.999999m);

        var returned = Successive(original, quantities.Select(q => (decimal)q).ToArray());

        returned.Sum(r => r.QuantityInBaseUom).Should().Be(original.QuantityInBaseUom);
    }
}
