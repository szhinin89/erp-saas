using ERP.Domain.Configuration.Entities;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Common;

/// <summary>
/// ADR-053 §21 — única autoridad de conversión de una cantidad de presentación a unidades base
/// (cantidad × factor de conversión). El resultado es el producto matemático exacto: nunca se redondea.
/// La precisión de la cantidad capturada y la del factor las valida <c>CompanyPrecisionPolicy</c>
/// (<c>quantityDecimals</c>, <c>conversionFactorDecimals</c>); la cantidad base derivada tiene como
/// máximo la suma de ambos máximos (<see cref="Decimals"/>) y se persiste en <see cref="ColumnType"/>.
/// </summary>
public static class BaseUnitQuantity
{
    /// <summary>
    /// Decimales de una cantidad en unidad base: los máximos de la política para cantidad y factor
    /// (6 + 10 = 16). Escala técnica de toda columna de cantidad en unidad base.
    /// </summary>
    public const int Decimals =
        PrecisionPolicyDefinitions.MaxQuantityDecimals
        + PrecisionPolicyDefinitions.MaxConversionFactorDecimals;

    /// <summary>
    /// Dígitos significativos que <see cref="decimal"/> representa siempre sin pérdida (28): con
    /// <see cref="Decimals"/> decimales, la parte entera admite 12 dígitos.
    /// </summary>
    public const int Digits = FiscalPrecision.ExactAmountDigits;

    /// <summary>Cota (exclusiva) del valor absoluto de una cantidad base: 10^(28 − 16).</summary>
    public const decimal Limit = 1_000_000_000_000m;

    /// <summary>Tipo PostgreSQL de toda columna de cantidad en unidad base: <c>numeric(28,16)</c>.</summary>
    public static string ColumnType { get; } = $"numeric({Digits},{Decimals})";

    /// <summary>
    /// Unidades base de <paramref name="quantity"/> unidades de una presentación de factor
    /// <paramref name="conversionFactor"/>: el producto exacto. Se rechaza (nunca se redondea) un
    /// producto que excede la capacidad: más de <see cref="Decimals"/> decimales o un valor absoluto de
    /// <see cref="Limit"/> o más. Dentro de esa capacidad el producto tiene a lo sumo 28 dígitos y
    /// <see cref="decimal"/> lo calcula sin pérdida.
    /// </summary>
    public static decimal FromPresentation(decimal quantity, decimal conversionFactor)
    {
        if (conversionFactor <= 0)
            throw new DomainRuleViolationException(
                "El factor de conversión debe ser mayor a cero."
            );
        var decimals = DecimalScale.Decimals(quantity) + DecimalScale.Decimals(conversionFactor);
        if (decimals > Decimals)
            throw new DomainRuleViolationException(
                $"La cantidad en unidad base ({quantity} × {conversionFactor}) requiere {decimals} decimales; se admiten hasta {Decimals}."
            );
        if (
            Math.Abs(quantity) >= Limit
            || conversionFactor >= Limit
            || Math.Abs(quantity) * conversionFactor >= Limit
        )
            throw new DomainRuleViolationException(
                $"La cantidad en unidad base ({quantity} × {conversionFactor}) excede la capacidad admitida (menor que {Limit})."
            );
        return quantity * conversionFactor;
    }

    /// <summary>
    /// Presentaciones completas que contienen <paramref name="baseQuantity"/> unidades base, con
    /// <paramref name="quantityDecimals"/> decimales y hacia abajo: nunca se informa una presentación
    /// que no está completa. Conversión inversa de <see cref="FromPresentation"/>.
    /// </summary>
    public static decimal CompletePresentations(
        decimal baseQuantity,
        decimal conversionFactor,
        int quantityDecimals
    )
    {
        if (conversionFactor <= 0)
            throw new DomainRuleViolationException(
                "El factor de conversión debe ser mayor a cero."
            );
        return decimal.Round(
            baseQuantity / conversionFactor,
            quantityDecimals,
            MidpointRounding.ToNegativeInfinity
        );
    }
}
