using System.Globalization;
using ERP.Domain.Common;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

/// <summary>
/// ADR-053 — tipo de columna de los importes exactos de línea de venta (factura, devolución y pedido):
/// <c>numeric(28,20)</c>, derivado de <see cref="FiscalPrecision.ExactAmountDigits"/> y
/// <see cref="FiscalPrecision.ExactAmount"/>. Todo importe que el motor admite (20 decimales, valor
/// menor que <see cref="FiscalPrecision.ExactAmountLimit"/>) se guarda y se lee como <see cref="decimal"/>
/// sin pérdida; PostgreSQL nunca necesita redondearlo.
/// </summary>
internal static class FiscalExactColumn
{
    public static readonly string Type = string.Create(
        CultureInfo.InvariantCulture,
        $"numeric({FiscalPrecision.ExactAmountDigits},{FiscalPrecision.ExactAmount})"
    );
}
