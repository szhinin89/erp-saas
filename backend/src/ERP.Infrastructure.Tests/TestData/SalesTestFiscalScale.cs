using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Infrastructure.Tests;

/// <summary>
/// Escala del motor fiscal de ventas (ADR-053) para pruebas que no ejercitan la política de precisión
/// de una empresa: los máximos de <see cref="PrecisionPolicyDefinitions"/> (única fuente de rangos), que
/// aceptan los datos de prueba existentes sin redefinir límites.
/// </summary>
internal static class SalesTestFiscalScale
{
    public static readonly FiscalOperationalScale Maximum = new(
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.QuantityDecimals).Max,
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.SalesUnitPriceDecimals).Max,
        (int)PrecisionPolicyDefinitions.Get(PrecisionPolicyDefinitions.PercentageDecimals).Max
    );

    /// <summary>
    /// Fixtures anteriores a ADR-053 creaban líneas sin configuración tributaria y el cálculo previo
    /// asumía en silencio tarifa 0 %. Hace explícita esa misma configuración (IVA 0 % con el código de
    /// la línea; ICE 0 % si la línea tenía código ICE) solo en las líneas que no tienen IVA configurado:
    /// mismos importes que antes, sin valores de respaldo en el dominio.
    /// </summary>
    public static IReadOnlyList<SalesInvoiceDetail> WithExplicitZeroVat(IEnumerable<SalesInvoiceDetail> lines)
    {
        var list = lines.ToList();
        foreach (var line in list.Where(l => l.Taxes.All(t => t.TaxCode != SriTaxCategoryCodes.Vat)))
            line.ApplyTaxes(line.VatCode, 0m, null, line.IceCode, 0m, null);
        return list;
    }
}
