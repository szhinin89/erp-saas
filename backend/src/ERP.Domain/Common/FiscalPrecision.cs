namespace ERP.Domain.Common;

/// <summary>
/// Escalas decimales frozen del Estándar de Precisión Numérica (CLAUDE.md, congelado 2026-06-25).
/// Deben coincidir siempre con la escala física de columna PostgreSQL de cada campo consumidor.
/// </summary>
public static class FiscalPrecision
{
    public const int TaxAmount = 2; // numeric(18,2): importes monetarios declarados (cabeceras, pagos, CxC, asientos)
    public const int Quantity = 4; // numeric(18,4): QuantityInBaseUom
    public const int UnitCost = 6; // numeric(18,6): TotalLineCost, LandedUnitCost
    public const int Percentage = 2; // numeric(5,2): tarifa de IVA del catálogo oficial

    /// <summary>
    /// ADR-053 — escala de los importes exactos de línea de un documento de venta (bruto, descuento,
    /// base e impuestos de la fórmula oficial, sin redondear): <c>numeric(28,20)</c>.
    /// </summary>
    public const int ExactAmount = 20;

    /// <summary>
    /// ADR-053 — dígitos significativos de un importe exacto: los que <see cref="decimal"/> representa
    /// siempre sin pérdida (28). Con <see cref="ExactAmount"/> decimales, todo importe exacto es menor
    /// que <see cref="ExactAmountLimit"/>.
    /// </summary>
    public const int ExactAmountDigits = 28;

    /// <summary>Cota (exclusiva) del valor absoluto de un importe exacto: 10^(28 − 20) = 100 000 000.</summary>
    public const decimal ExactAmountLimit = 100_000_000m;
}
