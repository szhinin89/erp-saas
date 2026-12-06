using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 etapa 1 — motor de documento de ADR-053 (criterio Eh).
/// Los esperados exactos provienen de una implementación de referencia independiente (aritmética decimal
/// de precisión 80) usada durante la investigación E1; las pruebas de propiedades verifican las
/// invariantes en los tres perfiles de <see cref="PrecisionPolicyDefinitions"/>.
/// </summary>
public sealed class SriTaxCalculatorDocumentTests
{
    private static readonly FiscalVatInput Vat15 = new("4", 15m);
    private static readonly FiscalVatInput Vat5 = new("5", 5m);
    private static readonly FiscalVatInput Vat0 = new("0", 0m);
    private static readonly FiscalOperationalScale P6 = new(6, 6, 2);

    private static FiscalLineInput Line(
        int n,
        decimal quantity,
        decimal unitPrice,
        decimal discountPct = 0m,
        FiscalVatInput? vat = null,
        FiscalSpecialTaxInput? ice = null,
        FiscalSpecialTaxInput? irbpnr = null,
        decimal? quantityInBaseUom = null
    ) => new(n, quantity, quantityInBaseUom ?? quantity, unitPrice, discountPct, vat ?? Vat15, ice, irbpnr);

    private static FiscalOperationalScale ScaleOf(PrecisionPolicyValues p) =>
        new(p.QuantityDecimals, p.SalesUnitPriceDecimals, p.PercentageDecimals);

