using ERP.Domain.Common;
using ERP.Domain.Configuration.Entities;

namespace ERP.Application.Tests;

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
}
