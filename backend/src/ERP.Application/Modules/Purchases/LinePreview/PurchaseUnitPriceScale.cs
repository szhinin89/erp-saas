namespace ERP.Application.Modules.Purchases.LinePreview;

/// <summary>
/// Escala con la que Compras persiste el precio unitario de una línea: <c>purchaseUnitPriceDecimals</c>
/// de la política, redondeo AwayFromZero. Única regla: la aplican el guardado del borrador y su vista
/// previa (ADR-053 §21).
/// </summary>
internal static class PurchaseUnitPriceScale
{
    public static decimal Normalize(decimal unitPrice, int purchaseUnitPriceDecimals) =>
        Math.Round(unitPrice, purchaseUnitPriceDecimals, MidpointRounding.AwayFromZero);
}
