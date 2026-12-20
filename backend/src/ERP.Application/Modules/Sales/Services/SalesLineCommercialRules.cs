using ERP.Domain.Common;
using ERP.Domain.Configuration.Interfaces;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// Reglas comerciales de una línea de venta, compartidas por la factura y la Orden de Pedido
/// (PEDIDOS-VENTA-V1 F1): única implementación, nunca copiada. Devuelven el mensaje de rechazo o
/// null si la línea cumple.
/// </summary>
internal static class SalesLineCommercialRules
{
    /// <summary>
    /// ADR-053 §21 — precio unitario de una presentación: el precio por unidad base que resolvió la
    /// autoridad de precios (<c>IPricingResolver</c>) × la cantidad base de la presentación, a la escala
    /// con la que se persiste el precio de venta (<c>salesUnitPriceDecimals</c>). Única fórmula: la usan
    /// el precio del ítem, la re-tarificación por cambio de cliente y el precio de lista de las líneas.
    /// Para un precio acordado de pedido, el divisor es el factor de su presentación de origen;
    /// se redondea solo el resultado de precio × factor destino ÷ factor origen.
    /// </summary>
    public static decimal PresentationUnitPrice(
        decimal baseUnitPrice,
        decimal conversionFactor,
        int salesUnitPriceDecimals,
        decimal sourceConversionFactor = 1m
    ) =>
        Math.Round(
            baseUnitPrice * conversionFactor / sourceConversionFactor,
            salesUnitPriceDecimals,
            MidpointRounding.AwayFromZero
        );

    /// <summary>
    /// POS-DISCOUNT-RULES-01 (sales.pos.allow_manual_discount / max_discount_percent):
    /// <paramref name="discountPct"/> es siempre un descuento MANUAL de línea — un descuento por
    /// lista de precios/promoción ya viene reflejado en el precio unitario (precio ya resuelto más
    /// bajo), nunca en este campo, así que no hay riesgo de bloquear un descuento automático del
    /// pricing engine aquí (regla 4/5 del bloque). No confundir con el piso de precio por ítem
    /// (<see cref="PriceFloorError"/>) — ese valida el precio unitario contra el catálogo del
    /// producto, es un mecanismo distinto.
    /// </summary>
    public static string? ManualDiscountError(
        string description,
        decimal discountPct,
        SalesPosPreferences salesPosPreferences
    )
    {
        if (discountPct == 0m)
            return null;

        if (!salesPosPreferences.AllowManualDiscount)
            return $"Línea '{description}': esta empresa no permite aplicar descuentos manuales.";

        if (
            salesPosPreferences.MaxDiscountPercent > 0m
            && discountPct > salesPosPreferences.MaxDiscountPercent
        )
            return $"Línea '{description}': el descuento máximo permitido es {salesPosPreferences.MaxDiscountPercent}%.";

        return null;
    }

    /// <summary>
    /// SALES-OPERATIONAL-PRECISION-01: la cantidad capturada no puede exceder los decimales de
    /// cantidad de la política de la empresa (<c>QuantityDecimals</c> de CompanyPrecisionPolicy).
    /// Se rechaza, nunca se redondea.
    /// </summary>
    public static string? QuantityScaleError(string label, decimal quantity, int quantityDecimals) =>
        !DecimalScale.Fits(quantity, quantityDecimals)
            ? $"Línea '{label}': la cantidad admite hasta {quantityDecimals} decimales."
            : null;

    /// <summary>
    /// SALES-OPERATIONAL-PRECISION-01: un porcentaje de descuento (de línea o global) no puede
    /// exceder los decimales de porcentaje de la política de la empresa (<c>PercentageDecimals</c>).
    /// <paramref name="label"/> null = descuento global del documento.
    /// </summary>
    public static string? PercentageScaleError(string? label, decimal pct, int percentageDecimals)
    {
        if (DecimalScale.Fits(pct, percentageDecimals))
            return null;
        return label is null
            ? $"El descuento admite hasta {percentageDecimals} decimales."
            : $"Línea '{label}': el descuento admite hasta {percentageDecimals} decimales.";
    }

    /// <summary>
    /// Piso de precio configurado en el maestro del ítem. El precio resuelto por el Pricing Engine
    /// es siempre por unidad base — al vender por presentación (ej. caja x12), el piso se escala por
    /// <paramref name="conversionFactor"/> (SALES-PRESENTATIONS-02); no se crea una tabla de
    /// precios por presentación, ni se toca PricingResolver.
    /// </summary>
    public static string? PriceFloorError(
        string description,
        decimal unitPrice,
        decimal resolvedBaseUnitPrice,
        decimal conversionFactor,
        decimal? maxDiscountPercent
    )
    {
        var resolvedPrice = resolvedBaseUnitPrice * conversionFactor;
        if (maxDiscountPercent.HasValue)
        {
            var minAllowed = resolvedPrice * (1 - maxDiscountPercent.Value / 100m);
            if (unitPrice < minAllowed)
                return $"Línea '{description}': el precio ingresado excede el descuento máximo permitido para este producto ({maxDiscountPercent.Value}%).";
        }

        return null;
    }
}
