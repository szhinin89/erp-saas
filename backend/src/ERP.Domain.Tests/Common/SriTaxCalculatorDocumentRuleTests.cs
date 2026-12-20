using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using Xunit.Abstractions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 §19 — criterio definitivo de <see cref="SriTaxCalculator.CalculateDocument"/>: capa interna exacta
/// (bruto, descuento, base, ICE, IVA, IRBPNR y total sin redondeos), cada importe del documento como un único
/// redondeo de su suma exacta y reparto conjunto del detalle. Distingue el resultado exacto del monetario.
/// </summary>
public sealed class SriTaxCalculatorDocumentRuleTests(ITestOutputHelper output)
{
    private static readonly FiscalOperationalScale Scale4 = new(4, 4, 2);
    private static readonly FiscalOperationalScale Scale6 = new(6, 6, 4);

    private static readonly FiscalSpecialTaxInput IcePct = new("3054", SriTaxCalculationType.Percentage, 10m, null);
    private static readonly FiscalSpecialTaxInput IceSpecific = new("3999", SriTaxCalculationType.Specific, null, 0.16m);
    private static readonly FiscalSpecialTaxInput Irbpnr = new("5001", SriTaxCalculationType.Specific, null, 0.02m);

    private static FiscalLineInput Line(
        int number,
        decimal quantity,
        decimal price,
        decimal discountPct = 0m,
        decimal vat = 15m,
        FiscalSpecialTaxInput? ice = null,
        FiscalSpecialTaxInput? irbpnr = null
    ) => new(number, quantity, quantity, price, discountPct, new FiscalVatInput(vat == 15m ? "4" : vat == 5m ? "5" : "0", vat), ice, irbpnr);

    private static FiscalLineInput[] Split(decimal price, params decimal[] quantities) =>
        quantities.Select((q, i) => Line(i + 1, q, price)).ToArray();

    /// <summary>Capa exacta de una línea (fórmula del ADR): base, impuestos y total sin redondear.</summary>
    private static (decimal Base, decimal Discount, decimal Total) Exact(FiscalLineInput l)
    {
        var gross = l.UnitPrice * l.Quantity;
        var discount = gross * l.DiscountPct / 100m;
        var b = gross - discount;
        decimal Special(FiscalSpecialTaxInput? t) => t is null ? 0m
            : t.CalculationType == SriTaxCalculationType.Specific ? t.UnitValue!.Value * l.QuantityInBaseUom : b * t.Percentage!.Value / 100m;
        var ice = Special(l.Ice);
        return (b, discount, b + ice + (b + ice) * l.Vat.Rate / 100m + Special(l.Irbpnr));
    }

    /// <summary>La capa exacta del resultado es exactamente la fórmula oficial, línea a línea y en el documento.</summary>
    private static void ShouldMatchOfficialFormula(FiscalDocumentResult r, IReadOnlyList<FiscalLineInput> lines, string because = "")
    {
        foreach (var input in lines)
        {
            var (b, discount, total) = Exact(input);
            var line = r.Exact.Lines.Single(l => l.LineNumber == input.LineNumber);
            (line.GrossAmount, line.DiscountAmount, line.TaxableBase, line.Total)
                .Should().Be((input.UnitPrice * input.Quantity, discount, b, total), because);
        }
        r.Exact.Total.Should().Be(lines.Sum(l => Exact(l).Total), because);
        r.Exact.Subtotal.Should().Be(lines.Sum(l => Exact(l).Base), because);
        r.Exact.RoundedTotal.Should().Be(Math.Round(r.Exact.Total, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero), because);
    }

    /// <summary>Lo que una línea persiste (importes exactos) y su reconstrucción desde persistencia.</summary>
    private static FiscalExactLine Reload(FiscalExactLine line) =>
        SriTaxCalculator.PersistedLine(
            line.LineNumber,
            line.DiscountAmount,
            line.TaxableBase,
            line.Taxes.FirstOrDefault(t => t.SpecificUnits is not null)?.SpecificUnits ?? 1m,
            line.Taxes.Select(t => new FiscalPersistedTax(t.TaxCode, t.RateCode, t.CalculationType, t.Rate, t.Amount)).ToList()
        );