    private static readonly FiscalOperationalScale MaxProfile = new(
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.QuantityDecimals).Max,
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.SalesUnitPriceDecimals).Max,
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.PercentageDecimals).Max
    );

    public static TheoryData<string> Profiles() => new() { "Standard", "HighPrecision", "Max" };

    private static FiscalOperationalScale Profile(string name) =>
        name switch
        {
            "Standard" => ScaleOf(PrecisionPolicyDefinitions.Standard),
            "HighPrecision" => ScaleOf(PrecisionPolicyDefinitions.HighPrecision),
            _ => MaxProfile,
        };

    private static FiscalTaxGroupResult Group(FiscalDocumentResult r, string taxCode, string rateCode) =>
        r.TaxGroups.Single(g => g.TaxCode == taxCode && g.RateCode == rateCode);

    private static FiscalTaxResult Tax(FiscalLineResult l, string taxCode) => l.Taxes.Single(t => t.TaxCode == taxCode);

    // ── Ejemplos exactos ────────────────────────────────────────────────

    [Fact]
    public void Precio_2_4348_conserva_la_precision_interna_base_2_43_IVA_0_37_total_2_80()
    {
        var r = SriTaxCalculator.CalculateDocument([Line(1, 1m, 2.4348m)], new FiscalOperationalScale(4, 4, 2));

        r.Subtotal.Should().Be(2.43m);
        r.TotalTax.Should().Be(0.37m);
        r.Total.Should().Be(2.80m);
        Group(r, SriTaxCategoryCodes.Vat, "4").Should().Be(
            new FiscalTaxGroupResult(SriTaxCategoryCodes.Vat, "4", SriTaxCalculationType.Percentage, 15m, 2.43m, 0.37m)
        );
    }

    [Fact]
    public void Precio_de_6_decimales_2_434783_da_total_2_80()
    {
        var r = SriTaxCalculator.CalculateDocument([Line(1, 1m, 2.434783m)], P6);

        (r.Subtotal, r.TotalTax, r.Total).Should().Be((2.43m, 0.37m, 2.80m));
    }

    [Fact]
    public void Canasta_de_8_lineas_consolida_IVA_sobre_bases_exactas_4_54_y_total_34_84()
    {
        (decimal Q, decimal P, decimal Pt, decimal Vat)[] expected =
        [
            (1, 1.086957m, 1.09m, 0.16m),
            (1, 1.556522m, 1.56m, 0.23m),
            (1, 1.034783m, 1.03m, 0.16m),
            (2, 0.608696m, 1.22m, 0.18m),
            (2, 3.426087m, 6.85m, 1.03m),
            (3, 2.617391m, 7.85m, 1.18m),
            (3, 1.939130m, 5.82m, 0.87m),
            (3, 1.626087m, 4.88m, 0.73m),
        ];

        var r = SriTaxCalculator.CalculateDocument(
            expected.Select((e, i) => Line(i + 1, e.Q, e.P)).ToList(),
            P6
        );

        r.Lines.Select(l => (l.TaxableBase, Tax(l, SriTaxCategoryCodes.Vat).Amount))
            .Should()
            .Equal(expected.Select(e => (e.Pt, e.Vat)));
        Group(r, SriTaxCategoryCodes.Vat, "4").TaxableBase.Should().Be(30.30m);
        r.TotalTax.Should().Be(4.54m);
        r.Total.Should().Be(34.84m);
    }

    [Fact]
    public void Tres_tarifas_se_consolidan_por_separado()
    {
        var r = SriTaxCalculator.CalculateDocument(
            [Line(1, 2m, 1.37m), Line(2, 3m, 0.95m, vat: Vat5), Line(3, 1m, 4.10m, vat: Vat0)],
            P6
        );

        Group(r, SriTaxCategoryCodes.Vat, "4").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 2.74m && g.Amount == 0.41m);
        Group(r, SriTaxCategoryCodes.Vat, "5").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 2.85m && g.Amount == 0.14m);
        Group(r, SriTaxCategoryCodes.Vat, "0").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 4.10m && g.Amount == 0m);
        (r.Subtotal, r.TotalTax, r.Total).Should().Be((9.69m, 0.55m, 10.24m));
    }

    [Fact]
    public void Descuento_exacto_base_1_13_descuento_declarado_0_12_IVA_0_17()
    {
        var r = SriTaxCalculator.CalculateDocument([Line(1, 1m, 1.25m, discountPct: 10m)], P6);

        var line = r.Lines.Single();
        (line.GrossAmount, line.DiscountAmount, line.TaxableBase).Should().Be((1.25m, 0.12m, 1.13m));
        (r.TotalDiscount, r.TotalTax, r.Total).Should().Be((0.12m, 0.17m, 1.30m));
    }

    [Fact]
    public void Cantidades_fraccionarias_con_descuento_y_dos_tarifas()
    {
        var r = SriTaxCalculator.CalculateDocument(
            [
                Line(1, 1.255m, 2.434783m),
                Line(2, 0.333333m, 0.335m, discountPct: 7.25m),
                Line(3, 2.75m, 1.1m, vat: Vat5),
            ],
            P6
        );

        // ADR-053 §19: celda IVA 15 % (líneas 1 y 2) base r2(3.159223…) = 3.16, IVA r2(0.473883…) = 0.47. El reparto
        // conjunto acerca cada total de línea a su exacto (3.5140 / 0.1191): 3.05 + 0.46 = 3.51 y 0.11 + 0.01 = 0.12.
        r.Lines.Select(l => (l.GrossAmount, l.DiscountAmount, l.TaxableBase, Tax(l, SriTaxCategoryCodes.Vat).Amount))
            .Should()
            .Equal((3.05m, 0m, 3.05m, 0.46m), (0.12m, 0.01m, 0.11m, 0.01m), (3.03m, 0m, 3.03m, 0.15m));
        Group(r, SriTaxCategoryCodes.Vat, "4").Amount.Should().Be(0.47m);
        Group(r, SriTaxCategoryCodes.Vat, "5").Amount.Should().Be(0.15m);
        (r.GrossAmount, r.TotalDiscount, r.Subtotal, r.Total).Should().Be((6.20m, 0.01m, 6.19m, 6.81m));
    }

    [Theory]
    // 80 líneas de base exacta 0.10: IVA consolidado 1.20 (no 80 × 0.02 = 1.60)
    [InlineData(0.10, 8.00, 1.20, 9.20)]
    // 80 líneas de 0.104999: base exacta 8.39992 → 8.40 (ya no 80 × 0.10 = 8.00); IVA r2(1.259988) = 1.26
    [InlineData(0.104999, 8.40, 1.26, 9.66)]
    public void Consolidacion_de_80_lineas(decimal unitPrice, decimal subtotal, decimal vat, decimal total)
    {
        var r = SriTaxCalculator.CalculateDocument(
            Enumerable.Range(1, 80).Select(n => Line(n, 1m, unitPrice)).ToList(),
            P6
        );

        (r.Subtotal, r.TotalTax, r.Total).Should().Be((subtotal, vat, total));
        r.Lines.Sum(l => Tax(l, SriTaxCategoryCodes.Vat).Amount).Should().Be(vat);
    }

    // ── Impuestos especiales ────────────────────────────────────────────

    [Fact]
    public void ICE_porcentual_se_consolida_y_entra_exacto_en_la_base_del_IVA()
    {
        var ice = new FiscalSpecialTaxInput("3093", SriTaxCalculationType.Percentage, 10m, null);
        var r = SriTaxCalculator.CalculateDocument([Line(1, 2m, 1.086957m, ice: ice), Line(2, 1m, 3.41m, ice: ice)], P6);

        Group(r, SriTaxCategoryCodes.Ice, "3093").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 5.58m && g.Amount == 0.56m);
        Group(r, SriTaxCategoryCodes.Vat, "4").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 6.14m && g.Amount == 0.92m);
        r.Lines.Select(l => (Tax(l, SriTaxCategoryCodes.Ice).Amount, Tax(l, SriTaxCategoryCodes.Vat).TaxableBase, Tax(l, SriTaxCategoryCodes.Vat).Amount))
            .Should()
            .Equal((0.22m, 2.39m, 0.36m), (0.34m, 3.75m, 0.56m));
        r.Total.Should().Be(7.06m);
    }

    [Fact]
    public void ICE_especifico_usa_valor_unitario_por_unidad_base()
    {
        var ice = new FiscalSpecialTaxInput("3053", SriTaxCalculationType.Specific, null, 0.18m);
        var r = SriTaxCalculator.CalculateDocument([Line(1, 1m, 2.50m, ice: ice, quantityInBaseUom: 2.5m)], P6);

        var iceTax = Tax(r.Lines.Single(), SriTaxCategoryCodes.Ice);
        (iceTax.Amount, iceTax.SpecificUnits, iceTax.Rate).Should().Be((0.45m, 2.5m, 0.18m));
        Tax(r.Lines.Single(), SriTaxCategoryCodes.Vat).Should().Match<FiscalTaxResult>(t => t.TaxableBase == 2.95m && t.Amount == 0.44m);
        r.Total.Should().Be(3.39m);
    }

    [Fact]
    public void IRBPNR_especifico_no_entra_en_la_base_del_IVA()
    {
        var irbpnr = new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m);
        var r = SriTaxCalculator.CalculateDocument([Line(1, 6m, 0.52m, irbpnr: irbpnr), Line(2, 1m, 2.434783m)], P6);

        Group(r, SriTaxCategoryCodes.Irbpnr, "5001").Amount.Should().Be(0.12m);
        Group(r, SriTaxCategoryCodes.Vat, "4").Should().Match<FiscalTaxGroupResult>(g => g.TaxableBase == 5.55m && g.Amount == 0.83m);
        r.Total.Should().Be(6.50m);
    }

    [Fact]
    public void IRBPNR_porcentual_del_catalogo_se_aplica_sobre_la_base_exacta()
    {
        var irbpnr = new FiscalSpecialTaxInput("5009", SriTaxCalculationType.Percentage, 2.5m, null);
        var r = SriTaxCalculator.CalculateDocument([Line(1, 3m, 1.333333m, irbpnr: irbpnr)], P6);

        Group(r, SriTaxCategoryCodes.Irbpnr, "5009").Amount.Should().Be(0.10m);
        Group(r, SriTaxCategoryCodes.Vat, "4").Amount.Should().Be(0.60m);
        r.Total.Should().Be(4.70m);
    }

    [Fact]
    public void ICE_mixto_no_habilita_calculo_operativo()
    {
        var ice = new FiscalSpecialTaxInput("3999", SriTaxCalculationType.Mixed, 10m, 0.5m);

        var act = () => SriTaxCalculator.CalculateDocument([Line(1, 1m, 1m, ice: ice)], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no habilita cálculo operativo*");
    }

    [Theory]
    [InlineData(SriTaxCalculationType.Percentage)]
    [InlineData(SriTaxCalculationType.Specific)]
    public void Impuesto_especial_sin_valor_de_catalogo_se_rechaza_sin_fallback(SriTaxCalculationType type)
    {
        var ice = new FiscalSpecialTaxInput("3093", type, null, null);

        var act = () => SriTaxCalculator.CalculateDocument([Line(1, 1m, 1m, ice: ice)], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*catálogo*");
    }

    // ── Reparto determinista ────────────────────────────────────────────

    [Fact]
    public void Empate_de_residuos_se_resuelve_por_numero_de_linea_sin_importar_el_orden_de_entrada()
    {
        var forward = SriTaxCalculator.CalculateDocument([Line(1, 1m, 0.10m), Line(2, 1m, 0.10m)], P6);
        var reversed = SriTaxCalculator.CalculateDocument([Line(2, 1m, 0.10m), Line(1, 1m, 0.10m)], P6);

        foreach (var r in new[] { forward, reversed })
        {
            Tax(r.Lines.Single(l => l.LineNumber == 1), SriTaxCategoryCodes.Vat).Amount.Should().Be(0.02m);
            Tax(r.Lines.Single(l => l.LineNumber == 2), SriTaxCategoryCodes.Vat).Amount.Should().Be(0.01m);
            r.TotalTax.Should().Be(0.03m);
        }
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Reordenar_las_lineas_no_cambia_ningun_importe(string profile)
    {
        var scale = Profile(profile);
        var lines = RandomDocument(new Random(7), scale, 25);
        var shuffled = lines.OrderBy(_ => Guid.NewGuid()).ToList();

        var a = SriTaxCalculator.CalculateDocument(lines, scale);
        var b = SriTaxCalculator.CalculateDocument(shuffled, scale);

        b.TaxGroups.Should().Equal(a.TaxGroups);
        b.Lines.OrderBy(l => l.LineNumber).Select(Flatten).Should().Equal(a.Lines.OrderBy(l => l.LineNumber).Select(Flatten));
        (b.GrossAmount, b.TotalDiscount, b.Subtotal, b.TotalTax, b.Total)
            .Should()
            .Be((a.GrossAmount, a.TotalDiscount, a.Subtotal, a.TotalTax, a.Total));
    }

    private static string Flatten(FiscalLineResult l) =>
        $"{l.LineNumber}|{l.GrossAmount}|{l.DiscountAmount}|{l.TaxableBase}|"
        + string.Join(";", l.Taxes.Select(t => $"{t.TaxCode}/{t.RateCode}/{t.TaxableBase}/{t.Amount}"));

    // ── Invariantes en todos los perfiles ───────────────────────────────

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Cuadre_exacto_y_un_solo_redondeo_fiscal_en_documentos_aleatorios(string profile)
    {
        var scale = Profile(profile);
        var rnd = new Random(20261129);

        for (var doc = 0; doc < 300; doc++)
        {
            var lines = RandomDocument(rnd, scale, rnd.Next(1, 41));
            var r = SriTaxCalculator.CalculateDocument(lines, scale);

            foreach (var l in r.Lines)
            {
                (l.GrossAmount - l.DiscountAmount).Should().Be(l.TaxableBase);
                l.DiscountAmount.Should().BeGreaterThanOrEqualTo(0m);
                Decimal.Round(l.TaxableBase, FiscalPrecision.TaxAmount).Should().Be(l.TaxableBase);
            }

            foreach (var g in r.TaxGroups)
            {
                var members = r.Lines.SelectMany(l => l.Taxes).Where(t => t.TaxCode == g.TaxCode && t.RateCode == g.RateCode).ToList();
                members.Sum(t => t.Amount).Should().Be(g.Amount, "Σ líneas = cabecera por código y tarifa");
                members.Sum(t => t.TaxableBase).Should().Be(g.TaxableBase);

                var exact = lines.Sum(i => ExactTax(i, g.TaxCode, g.RateCode));
                Math.Abs(g.Amount - exact).Should().BeLessThanOrEqualTo(0.005m, "un único redondeo sobre el importe exacto");
            }

            foreach (var l in r.Lines)
            {
                var input = lines.Single(i => i.LineNumber == l.LineNumber);
                foreach (var t in l.Taxes)
                {
                    var floor = decimal.Floor(ExactTax(input, t.TaxCode, t.RateCode) * 100m) / 100m;
                    t.Amount.Should().BeInRange(floor, floor + 0.01m, "el reparto solo asigna truncado o truncado + 0.01");
                }
            }

            r.Subtotal.Should().Be(r.Lines.Sum(l => l.TaxableBase));
            r.TotalTax.Should().Be(r.TaxGroups.Sum(g => g.Amount));
            r.Total.Should().Be(r.Subtotal + r.TotalTax);
            r.Lines.Sum(l => l.Total).Should().Be(r.Total);
        }
    }

    /// <summary>Oráculo de prueba: importe interno exacto de un impuesto de la línea (fórmulas de ADR-053 §2).</summary>
    private static decimal ExactTax(FiscalLineInput i, string taxCode, string rateCode)
    {
        var gross = i.Quantity * i.UnitPrice;
        var b = gross - gross * i.DiscountPct / 100m;
        decimal Special(FiscalSpecialTaxInput? t) =>
            t switch
            {
                null => 0m,
                { CalculationType: SriTaxCalculationType.Percentage, Percentage: { } pct } => b * pct / 100m,
                { UnitValue: { } unitValue } => unitValue * i.QuantityInBaseUom,
                _ => 0m,
            };
        return taxCode switch
        {
            SriTaxCategoryCodes.Vat when i.Vat.RateCode == rateCode => (b + Special(i.Ice)) * i.Vat.Rate / 100m,
            SriTaxCategoryCodes.Ice when i.Ice?.RateCode == rateCode => Special(i.Ice),
            SriTaxCategoryCodes.Irbpnr when i.Irbpnr?.RateCode == rateCode => Special(i.Irbpnr),
            _ => 0m,
        };
    }

    private static List<FiscalLineInput> RandomDocument(Random rnd, FiscalOperationalScale scale, int count)
    {
        var vats = new[] { Vat15, Vat15, Vat15, Vat5, Vat0 };
        var ice = new FiscalSpecialTaxInput("3093", SriTaxCalculationType.Percentage, 10m, null);
        var irbpnr = new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m);
        return Enumerable
            .Range(1, count)
            .Select(n =>
            {
                var vat = vats[rnd.Next(vats.Length)];
                var pvp = rnd.Next(1, 5001) / 100m;
                var price = Math.Round(pvp / (1m + vat.Rate / 100m), scale.UnitPriceDecimals, MidpointRounding.AwayFromZero);
                var quantity = rnd.Next(3) == 0
                    ? Math.Round(rnd.Next(1, 5_000_000) / 1_000_000m, scale.QuantityDecimals, MidpointRounding.AwayFromZero)
                    : rnd.Next(1, 13);
                if (quantity == 0m)
                    quantity = 1m;
                var pct = rnd.Next(4) == 0
                    ? Math.Round(rnd.Next(1, 3000) / 100m, scale.PercentageDecimals, MidpointRounding.AwayFromZero)
                    : 0m;
                var kind = rnd.Next(10);
                return Line(n, quantity, price, pct, vat, ice: kind == 0 ? ice : null, irbpnr: kind == 1 ? irbpnr : null);
            })
            .ToList();
    }

    [Theory]
    [InlineData("HighPrecision")]
    [InlineData("Max")]
    public void Con_precio_de_4_o_mas_decimales_todo_PVP_en_centavos_se_emite_exacto_con_cantidad_1(string profile)
    {
        var scale = Profile(profile);
        foreach (var vat in new[] { Vat15, Vat5 })
        {
            for (var cents = 1; cents <= 5000; cents++)
            {
                var pvp = cents / 100m;
                var price = Math.Round(pvp / (1m + vat.Rate / 100m), scale.UnitPriceDecimals, MidpointRounding.AwayFromZero);

                SriTaxCalculator.CalculateDocument([Line(1, 1m, price, vat: vat)], scale).Total.Should().Be(pvp, $"PVP {pvp} IVA {vat.Rate}");
            }
        }
    }

    [Fact]
    public void Con_precio_de_2_decimales_la_politica_guarda_el_neto_redondeado_limitacion_L1()
    {
        var standard = ScaleOf(PrecisionPolicyDefinitions.Standard);
        var price = Math.Round(2.80m / 1.15m, standard.UnitPriceDecimals, MidpointRounding.AwayFromZero);

        price.Should().Be(2.43m);
        SriTaxCalculator.CalculateDocument([Line(1, 1m, price)], standard).Total.Should().Be(2.79m);
    }

    // ── Precisión operativa y validaciones ──────────────────────────────

    [Theory]
    [InlineData(1.2345, 1.2345, 1.00, 0, "*cantidad admite hasta 3 decimales*")]
    [InlineData(1, 1, 2.43481, 0, "*precio unitario admite hasta 4 decimales*")]
    [InlineData(1, 1, 1.00, 10.555, "*descuento admite hasta 2 decimales*")]
    public void Valores_fuera_de_escala_se_rechazan_nunca_se_redondean(
        decimal quantity,
        decimal quantityInBaseUom,
        decimal unitPrice,
        decimal discountPct,
        string message
    )
    {
        var act = () =>
            SriTaxCalculator.CalculateDocument(
                [Line(1, quantity, unitPrice, discountPct, quantityInBaseUom: quantityInBaseUom)],
                new FiscalOperationalScale(3, 4, 2)
            );

        act.Should().Throw<DomainRuleViolationException>().WithMessage(message);
    }

    [Fact]
    public void La_cantidad_base_exacta_usa_la_escala_de_BaseUnitQuantity_no_la_de_la_cantidad()
    {
        // ADR-053 §21 — 1.5 × 0.333333 = 0.4999995: 7 decimales con cantidad de 3 decimales.
        var scale = new FiscalOperationalScale(3, 4, 2);
        SriTaxCalculator
            .CalculateDocument([Line(1, 1.5m, 1.00m, 0m, quantityInBaseUom: 0.4999995m)], scale)
            .Total.Should()
            .Be(1.73m);

        var act = () =>
            SriTaxCalculator.CalculateDocument(
                [Line(1, 1m, 1.00m, 0m, quantityInBaseUom: 0.12345678901234567m)],
                scale
            );
        act.Should()
            .Throw<DomainRuleViolationException>()
            .WithMessage("*cantidad en unidad base admite hasta 16 decimales*");
    }

    [Theory]
    [InlineData(0, 1, 0, "*cantidad debe ser mayor que cero*")]
    [InlineData(1, -1, 0, "*precio unitario no puede ser negativo*")]
    [InlineData(1, 1, 100.01, "*descuento debe estar entre 0 y 100*")]
    public void Valores_invalidos_se_rechazan(decimal quantity, decimal unitPrice, decimal discountPct, string message)
    {
        var act = () => SriTaxCalculator.CalculateDocument([Line(1, quantity, unitPrice, discountPct)], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage(message);
    }

    [Fact]
    public void Numero_de_linea_repetido_se_rechaza()
    {
        var act = () => SriTaxCalculator.CalculateDocument([Line(1, 1m, 1m), Line(1, 2m, 1m)], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*línea 1 está repetido*");
    }

    [Fact]
    public void Un_mismo_codigo_con_tarifas_distintas_en_el_documento_se_rechaza()
    {
        var act = () => SriTaxCalculator.CalculateDocument([Line(1, 1m, 1m), Line(2, 1m, 1m, vat: new FiscalVatInput("4", 12m))], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*tarifas distintas*");
    }

    [Fact]
    public void IVA_sin_codigo_se_rechaza()
    {
        var act = () => SriTaxCalculator.CalculateDocument([Line(1, 1m, 1m, vat: new FiscalVatInput(" ", 15m))], P6);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*código IVA es obligatorio*");
    }

    [Fact]
    public void Documento_sin_lineas_tiene_importes_en_cero()
    {
        var r = SriTaxCalculator.CalculateDocument([], P6);

        r.Lines.Should().BeEmpty();
        r.TaxGroups.Should().BeEmpty();
        (r.GrossAmount, r.TotalDiscount, r.Subtotal, r.TotalTax, r.Total).Should().Be((0m, 0m, 0m, 0m, 0m));
    }
}
