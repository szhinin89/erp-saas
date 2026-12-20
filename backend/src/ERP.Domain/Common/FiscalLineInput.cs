using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Common;

/// <summary>
/// ADR-053 §5 — entrada de una línea de documento de venta para
/// <see cref="SriTaxCalculator.CalculateDocument"/>. Contiene solo insumos: cantidad, precio y porcentaje ya
/// validados contra <c>CompanyPrecisionPolicy</c> por Application (el motor vuelve a comprobarlos y rechaza,
/// nunca redondea) y la configuración tributaria resuelta desde el catálogo oficial (<c>ISriTaxResolver</c>).
/// El motor no define tarifas, códigos ni valores tributarios.
/// </summary>
/// <param name="LineNumber">Ordinal único dentro del documento; desempata el reparto determinista.</param>
/// <param name="Quantity">Cantidad de la línea, en la escala <c>QuantityDecimals</c> de la política.</param>
/// <param name="QuantityInBaseUom">Unidades base exactas de la línea (<see cref="BaseUnitQuantity"/>, cantidad × factor); base de los impuestos específicos.</param>
/// <param name="UnitPrice">Precio unitario neto, en la escala <c>SalesUnitPriceDecimals</c> de la política.</param>
/// <param name="DiscountPct">Descuento de línea (0..100), en la escala <c>PercentageDecimals</c> de la política.</param>
/// <param name="Vat">IVA de la línea (obligatorio: los documentos no generan impuestos, los consumen del ítem).</param>
/// <param name="Ice">ICE de la línea, si aplica.</param>
/// <param name="Irbpnr">IRBPNR de la línea, si aplica.</param>
public sealed record FiscalLineInput(
    int LineNumber,
    decimal Quantity,
    decimal QuantityInBaseUom,
    decimal UnitPrice,
    decimal DiscountPct,
    FiscalVatInput Vat,
    FiscalSpecialTaxInput? Ice = null,
    FiscalSpecialTaxInput? Irbpnr = null
);

/// <summary>Tarifa de IVA de la línea tal como la entrega el catálogo oficial.</summary>
/// <param name="RateCode">Código de porcentaje SRI (codigoPorcentaje).</param>
/// <param name="Rate">Tarifa en porcentaje.</param>
public sealed record FiscalVatInput(string RateCode, decimal Rate);

/// <summary>
/// ICE o IRBPNR de la línea tal como lo entrega el catálogo oficial (<c>SriTaxCatalogEntry</c>):
/// <see cref="SriTaxCalculationType.Percentage"/> usa <paramref name="Percentage"/> sobre la base;
/// <see cref="SriTaxCalculationType.Specific"/> usa <paramref name="UnitValue"/> por unidad base.
/// <see cref="SriTaxCalculationType.Mixed"/> no habilita cálculo operativo y se rechaza.
/// </summary>
public sealed record FiscalSpecialTaxInput(
    string RateCode,
    SriTaxCalculationType CalculationType,
    decimal? Percentage,
    decimal? UnitValue
);

/// <summary>
/// Escalas operativas de la política de la empresa (<c>EffectivePrecisionPolicyDto</c>), pasadas
/// explícitamente por Application: Domain no consulta configuración empresarial.
/// </summary>
public sealed record FiscalOperationalScale(
    int QuantityDecimals,
    int UnitPriceDecimals,
    int PercentageDecimals
);
