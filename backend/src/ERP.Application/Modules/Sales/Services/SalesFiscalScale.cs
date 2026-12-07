using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Domain.Common;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// ADR-053 §3 — escalas operativas de la política de la empresa que el motor fiscal de ventas
/// necesita (cantidad, precio unitario de venta y porcentaje). Único punto de traducción desde
/// <see cref="EffectivePrecisionPolicyDto"/>; Domain nunca consulta la política.
/// </summary>
internal static class SalesFiscalScale
{
    public static FiscalOperationalScale From(EffectivePrecisionPolicyDto policy) =>
        new(policy.QuantityDecimals, policy.SalesUnitPriceDecimals, policy.PercentageDecimals);
}
