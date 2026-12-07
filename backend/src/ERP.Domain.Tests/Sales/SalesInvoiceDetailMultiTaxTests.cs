using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>
/// TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032) — modelo de impuestos múltiples por línea de venta:
/// SalesInvoiceDetailTax como fuente de verdad, ICE "específico" e IRBPNR. Con ADR-053 la línea solo
/// recibe su configuración tributaria (ApplyTaxes / ApplyIrbpnr) y los importes los calcula el
/// documento completo (<see cref="SalesInvoiceDetail.CalculateDocument"/>).
/// </summary>
public sealed class SalesInvoiceDetailMultiTaxTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    private static SalesInvoiceDetail CreateLine(
        decimal quantity,
        decimal unitPrice,
        string vatCode,
        decimal discountPct = 0m
    ) =>
        SalesInvoiceDetail.Create(
            invoiceId: Guid.NewGuid(),
            tenantId: TenantId,
            description: "Fanta Harmony NRJ 1350 PET(12)",
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: vatCode,
            uomCode: "UNIT",
            discountPct: discountPct
        );

    private static void Calculate(params SalesInvoiceDetail[] lines) =>
        SalesInvoiceDetail.CalculateDocument(lines, SalesTestFiscalScale.Maximum);

    [Fact]
    public void ApplyTaxes_sincroniza_siempre_la_fila_de_IVA_hacia_Taxes()
    {
        var line = CreateLine(1, 100m, "4");

        line.ApplyTaxes("4", 4m, "IVA 4%", null, 0m, null);
        Calculate(line);

        line.Taxes.Should().ContainSingle(t => t.TaxCode == "2" && t.TaxAmount == line.VatAmount);
        line.VatAmount.Should().Be(4m);
    }

    [Fact]
    public void ApplyTaxes_solo_configura_los_importes_los_calcula_el_documento()
    {
        var line = CreateLine(1, 100m, "4");

        line.ApplyTaxes("4", 4m, "IVA 4%", null, 0m, null);

        line.VatAmount.Should().Be(0m);
        line.Taxes.Should().ContainSingle(t => t.TaxCode == "2" && t.Rate == 4m && t.TaxAmount == 0m);
    }

    [Fact]
    public void ApplyTaxes_con_ICE_Percentage_sincroniza_ambas_filas()
    {
        var line = CreateLine(1, 100m, "4");

        line.ApplyTaxes("4", 4m, "IVA 4%", "3041", 10m, "Bebidas gaseosas con azúcar añadida");
        Calculate(line);

        line.IceCalculationType.Should().Be(SriTaxCalculationType.Percentage);
        line.IceAmount.Should().Be(10m); // 100 * 10/100
        line.VatAmount.Should().Be(4.40m); // (100+10) * 4/100 = 4.40
        line.Taxes.Should().HaveCount(2);
        line.Taxes.Should().Contain(t => t.TaxCode == "3" && t.TaxAmount == 10m);
    }

    [Fact]
    public void ICE_Specific_es_el_valor_unitario_del_catalogo_por_unidad_base()
    {
        var line = CreateLine(24, 0.5837m, "4");

        line.ApplyTaxes(
            "4",
            4m,
            "IVA 4%",
            "3053",
            0m,
            "Bebidas gaseosas con alto contenido de azúcar",
            SriTaxCalculationType.Specific,
            iceUnitValue: 0.05m
        );
        Calculate(line);

        line.IceCalculationType.Should().Be(SriTaxCalculationType.Specific);
        line.IceAmount.Should().Be(1.20m, "24 unidades base × 0.05 del catálogo");
        line.Taxes.Should().Contain(t => t.TaxCode == "3" && t.Rate == 0.05m && t.TaxAmount == 1.20m);
    }

    [Fact]
    public void ICE_Specific_se_incluye_en_la_base_del_IVA_igual_que_ICE_Percentage()
    {
        var line = CreateLine(1, 100m, "4");

        line.ApplyTaxes(
            "4",
            4m,
            "IVA 4%",
            "3053",
            0m,
            "ICE Específico",
            SriTaxCalculationType.Specific,
            iceUnitValue: 5m
        );
        Calculate(line);

        line.IceAmount.Should().Be(5m);
        line.VatAmount.Should().Be(4.20m); // (100 + 5) * 4/100 = 4.20
    }

    [Fact]
    public void El_descuento_no_modifica_un_ICE_Specific()
    {
        var withoutDiscount = CreateLine(1, 100m, "4");
        var withDiscount = CreateLine(1, 100m, "4", discountPct: 10m);
        foreach (var line in new[] { withoutDiscount, withDiscount })
            line.ApplyTaxes(
                "4",
                4m,
                "IVA 4%",
                "3053",
                0m,
                "ICE Específico",
                SriTaxCalculationType.Specific,
                iceUnitValue: 5m
            );

        Calculate(withoutDiscount);
        Calculate(withDiscount);

        withDiscount.IceAmount.Should().Be(5m).And.Be(withoutDiscount.IceAmount);
        withDiscount.TaxableBase.Should().Be(90m);
        withDiscount.VatAmount.Should().Be(3.80m); // (90 + 5) * 4/100
    }

    [Fact]
    public void ICE_Specific_sin_valor_unitario_o_mixto_se_rechaza_sin_valor_de_respaldo()
    {
        var line = CreateLine(1, 100m, "4");

        var withoutUnitValue = () =>
            line.ApplyTaxes("4", 4m, "IVA 4%", "3053", 0m, "ICE", SriTaxCalculationType.Specific);
        var mixed = () =>
            line.ApplyTaxes("4", 4m, "IVA 4%", "3053", 0m, "ICE", SriTaxCalculationType.Mixed, 1m);

        withoutUnitValue.Should().Throw<DomainRuleViolationException>().WithMessage("*tarifa válida*");
        mixed.Should().Throw<DomainRuleViolationException>().WithMessage("*no habilita cálculo operativo*");
    }

    [Fact]
    public void Una_linea_sin_configuracion_tributaria_no_se_calcula()
    {
        var line = CreateLine(1, 100m, "4");

        var act = () => Calculate(line);

        act.Should().Throw<InvalidOperationException>().WithMessage("Invariante violada:*IVA*");
    }

    [Fact]
    public void TaxInclusiveTotal_incluye_IrbpnrAmount()
    {
        var line = CreateLine(24, 0.5837m, "4");
        line.ApplyTaxes("4", 4m, "IVA 4%", null, 0m, null);
        line.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m);
        Calculate(line);

        line.IrbpnrAmount.Should().Be(0.48m); // 24 × 0.02
        line.TaxInclusiveTotal.Should()
            .Be(line.TaxableBase + line.IceAmount + line.VatAmount + line.IrbpnrAmount);
        line.TaxInclusiveTotal.Should().BeGreaterThan(line.TaxableBase + line.VatAmount);
    }

    [Fact]
    public void IrbpnrAmount_es_cero_sin_fila_IRBPNR()
    {
        var line = CreateLine(1, 100m, "4");
        line.ApplyTaxes("4", 4m, "IVA 4%", null, 0m, null);
        Calculate(line);

        line.IrbpnrAmount.Should().Be(0m);
        line.IrbpnrCode.Should().BeNull();
    }

    [Fact]
    public void IrbpnrAmount_se_deriva_de_Taxes_y_nunca_se_confunde_con_ICE()
    {
        var line = CreateLine(24, 0.5837m, "4");
        line.ApplyTaxes(
            "4",
            4m,
            "IVA 4%",
            "3053",
            0m,
            "ICE Específico",
            SriTaxCalculationType.Specific,
            iceUnitValue: 0.05m
        );
        line.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m);
        Calculate(line);

        line.IrbpnrAmount.Should().Be(0.48m);
        line.IrbpnrCode.Should().Be("5001");
        line.IceAmount.Should().Be(1.20m, "el IRBPNR no toca la fila de ICE");
        line.Taxes.Should().HaveCount(3, "IVA + ICE + IRBPNR");
    }

    [Fact]
    public void ApplyTaxes_llamado_multiples_veces_sobre_la_misma_linea_nunca_duplica_IVA_ni_ICE()
    {
        // SALES-TAX-DUPLICATE-FIX-01 — ApplyTaxes debe ser idempotente en memoria: N invocaciones
        // (p. ej. Draft + emisión resolviendo la configuración vigente) dejan exactamente 1 fila por
        // TaxCode. La regresión de persistencia está en SalesInvoiceDetailTaxDuplicationIntegrationTests.
        var line = CreateLine(1, 100m, "4");

        line.ApplyTaxes("4", 15m, "IVA 15%", "3041", 10m, "Bebidas gaseosas con azúcar añadida");
        line.ApplyTaxes(
            "4",
            15m,
            "IVA 15% (recalculado)",
            "3041",
            10m,
            "Bebidas gaseosas con azúcar añadida"
        );
        line.ApplyTaxes(
            "4",
            15m,
            "IVA 15% (recalculado otra vez)",
            "3041",
            10m,
            "Bebidas gaseosas con azúcar añadida"
        );
        Calculate(line);

        line.Taxes.Should().HaveCount(2, "1 fila IVA + 1 fila ICE, nunca duplicadas");
        line.Taxes.Where(t => t.TaxCode == "2").Should().ContainSingle();
        line.Taxes.Where(t => t.TaxCode == "3").Should().ContainSingle();
        line.VatAmount.Should().Be(16.50m); // (100+10) * 15/100
    }

    [Fact]
    public void La_configuracion_tributaria_falla_si_la_linea_ya_esta_autorizada()
    {
        var line = CreateLine(1, 100m, "4");
        line.ApplyTaxes("4", 4m, "IVA 4%", null, 0m, null);
        Calculate(line);
        typeof(SalesInvoiceDetail)
            .GetMethod(
                "Freeze",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            )!
            .Invoke(line, null);

        var irbpnr = () => line.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m);
        var taxes = () => line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        var recalculate = () => Calculate(line);

        irbpnr.Should().Throw<DomainRuleViolationException>();
        taxes.Should().Throw<DomainRuleViolationException>();
        recalculate.Should().Throw<DomainRuleViolationException>();
        line.VatAmount.Should().Be(4m, "una línea congelada conserva sus importes");
    }
}
