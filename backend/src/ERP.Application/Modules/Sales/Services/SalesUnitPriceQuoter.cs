using ERP.Application.Common.Services;
using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>Configuración tributaria de venta de una unidad: IVA del ítem e ICE/IRBPNR aplicables.</summary>
internal sealed record SalesUnitTaxConfig(string VatCode, string? IceCode, string? IrbpnrCode)
{
    /// <summary>
    /// Configuración en edición (aún no guardada): IVA, ICE e IRBPNR indicados por el usuario, con la
    /// misma decisión de la factura sobre la responsabilidad de la empresa.
    /// </summary>
    public static SalesUnitTaxConfig Of(
        string vatCode,
        string? configuredIceCode,
        string? configuredIrbpnrCode,
        IReadOnlyCollection<string> companyResponsibleCodes
    )
    {
        var (iceCode, irbpnrCode) = SalesItemSpecialTaxCodes.Resolve(
            configuredIceCode,
            configuredIrbpnrCode,
            companyResponsibleCodes
        );
        return new(vatCode, iceCode, irbpnrCode);
    }

    /// <summary>
    /// Misma decisión que la factura: IVA de venta del ítem; ICE/IRBPNR solo si el ítem los tiene
    /// activos y la empresa es responsable (<see cref="SalesItemSpecialTaxCodes"/>).
    /// </summary>
    public static SalesUnitTaxConfig Of(
        Item item,
        string vatCode,
        IReadOnlyCollection<string> companyResponsibleCodes
    )
    {
        var (iceCode, irbpnrCode) = SalesItemSpecialTaxCodes.Resolve(item, companyResponsibleCodes);
        return new(vatCode, iceCode, irbpnrCode);
    }
}

/// <summary>
/// ADR-053 etapa 7 — resultado oficial de vender <b>una unidad</b> (unidad base, sin descuento) con
/// la configuración tributaria de venta. Construye una línea de factura transitoria (nunca se
/// persiste), le aplica el resolutor oficial (<see cref="SalesLineTaxResolver"/>) y la calcula con el
/// motor del documento: es exactamente lo que la factura produciría para esa unidad. Lo consumen el
/// buscador de artículos y la cotización de precio de Productos; no contiene fórmulas propias.
/// </summary>
internal static class SalesUnitPriceQuoter
{
    /// <summary>
    /// Resultado oficial de una unidad al precio sin impuestos <paramref name="unitPrice"/>.
    /// <paramref name="conversionFactor"/> es la cantidad base de la presentación vendida (1 = unidad
    /// base): la misma línea que la factura construye para esa presentación, de modo que los impuestos
    /// específicos se calculan sobre sus unidades base (ADR-053 §21, ADR-032).
    /// <paramref name="discountPct"/> es el descuento de esa línea.
    /// </summary>
    public static async Task<(FiscalDocumentResult? Result, string? Error)> QuoteAsync(
        Guid tenantId,
        decimal unitPrice,
        SalesUnitTaxConfig taxes,
        ISriTaxResolver taxResolver,
        FiscalOperationalScale scale,
        CancellationToken ct,
        decimal conversionFactor = 1m,
        decimal discountPct = 0m
    )
    {
        var (line, error) = await ConfigureAsync(tenantId, unitPrice, taxes, taxResolver, ct, conversionFactor, discountPct);
        if (line is null)
            return (null, error);
        try
        {
            return (SalesInvoiceDetail.CalculateDocument([line], scale), null);
        }
        catch (DomainRuleViolationException ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// Precio sin impuestos cuyo resultado oficial de una unidad se acerca a <paramref name="targetTotal"/>
    /// e indica si lo reproduce exactamente con la precisión de precios configurada.
    /// </summary>
    public static async Task<(FiscalUnitPriceQuote? Quote, string? Error)> QuoteForTotalAsync(
        Guid tenantId,
        decimal targetTotal,
        SalesUnitTaxConfig taxes,
        ISriTaxResolver taxResolver,
        FiscalOperationalScale scale,
        CancellationToken ct
    )
    {
        var (line, error) = await ConfigureAsync(tenantId, 0m, taxes, taxResolver, ct);
        if (line is null)
            return (null, error);
        try
        {
            return (SalesInvoiceDetail.QuoteUnitPriceForTotal(line, targetTotal, scale), null);
        }
        catch (DomainRuleViolationException ex)
        {
            return (null, ex.Message);
        }
    }

    private static async Task<(SalesInvoiceDetail? Line, string? Error)> ConfigureAsync(
        Guid tenantId,
        decimal unitPrice,
        SalesUnitTaxConfig taxes,
        ISriTaxResolver taxResolver,
        CancellationToken ct,
        decimal conversionFactor = 1m,
        decimal discountPct = 0m
    )
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            tenantId,
            "Cotización de una unidad",
            1m,
            unitPrice,
            taxes.VatCode,
            "UNIT",
            discountPct: discountPct,
            iceCode: taxes.IceCode,
            conversionFactor: conversionFactor
        );
        var error = await SalesLineTaxResolver.ResolveTaxesAsync(line, taxResolver, taxes.IrbpnrCode, ct);
        return error is null ? (line, null) : (null, error);
    }
}
