using System.Numerics;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using Xunit.Abstractions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ADR-053 — conservación de la precisión: el resultado exacto del motor se compara con un oráculo de
/// aritmética entera arbitraria (<see cref="BigInteger"/>), independiente de <see cref="decimal"/>.
/// Cada importe que el motor devuelve es exactamente el valor matemático; cuando el valor matemático no
/// cabe en la capacidad exacta (<see cref="FiscalPrecision.ExactAmount"/> decimales, menor que
/// <see cref="FiscalPrecision.ExactAmountLimit"/>), el motor lo rechaza: nunca lo redondea.
/// </summary>
public sealed class SriTaxCalculatorExactPrecisionTests(ITestOutputHelper output)
{
    // ── Oráculo: racional decimal n / 10^s con enteros arbitrarios ──────

    private readonly record struct Exact(BigInteger N, int S)
    {
        public static Exact Of(decimal value)
        {
            var bits = decimal.GetBits(value);
            var mantissa = (BigInteger)(uint)bits[0] | ((BigInteger)(uint)bits[1] << 32) | ((BigInteger)(uint)bits[2] << 64);
            var scale = (bits[3] >> 16) & 0xFF;
            return new(bits[3] < 0 ? -mantissa : mantissa, scale);
        }

        public static Exact operator *(Exact a, Exact b) => new(a.N * b.N, a.S + b.S);

        public static Exact operator +(Exact a, Exact b)
        {
            var s = Math.Max(a.S, b.S);
            return new(a.N * BigInteger.Pow(10, s - a.S) + b.N * BigInteger.Pow(10, s - b.S), s);
        }

        public static Exact operator -(Exact a, Exact b) => a + new Exact(-b.N, b.S);

        public Exact Percent => new(N, S + 2);

        /// <summary>Forma canónica (sin ceros finales) para comparar.</summary>
        public Exact Normal()
        {
            var (n, s) = (N, S);
            while (s > 0 && n % 10 == 0)
            {
                n /= 10;
                s--;
            }
            return new(n, s);
        }

        public bool FitsCapacity =>
            Normal().S <= FiscalPrecision.ExactAmount
            && BigInteger.Abs(N) < Of(FiscalPrecision.ExactAmountLimit).N * BigInteger.Pow(10, S);
    }

    private sealed record OracleLine(Exact Gross, Exact Discount, Exact Base, Exact Ice, Exact Vat, Exact Irbpnr, Exact Total)
    {
        public bool FitsCapacity =>
            new[] { Gross, Discount, Base, Ice, Vat, Irbpnr, Total, Base + Ice }.All(x => x.FitsCapacity);
    }

    /// <summary>Fórmula oficial en aritmética entera arbitraria.</summary>
    private static OracleLine Oracle(FiscalLineInput l)
    {
        var gross = Exact.Of(l.Quantity) * Exact.Of(l.UnitPrice);
        var discount = (gross * Exact.Of(l.DiscountPct)).Percent;
        var lineBase = gross - discount;
        Exact Special(FiscalSpecialTaxInput? t) =>
            t is null ? Exact.Of(0m)
            : t.CalculationType == SriTaxCalculationType.Specific ? Exact.Of(t.UnitValue!.Value) * Exact.Of(l.QuantityInBaseUom)
            : (lineBase * Exact.Of(t.Percentage!.Value)).Percent;
        var ice = Special(l.Ice);
        var irbpnr = Special(l.Irbpnr);
        var vat = ((lineBase + ice) * Exact.Of(l.Vat.Rate)).Percent;
        return new(gross, discount, lineBase, ice, vat, irbpnr, lineBase + ice + vat + irbpnr);
    }

    private static void ShouldBeExactly(decimal actual, Exact expected, string because) =>
        Exact.Of(actual).Normal().Should().Be(expected.Normal(), because);

    private static decimal Tax(FiscalExactLine line, string code) =>
        line.Taxes.Where(t => t.TaxCode == code).Sum(t => t.Amount);

    private static void ShouldMatchOracle(FiscalExactLine line, OracleLine oracle, string because)
    {
        ShouldBeExactly(line.GrossAmount, oracle.Gross, because);
        ShouldBeExactly(line.DiscountAmount, oracle.Discount, because);
        ShouldBeExactly(line.TaxableBase, oracle.Base, because);
        ShouldBeExactly(Tax(line, SriTaxCategoryCodes.Ice), oracle.Ice, because);
        ShouldBeExactly(Tax(line, SriTaxCategoryCodes.Vat), oracle.Vat, because);
        ShouldBeExactly(Tax(line, SriTaxCategoryCodes.Irbpnr), oracle.Irbpnr, because);
        ShouldBeExactly(line.Total, oracle.Total, because);
    }

    /// <summary>Escala máxima que admite la política (Σ decimales de precio + cantidad + porcentaje = 14).</summary>
    private static readonly FiscalOperationalScale MaximumAdmitted = new(6, 6, 2);

    // ── Límites máximos admitidos ───────────────────────────────────────

    [Fact]
    public void Limite_maximo_admitido_por_la_politica_con_IVA_es_exacto()
    {
        // Precio 6 decimales, cantidad 6, descuento 2 (máximo admitido), valores cerca del límite y una
        // tarifa de IVA con los 2 decimales que admite el catálogo (peor caso de la regla de la política).
        var input = new FiscalLineInput(1, 999.999999m, 999.999999m, 9999.999999m, 12.37m, new FiscalVatInput("4", 14.37m));

        var line = SriTaxCalculator.CalculateLine(input, MaximumAdmitted);

        ShouldMatchOracle(line, Oracle(input), "máximo admitido");
        DecimalScale.Decimals(line.Taxes.Single().Amount).Should().Be(FiscalPrecision.ExactAmount, "usa toda la capacidad exacta");
    }

