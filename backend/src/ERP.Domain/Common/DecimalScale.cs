namespace ERP.Domain.Common;

/// <summary>
/// Predicado único de escala decimal (Estándar de Precisión Numérica): un valor cumple una escala si
/// tiene como máximo <c>decimals</c> decimales significativos. No define escalas: los dígitos provienen
/// siempre de su fuente oficial (<c>CompanyPrecisionPolicy</c> / <c>PrecisionPolicyDefinitions</c> para la
/// precisión operativa, <see cref="FiscalPrecision"/> o la constante del contrato para escalas fijas).
/// Cada consumidor conserva su propio rechazo (mensaje, tipo de excepción o resultado); un valor fuera de
/// escala se rechaza, nunca se redondea.
/// </summary>
public static class DecimalScale
{
    public static bool Fits(decimal value, int decimals) => decimal.Round(value, decimals) == value;

    /// <summary>
    /// Decimales significativos de <paramref name="value"/>: la menor escala que cumple
    /// (<see cref="Fits"/>). Sin ceros finales: <c>15.00m</c> → 0, <c>2.4348m</c> → 4.
    /// </summary>
    public static int Decimals(decimal value)
    {
        var decimals = 0;
        while (!Fits(value, decimals))
            decimals++;
        return decimals;
    }
}