    private static string Header(FiscalDocumentResult r) =>
        $"{r.GrossAmount:0.00}|{r.TotalDiscount:0.00}|{r.Subtotal:0.00}|{r.Total:0.00}|"
        + string.Join(",", r.TaxGroups.OrderBy(g => g.TaxCode).ThenBy(g => g.RateCode).Select(g => $"{g.TaxCode}/{g.RateCode}={g.Amount:0.00}"));

    // ── Aceptación de la capa exacta (fórmula oficial, sin tolerancias) ────────────────────────────

    private static decimal ExactVat(FiscalDocumentResult r, int line) =>
        r.Exact.Lines.Single(l => l.LineNumber == line).Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Vat).Amount;

    [Fact]
    public void Caso_A_2_4348_por_1_con_IVA_15_conserva_el_resultado_exacto()
    {
        var lines = Split(2.4348m, 1m);
        var r = SriTaxCalculator.CalculateDocument(lines, Scale4);

        r.Exact.Lines.Single().TaxableBase.Should().Be(2.4348m);
        ExactVat(r, 1).Should().Be(0.36522m);
        r.Exact.Lines.Single().Total.Should().Be(2.80002m);
        (r.Exact.Subtotal, r.Exact.TotalTax, r.Exact.Total).Should().Be((2.4348m, 0.36522m, 2.80002m));
        r.Exact.RoundedTotal.Should().Be(2.80m);
        ShouldMatchOfficialFormula(r, lines);
    }

    [Fact]
    public void Caso_B_dos_lineas_identicas_conservan_la_misma_base_e_IVA_exactos()
    {
        var lines = Split(2.4348m, 1m, 1m);
        var r = SriTaxCalculator.CalculateDocument(lines, Scale4);

        r.Exact.Lines.Select(l => l.TaxableBase).Should().Equal(2.4348m, 2.4348m);
        new[] { ExactVat(r, 1), ExactVat(r, 2) }.Should().Equal(0.36522m, 0.36522m);
        r.Exact.Lines.Select(l => l.Total).Should().Equal(2.80002m, 2.80002m);
        (r.Exact.Subtotal, r.Exact.TotalTax, r.Exact.Total).Should().Be((4.8696m, 0.73044m, 5.60004m));
        r.Exact.TaxGroups.Single().Should().Be(
            new FiscalExactTaxGroup(SriTaxCategoryCodes.Vat, "4", SriTaxCalculationType.Percentage, 15m, 4.8696m, 0.73044m));
        r.Exact.RoundedTotal.Should().Be(5.60m);
        ShouldMatchOfficialFormula(r, lines);
    }

    [Fact]
    public void Caso_C_0_105_por_1_con_IVA_15_conserva_el_resultado_exacto()
    {
        var lines = Split(0.105m, 1m);
        var r = SriTaxCalculator.CalculateDocument(lines, Scale4);

        r.Exact.Lines.Single().TaxableBase.Should().Be(0.105m);
        ExactVat(r, 1).Should().Be(0.01575m);
        (r.Exact.Subtotal, r.Exact.TotalTax, r.Exact.Total).Should().Be((0.105m, 0.01575m, 0.12075m));
        r.Exact.RoundedTotal.Should().Be(0.12m);
        ShouldMatchOfficialFormula(r, lines);
    }

    [Fact]
    public void Dos_unidades_de_0_105_totalizan_0_24()
    {
        var lines = Split(0.105m, 2m);
        var r = SriTaxCalculator.CalculateDocument(lines, Scale4);

        (r.Exact.Subtotal, r.Exact.TotalTax, r.Exact.Total).Should().Be((0.21m, 0.0315m, 0.2415m));
        r.Exact.RoundedTotal.Should().Be(0.24m);
        r.Total.Should().Be(0.24m);
        ShouldMatchOfficialFormula(r, lines);
    }

    [Fact]
    public void La_capa_exacta_no_depende_del_orden_ni_de_la_particion_de_las_lineas()
    {
        var one = SriTaxCalculator.CalculateDocument(Split(2.4348m, 2m), Scale4).Exact;
        var two = SriTaxCalculator.CalculateDocument(Split(2.4348m, 1m, 1m), Scale4).Exact;
        (two.GrossAmount, two.Subtotal, two.TotalTax, two.Total).Should().Be((one.GrossAmount, one.Subtotal, one.TotalTax, one.Total));
    }

    [Fact]
    public void Capa_exacta_con_descuento_ICE_e_IRBPNR_sigue_la_formula_oficial()
    {
        FiscalLineInput[] lines =
        [
            Line(1, 3m, 1.0049m, 12.5m, 15m, IcePct, Irbpnr), Line(2, 2m, 0.105m, 3.33m, 5m),
            Line(3, 1m, 2.4348m, 0m, 15m, IceSpecific), Line(4, 1.5m, 0.123457m, 10m, 0m),
        ];
        var r = SriTaxCalculator.CalculateDocument(lines, Scale6);

        ShouldMatchOfficialFormula(r, lines);
        var first = r.Exact.Lines.Single(l => l.LineNumber == 1);
        var ice = first.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Ice);
        var vat = first.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Vat);
        vat.TaxableBase.Should().Be(first.TaxableBase + ice.Amount, "IVA = (base + ICE exacto) × tarifa / 100");
        vat.Amount.Should().Be((first.TaxableBase + ice.Amount) * 15m / 100m);
    }

    // ── Resultados obligatorios (producto 901002001, 2.4348, IVA 15 %) ────────────────────────────

    public static TheoryData<string, decimal[], decimal> Mandatory => new()
    {
        { "1", [1m], 2.80m },
        { "2", [2m], 5.60m },
        { "1 + 1", [1m, 1m], 5.60m },
        { "3", [3m], 8.40m },
        { "2 + 1", [2m, 1m], 8.40m },
        { "4", [4m], 11.20m },
        { "2 + 1 + 1", [2m, 1m, 1m], 11.20m },
        { "1 + 3", [1m, 3m], 11.20m },
        { "5", [5m], 14.00m },
        { "2 + 2 + 1", [2m, 2m, 1m], 14.00m },
        { "10", [10m], 28.00m },
    };

    [Theory]
    [MemberData(nameof(Mandatory))]
    public void Resultados_obligatorios_de_2_4348_con_IVA_15(string partition, decimal[] quantities, decimal total)
    {
        var r = SriTaxCalculator.CalculateDocument(Split(2.4348m, quantities), Scale4);

        r.Total.Should().Be(total, partition);
        r.Lines.Sum(l => l.Total).Should().Be(r.Total);
    }

    [Fact]
    public void Dos_lineas_de_una_unidad_muestran_2_80_cada_una_y_totalizan_5_60()
    {
        var r = SriTaxCalculator.CalculateDocument(Split(2.4348m, 1m, 1m), Scale4);

        r.Lines.Select(l => l.Total).Should().Equal(2.80m, 2.80m);
        (r.Subtotal, r.TotalTax, r.Total).Should().Be((4.87m, 0.73m, 5.60m), "r2(4.8696) y r2(0.73044): redondeo final de sumas exactas");
        r.Lines.Select(l => l.TaxableBase).Should().BeEquivalentTo([2.43m, 2.44m], "la base 4.87 no se puede repartir en dos importes iguales");
    }

    [Fact]
    public void El_bruto_declarado_es_el_redondeo_de_cantidad_por_precio_y_no_hay_descuentos_ficticios()
    {
        // Una línea: 1.25 con 10 % → base r2(1.125) = 1.13, bruto r2(1.25) = 1.25, descuento 1.25 − 1.13 = 0.12.
        var single = SriTaxCalculator.CalculateDocument([Line(1, 1m, 1.25m, 10m)], Scale4).Lines.Single();
        (single.GrossAmount, single.DiscountAmount, single.TaxableBase).Should().Be((1.25m, 0.12m, 1.13m));

        // Misma celda con una línea sin descuento: el bruto de cabecera es r2(Σ cantidad × precio) = r2(3.6848);
        // el descuento solo lo recibe la línea que lo tiene.
        var r = SriTaxCalculator.CalculateDocument([Line(1, 1m, 1.25m, 10m), Line(2, 1m, 2.4348m)], Scale4);
        r.GrossAmount.Should().Be(3.68m);
        r.Lines.Select(l => l.DiscountAmount).Should().Equal(0.12m, 0m);
        r.Lines.Sum(l => l.GrossAmount).Should().Be(r.GrossAmount);
    }

    // ── Barrido general (12.320 escenarios): precios, cantidades, particiones, descuentos, perfiles, IVA, ICE, IRBPNR

    private static IEnumerable<int[]> Partitions(int n, int max)
    {
        if (n == 0) { yield return []; yield break; }
        for (var first = Math.Min(n, max); first >= 1; first--)
            foreach (var rest in Partitions(n - first, first))
                yield return [first, .. rest];
    }

    [Fact]
    public void Barrido_independencia_del_reparto_cuadre_y_cercania_al_exacto()
    {
        decimal[] prices = [2.4348m, 0.105m, 0.3333m, 1.0049m, 12.3456m, 0.01m, 99.99m, 0.123457m, 2.45m, 0.104999m];
        decimal[] discounts = [0m, 3.33m, 10m, 12.5m];
        (decimal Vat, FiscalSpecialTaxInput? Ice, FiscalSpecialTaxInput? Irbpnr)[] taxes =
        [
            (15m, null, null), (5m, null, null), (0m, null, null), (15m, IcePct, null),
            (15m, IceSpecific, null), (15m, null, Irbpnr), (15m, IcePct, Irbpnr),
        ];
        int scenarios = 0, equalGroups = 0, unequalGroups = 0, declaredDiffersFromMathematical = 0;
        decimal maxLineGap = 0m, maxDocumentGap = 0m;

        foreach (var price in prices)
        foreach (var discount in discounts)
        foreach (var (vat, ice, irbpnr) in taxes)
        for (var n = 1; n <= 7; n++)
        {
            var single = SriTaxCalculator.CalculateDocument([Line(1, n, price, discount, vat, ice, irbpnr)], Scale6);
            foreach (var partition in Partitions(n, n))
            {
                scenarios++;
                var lines = partition.Select((q, i) => Line(i + 1, q, price, discount, vat, ice, irbpnr)).ToArray();
                var r = SriTaxCalculator.CalculateDocument(lines, Scale6);
                var context = $"precio {price}, desc {discount} %, IVA {vat}, ICE {ice?.RateCode}, IRBPNR {irbpnr?.RateCode}, {string.Join("+", partition)}";

                // Capa exacta: igualdad estricta con la fórmula oficial, sin tolerancia.
                ShouldMatchOfficialFormula(r, lines, context);
                r.Exact.Total.Should().Be(single.Exact.Total, context);

                // Ciclo de vida: persistir las líneas exactas y releerlas reproduce el mismo resultado.
                var reloaded = SriTaxCalculator.DeclareDocument(r.Exact.Lines.Select(Reload).ToList());
                Header(reloaded).Should().Be(Header(r), context);
                reloaded.Lines.Should().BeEquivalentTo(r.Lines, context);
                if (r.Total != r.Exact.RoundedTotal) declaredDiffersFromMathematical++;

                // Independencia del reparto: la cabecera solo depende de las sumas exactas.
                Header(r).Should().Be(Header(single), context);

                // Cuadre exacto y cercanía de cada componente a su exacto.
                r.Lines.Sum(l => l.TaxableBase).Should().Be(r.Subtotal);
                r.Lines.Sum(l => l.Total).Should().Be(r.Total);
                foreach (var (line, input) in r.Lines.Zip(lines))
                {
                    var exact = Exact(input);
                    Math.Abs(line.TaxableBase - exact.Base).Should().BeLessThan(0.01m, context);
                    line.GrossAmount.Should().Be(line.TaxableBase + line.DiscountAmount);
                    if (exact.Discount == 0m)
                        line.DiscountAmount.Should().Be(0m, "sin descuentos ficticios");
                    maxLineGap = Math.Max(maxLineGap, Math.Abs(line.Total - exact.Total));
                }

                // Resultado monetario frente al exacto del documento.
                var exactDocument = lines.Sum(l => Exact(l).Total);
                maxDocumentGap = Math.Max(maxDocumentGap, Math.Abs(r.Total - exactDocument));

                // Líneas equivalentes (misma cantidad): totales iguales o, si es imposible, a una unidad.
                foreach (var same in partition.Select((q, i) => (q, i)).GroupBy(x => x.q).Where(g => g.Count() > 1))
                {
                    var totals = same.Select(s => r.Lines[s.i].Total).ToList();
                    var spread = totals.Max() - totals.Min();
                    spread.Should().BeLessThanOrEqualTo(0.01m, context);
                    if (spread == 0m) equalGroups++;
                    else
                    {
                        unequalGroups++;
                        if (same.Count() == partition.Length)
                            (totals.Sum() * 100m % same.Count()).Should().NotBe(0m, $"igualdad solo imposible por divisibilidad: {context}");
                    }
                }
            }
        }

        output.WriteLine($"Escenarios: {scenarios}; grupos de líneas equivalentes con el mismo total: {equalGroups}, a una unidad: {unequalGroups}.");
        output.WriteLine($"Máx. |total de línea − exacto|: {maxLineGap}; máx. |total del documento − exacto|: {maxDocumentGap}.");
        // Incompatibilidad conocida (ADR-053, conciliación pendiente): se mide, no se tolera ni se oculta.
        output.WriteLine($"Total declarado ≠ total matemático redondeado: {declaredDiffersFromMathematical} de {scenarios}.");
        scenarios.Should().Be(12320);
        maxLineGap.Should().BeLessThan(0.03m);
    }

    [Fact]
    public void Documento_mixto_su_cabecera_solo_depende_de_las_sumas_exactas()
    {
        FiscalLineInput[] a =
        [
            Line(1, 1m, 2.4348m), Line(2, 2m, 0.105m, 3.33m, 5m), Line(3, 1m, 2.4348m),
            Line(4, 3m, 1.0049m, 0m, 15m, IcePct, Irbpnr), Line(5, 1m, 0.105m, 3.33m, 5m),
        ];
        FiscalLineInput[] b =
        [
            Line(1, 3m, 1.0049m, 0m, 15m, IcePct, Irbpnr), Line(2, 3m, 0.105m, 3.33m, 5m), Line(3, 2m, 2.4348m),
        ];
        Header(SriTaxCalculator.CalculateDocument(a, Scale4)).Should().Be(Header(SriTaxCalculator.CalculateDocument(b, Scale4)));
        SriTaxCalculator.CalculateDocument(a, Scale4).Lines.Where(l => l.LineNumber is 1 or 3).Select(l => l.Total).Distinct()
            .Should().ContainSingle("líneas equivalentes del producto 2.4348");
    }

    [Fact]
    public void Cantidades_fraccionarias_y_precio_de_6_decimales_no_dependen_del_reparto()
    {
        var single = Header(SriTaxCalculator.CalculateDocument([Line(1, 1.5m, 0.123457m, 12.5m)], Scale6));
        Header(SriTaxCalculator.CalculateDocument([Line(1, 0.75m, 0.123457m, 12.5m), Line(2, 0.75m, 0.123457m, 12.5m)], Scale6))
            .Should().Be(single);
        Header(SriTaxCalculator.CalculateDocument(
                [Line(1, 0.5m, 0.123457m, 12.5m), Line(2, 0.25m, 0.123457m, 12.5m), Line(3, 0.75m, 0.123457m, 12.5m)], Scale6))
            .Should().Be(single);
    }

    [Fact]
    public void Un_PVP_redondeado_no_es_lineal_en_la_cantidad()
    {
        // Resultado monetario frente a exacto: 0.105 → 0.13 por unidad, pero 2 unidades 0.24 (exacto 0.2415).
        SriTaxCalculator.CalculateDocument(Split(0.105m, 1m), Scale4).Total.Should().Be(0.13m);
        SriTaxCalculator.CalculateDocument(Split(0.105m, 2m), Scale4).Total.Should().Be(0.24m);
        SriTaxCalculator.CalculateDocument(Split(0.105m, 1m, 1m), Scale4).Total.Should().Be(0.24m);
    }

    [Fact]
    public void El_IVA_de_cabecera_ya_no_se_aparta_de_su_base_declarada_con_muchas_lineas()
    {
        var r = SriTaxCalculator.CalculateDocument(Enumerable.Range(1, 80).Select(i => Line(i, 1m, 0.104999m)).ToArray(), Scale6);
        (r.Subtotal, r.TotalTax).Should().Be((8.40m, 1.26m));
        r.TotalTax.Should().Be(Math.Round(r.Subtotal * 0.15m, 2, MidpointRounding.AwayFromZero));
    }
}