    [Fact]
    public void Combinacion_que_excede_la_capacidad_exacta_se_rechaza_sin_redondear()
    {
        // 6 + 6 + 6 decimales (no admitido por la política): el IVA requiere 22 decimales.
        var input = new FiscalLineInput(1, 1.000001m, 1.000001m, 1.000001m, 1.000001m, new FiscalVatInput("4", 15m));

        var act = () => SriTaxCalculator.CalculateLine(input, new FiscalOperationalScale(6, 6, 6));

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*requiere 22 decimales*admite hasta 20*");
    }

    [Fact]
    public void Importe_de_linea_fuera_del_limite_se_rechaza()
    {
        var input = new FiscalLineInput(1, 10000m, 10000m, 10000m, 0m, new FiscalVatInput("4", 15m));

        var act = () => SriTaxCalculator.CalculateLine(input, MaximumAdmitted);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*excede la capacidad del cálculo exacto*");
    }

    [Fact]
    public void Total_del_documento_fuera_del_limite_se_rechaza()
    {
        FiscalLineInput Big(int n) => new(n, 1m, 1m, 50_000_000m, 0m, new FiscalVatInput("0", 0m));

        var act = () => SriTaxCalculator.CalculateDocument([Big(1), Big(2)], MaximumAdmitted);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*excede la capacidad del cálculo exacto*");
    }

    [Fact]
    public void Conversion_de_presentacion_aplica_los_especificos_sobre_las_unidades_base()
    {
        // 2 cajas de 20 unidades: los impuestos específicos se calculan sobre 40 unidades base.
        var input = new FiscalLineInput(
            1,
            2m,
            40m,
            12.3457m,
            5m,
            new FiscalVatInput("4", 15m),
            new FiscalSpecialTaxInput("3053", SriTaxCalculationType.Specific, null, 0.16m),
            new FiscalSpecialTaxInput("5001", SriTaxCalculationType.Specific, null, 0.02m)
        );

        var line = SriTaxCalculator.CalculateLine(input, MaximumAdmitted);

        Tax(line, SriTaxCategoryCodes.Ice).Should().Be(6.40m);
        Tax(line, SriTaxCategoryCodes.Irbpnr).Should().Be(0.80m);
        line.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Irbpnr).TaxableBase.Should().Be(40m);
        ShouldMatchOracle(line, Oracle(input), "conversión");
    }

    // ── Barrido: exacto o rechazo explícito, nunca pérdida silenciosa ───

    [Fact]
    public void Barrido_aleatorio_el_motor_es_exacto_o_rechaza_nunca_redondea()
    {
        var random = new Random(20261204);
        decimal Value(int integerDigits, int decimals)
        {
            var integer = integerDigits == 0 ? 0L : random.NextInt64((long)Math.Pow(10, integerDigits));
            var fraction = decimals == 0 ? 0L : random.NextInt64((long)Math.Pow(10, decimals));
            return integer + fraction / (decimal)Math.Pow(10, decimals);
        }
        FiscalSpecialTaxInput?[] ices =
        [
            null,
            new("3054", SriTaxCalculationType.Percentage, 75m, null),
            new("3055", SriTaxCalculationType.Percentage, 10.5m, null),
            new("3053", SriTaxCalculationType.Specific, null, 0.16m),
        ];
        FiscalSpecialTaxInput?[] irbpnrs = [null, new("5001", SriTaxCalculationType.Specific, null, 0.02m)];
        decimal[] vats = [0m, 5m, 15m];
        int exact = 0, rejected = 0;

        for (var i = 0; i < 20_000; i++)
        {
            var quantityDecimals = random.Next(0, 7);
            var priceDecimals = random.Next(2, 7);
            var percentageDecimals = random.Next(2, 7);
            var scale = new FiscalOperationalScale(quantityDecimals, priceDecimals, percentageDecimals);
            var quantity = Math.Max(Value(random.Next(0, 5), quantityDecimals), 1m);
            var input = new FiscalLineInput(
                1,
                quantity,
                quantity,
                Value(random.Next(0, 6), priceDecimals),
                Math.Min(Value(2, percentageDecimals), 100m),
                new FiscalVatInput(vats[i % vats.Length] == 0m ? "0" : "4", vats[i % vats.Length]),
                ices[random.Next(ices.Length)],
                irbpnrs[random.Next(irbpnrs.Length)]
            );
            var oracle = Oracle(input);
            var context = $"q={input.Quantity} p={input.UnitPrice} d={input.DiscountPct} iva={input.Vat.Rate} ice={input.Ice?.RateCode}";

            FiscalExactLine? line = null;
            try
            {
                line = SriTaxCalculator.CalculateLine(input, scale);
            }
            catch (DomainRuleViolationException)
            {
                // Una línea admitida por la política (Σ decimales ≤ 14, tarifas del catálogo sin
                // decimales) cuyo resultado cabe en la capacidad exacta nunca se rechaza.
                var admitted =
                    priceDecimals + quantityDecimals + percentageDecimals <= PrecisionPolicyDefinitions.MaxSalesExactInputDecimals
                    && input.Ice?.Percentage is null or 75m;
                (admitted && oracle.FitsCapacity).Should().BeFalse($"rechazo indebido: {context}");
                rejected++;
                continue;
            }
            ShouldMatchOracle(line, oracle, context);
            exact++;
        }

        output.WriteLine($"Exactos: {exact}; rechazados explícitamente: {rejected}.");
        exact.Should().BeGreaterThan(15_000);
    }
}
