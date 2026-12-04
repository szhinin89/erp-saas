using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Items;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Purchases;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// ADR-053 etapa 7 — cotización oficial del precio de venta de <b>una unidad base</b> (sin descuento)
/// para cada línea: desde el precio sin impuestos o desde el precio final objetivo. Misma
/// configuración tributaria y mismo motor que la factura; nunca persiste ni modifica precios. Una sola
/// solicitud cotiza todas las líneas de una pantalla (Productos, alta de productos desde Compras).
/// </summary>
/// <param name="Lines">Líneas a cotizar (1–200), en el orden de la respuesta.</param>
public sealed record QuoteSaleUnitPriceQuery(IReadOnlyList<SaleUnitPriceQuoteLine> Lines)
    : IRequest<Result<IReadOnlyList<SaleUnitPriceQuoteDto>>>,
        ICompanyScopedRequest;

/// <param name="VatCode">Código de IVA de venta en edición (aunque aún no esté guardado).</param>
/// <param name="IceCode">
/// ICE configurado en edición (catálogo SRI oficial); null = el producto no lleva ICE. Se aplica solo si
/// la empresa es responsable del ICE en ventas, igual que en la factura (ADR-032).
/// </param>
/// <param name="IrbpnrCode">IRBPNR configurado en edición; misma regla que <see cref="IceCode"/>.</param>
/// <param name="UnitPrice">Precio sin impuestos a cotizar; excluyente con <see cref="TargetTotal"/>.</param>
/// <param name="TargetTotal">Precio final objetivo; excluyente con <see cref="UnitPrice"/>.</param>
public sealed record SaleUnitPriceQuoteLine(
    string VatCode,
    string? IceCode,
    string? IrbpnrCode,
    decimal? UnitPrice,
    decimal? TargetTotal
);

/// <param name="UnitPrice">Precio sin impuestos (el que se guardaría como precio base).</param>
/// <param name="Total">Precio final oficial de una unidad.</param>
/// <param name="Representable">
/// Falso si ningún precio con la precisión de precios configurada produce exactamente el precio final
/// objetivo (verificado con el motor oficial).
/// </param>
/// <param name="TotalTax">Impuestos totales oficiales (IVA + ICE + IRBPNR) del documento cotizado.</param>
/// <param name="AppliedIceCode">ICE aplicado por la configuración de venta del ítem; null si no aplica.</param>
/// <param name="AppliedIrbpnrCode">IRBPNR aplicado por la configuración de venta del ítem; null si no aplica.</param>
public sealed record SaleUnitPriceQuoteDto(
    decimal UnitPrice,
    decimal TaxableBase,
    decimal VatAmount,
    decimal IceAmount,
    decimal IrbpnrAmount,
    decimal TotalTax,
    decimal Total,
    bool Representable,
    string? AppliedIceCode,
    string? AppliedIrbpnrCode
);

public sealed class QuoteSaleUnitPriceValidator : AbstractValidator<QuoteSaleUnitPriceQuery>
{
    public const int MaxLines = 200;

    public QuoteSaleUnitPriceValidator()
    {
        RuleFor(x => x.Lines)
            .NotEmpty()
            .WithMessage("Indique al menos un precio a cotizar.")
            .Must(lines => lines.Count <= MaxLines)
            .WithMessage($"Se pueden cotizar hasta {MaxLines} precios por solicitud.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.VatCode).NotEmpty().WithMessage("El código IVA es obligatorio.");
                line.RuleFor(l => l)
                    .Must(l => l.UnitPrice.HasValue != l.TargetTotal.HasValue)
                    .WithMessage("Indique el precio sin impuestos o el precio final, no ambos.");
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0).When(l => l.UnitPrice.HasValue);
                line.RuleFor(l => l.TargetTotal).GreaterThan(0).When(l => l.TargetTotal.HasValue);
            });
    }
}

public sealed class QuoteSaleUnitPriceHandler(
    ISriTaxResolver taxes,
    ICompanySpecialTaxResponsibilityRepository companyTaxes,
    ICompanyPrecisionPolicyProvider precision,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<QuoteSaleUnitPriceQuery, Result<IReadOnlyList<SaleUnitPriceQuoteDto>>>
{
    public async Task<Result<IReadOnlyList<SaleUnitPriceQuoteDto>>> Handle(
        QuoteSaleUnitPriceQuery q,
        CancellationToken ct
    )
    {
        var responsible = q.Lines.Any(l => !string.IsNullOrWhiteSpace(l.IceCode) || !string.IsNullOrWhiteSpace(l.IrbpnrCode))
            ? await companyTaxes.GetResponsibleSriTaxCategoryCodesAsync(company.CompanyId, tenant.TenantId, ct)
            : [];
        var scale = SalesFiscalScale.From(await precision.GetEffectiveAsync(ct));

        var quotes = new List<SaleUnitPriceQuoteDto>(q.Lines.Count);
        for (var index = 0; index < q.Lines.Count; index++)
        {
            var line = q.Lines[index];
            var configError = (await ItemSpecialTaxValidation.ResolveAsync(taxes, line.IceCode, line.IrbpnrCode, ct)).Error;
            if (configError is not null)
                return Failure(index, configError);
            var taxConfig = SalesUnitTaxConfig.Of(line.VatCode, line.IceCode, line.IrbpnrCode, responsible);

            if (line.UnitPrice is { } unitPrice)
            {
                var (result, error) = await SalesUnitPriceQuoter.QuoteAsync(
                    tenant.TenantId,
                    unitPrice,
                    taxConfig,
                    taxes,
                    scale,
                    ct
                );
                if (result is null)
                    return Failure(index, error!);
                quotes.Add(ToDto(unitPrice, result, representable: true, taxConfig));
                continue;
            }

            var (quote, quoteError) = await SalesUnitPriceQuoter.QuoteForTotalAsync(
                tenant.TenantId,
                line.TargetTotal!.Value,
                taxConfig,
                taxes,
                scale,
                ct
            );
            if (quote is null)
                return Failure(index, quoteError!);
            quotes.Add(ToDto(quote.UnitPrice, quote.Result, quote.Representable, taxConfig));
        }
        return Result<IReadOnlyList<SaleUnitPriceQuoteDto>>.Success(quotes);
    }

    private static Result<IReadOnlyList<SaleUnitPriceQuoteDto>> Failure(int index, string error) =>
        Result<IReadOnlyList<SaleUnitPriceQuoteDto>>.ValidationFailure($"Precio {index + 1}: {error}");

    private static SaleUnitPriceQuoteDto ToDto(
        decimal unitPrice,
        FiscalDocumentResult result,
        bool representable,
        SalesUnitTaxConfig taxConfig
    )
    {
        var line = result.Lines.Single();
        decimal AmountOf(string code) => line.Taxes.Where(t => t.TaxCode == code).Sum(t => t.Amount);
        return new(
            unitPrice,
            line.TaxableBase,
            AmountOf(SriTaxCategoryCodes.Vat),
            AmountOf(SriTaxCategoryCodes.Ice),
            AmountOf(SriTaxCategoryCodes.Irbpnr),
            result.TotalTax,
            result.Total,
            representable,
            taxConfig.IceCode,
            taxConfig.IrbpnrCode
        );
    }
}
