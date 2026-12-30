using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation;

/// <summary>Precio general vigente de una presentación completa: el que rige cuando ninguna lista aplica.</summary>
/// <param name="Key">Id de la presentación guardada o clave temporal de la solicitud.</param>
/// <param name="ConversionFactor">Cantidad base usada; ya incluida en el precio.</param>
/// <param name="NetPrice">Precio sin impuestos.</param>
/// <param name="Origin">Precio general propio o proporcional al precio base.</param>
public sealed record GeneralPresentationPriceDto(
    string Key,
    decimal ConversionFactor,
    decimal NetPrice,
    PresentationPriceOrigin Origin
);

/// <summary>Presentación de un ítem en creación.</summary>
/// <param name="Key">Clave temporal que identifica su resultado.</param>
/// <param name="ConversionFactor">Cantidad base; 1 para la unidad base.</param>
/// <param name="GeneralPrice">Precio general propio; null = automático.</param>
public sealed record DraftPresentationInput(string Key, decimal ConversionFactor, decimal? GeneralPrice = null);

/// <summary>
/// Precios generales de varias presentaciones guardadas de un ítem, con las consultas agrupadas de
/// <see cref="IPricingResolver.ResolveManyGeneralPresentationsAsync"/>. Solo lectura.
/// </summary>
public sealed record GetGeneralPresentationPricesQuery(
    Guid ItemId,
    IReadOnlyList<Guid> PackagingLevelIds,
    decimal? BaseSalePrice = null
) : IRequest<Result<IReadOnlyList<GeneralPresentationPriceDto>>>, ICompanyScopedRequest;

/// <summary>Los mismos precios para un ítem aún no creado, sobre los valores de su formulario.</summary>
public sealed record PreviewGeneralPresentationPricesQuery(
    decimal BaseSalePrice,
    IReadOnlyList<DraftPresentationInput> Presentations
) : IRequest<Result<IReadOnlyList<GeneralPresentationPriceDto>>>, ICompanyScopedRequest;

public sealed class GetGeneralPresentationPricesQueryValidator
    : AbstractValidator<GetGeneralPresentationPricesQuery>
{
    public GetGeneralPresentationPricesQueryValidator()
    {
        RuleFor(q => q.BaseSalePrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("El precio base no puede ser negativo.");
        RuleFor(q => q.PackagingLevelIds)
            .NotEmpty()
            .WithMessage("Indique al menos una presentación.");
    }
}

public sealed class PreviewGeneralPresentationPricesQueryValidator
    : AbstractValidator<PreviewGeneralPresentationPricesQuery>
{
    public PreviewGeneralPresentationPricesQueryValidator()
    {
        RuleFor(q => q.BaseSalePrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("El precio base no puede ser negativo.");
        RuleFor(q => q.Presentations)
            .NotEmpty()
            .WithMessage("Indique al menos una presentación.");
        RuleForEach(q => q.Presentations)
            .Must(p => !string.IsNullOrWhiteSpace(p?.Key))
            .WithMessage("Cada presentación requiere una clave.");
        RuleFor(q => q.Presentations)
            .Must(all => all.Select(p => p?.Key).Distinct().Count() == all.Count)
            .WithMessage("Las claves de las presentaciones no pueden repetirse.")
            .When(q => q.Presentations is not null);
    }
}

public sealed class GeneralPresentationPriceHandlers(
    IPricingResolver resolver,
    IPresentationPriceSimulator simulator
)
    : IRequestHandler<GetGeneralPresentationPricesQuery, Result<IReadOnlyList<GeneralPresentationPriceDto>>>,
        IRequestHandler<PreviewGeneralPresentationPricesQuery, Result<IReadOnlyList<GeneralPresentationPriceDto>>>
{
    public async Task<Result<IReadOnlyList<GeneralPresentationPriceDto>>> Handle(
        GetGeneralPresentationPricesQuery q,
        CancellationToken ct
    )
    {
        var prices = await resolver.ResolveManyGeneralPresentationsAsync(
            q.PackagingLevelIds.Select(id => new PresentationPriceKey(q.ItemId, id)).Distinct().ToList(),
            q.BaseSalePrice,
            ct
        );
        return prices.Values.FirstOrDefault(p => !p.IsSuccess) is { } failure
            ? Result<IReadOnlyList<GeneralPresentationPriceDto>>.Failure(failure.Error!, failure.Code)
            : Result<IReadOnlyList<GeneralPresentationPriceDto>>.Success(
                prices
                    .Select(p => new GeneralPresentationPriceDto(
                        p.Key.PackagingLevelId!.Value.ToString(),
                        p.Value.Value!.ConversionFactor,
                        p.Value.Value!.NetPresentationPrice,
                        p.Value.Value!.Origin
                    ))
                    .ToList()
            );
    }

    public async Task<Result<IReadOnlyList<GeneralPresentationPriceDto>>> Handle(
        PreviewGeneralPresentationPricesQuery q,
        CancellationToken ct
    )
    {
        var prices = await simulator.ResolveDraftGeneralPricesAsync(
            q.BaseSalePrice,
            q.Presentations
                .Select(p => new ItemPresentationSimulationInput(
                    ConversionFactor: p.ConversionFactor,
                    GeneralPrice: p.GeneralPrice is null ? null : new(p.GeneralPrice)
                ))
                .ToList(),
            ct
        );
        return prices.IsSuccess
            ? Result<IReadOnlyList<GeneralPresentationPriceDto>>.Success(
                q.Presentations.Zip(
                        prices.Value!,
                        (input, price) =>
                            new GeneralPresentationPriceDto(
                                input.Key,
                                price.ConversionFactor,
                                price.Decision.NetPrice,
                                price.Decision.Origin
                            )
                    )
                    .ToList()
            )
            : Result<IReadOnlyList<GeneralPresentationPriceDto>>.Failure(prices.Error!, prices.Code);
    }
}
