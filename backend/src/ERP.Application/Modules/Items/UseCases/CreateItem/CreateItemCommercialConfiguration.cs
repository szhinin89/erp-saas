using System.Text.Json.Serialization;
using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Items.DTOs;
using ERP.Application.Items.UseCases.ItemPackagingLevels;
using ERP.Application.Modules.Pricing.UseCases.PresentationPrices;
using ERP.Application.Modules.Pricing.UseCases.PriceListItems;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using FluentValidation;
using FluentValidation.Results;
using MediatR;

namespace ERP.Application.Items.UseCases.CreateItem;

/// <summary>
/// Configuración comercial opcional del alta de un ítem (PRICING-PRESENTATIONS-01 F3-B1). Se crea con el ítem o
/// no se crea nada.
/// </summary>
/// <param name="Presentations">
/// Presentaciones del ítem. La marcada como base configura la que un producto recibe automáticamente; si no se
/// envía, esta se conserva.
/// </param>
/// <param name="PriceListIds">Listas activas a las que se asigna el ítem.</param>
/// <param name="PresentationPrices">Precios netos independientes de las presentaciones enviadas.</param>
public sealed record CreateItemCommercialConfiguration(
    IReadOnlyList<CreateItemPresentationDto>? Presentations = null,
    IReadOnlyList<Guid>? PriceListIds = null,
    IReadOnlyList<CreateItemPresentationPriceDto>? PresentationPrices = null
);

/// <param name="Key">
/// Identificador temporal de la solicitud: relaciona la presentación con sus precios. No se guarda; el
/// identificador definitivo lo asigna el servidor.
/// </param>
public sealed record CreateItemPresentationDto(
    string Key,
    string Name,
    int Level,
    decimal BaseQuantity,
    string UomCode,
    string? Barcode = null,
    decimal? Weight = null,
    bool IsBaseUnit = false,
    bool IsPurchaseDefault = false,
    bool IsSaleDefault = false
)
{
    internal PackagingLevelInput ToLevel(Guid? id) =>
        new(id, Name, Level, BaseQuantity, UomCode, Barcode, Weight, IsBaseUnit, IsPurchaseDefault, IsSaleDefault);
}

/// <param name="PresentationKey">Key de una presentación de la misma solicitud, distinta de la base.</param>
/// <param name="PriceListId">Null = precio general; con valor, una de las listas asignadas.</param>
/// <param name="Price">Precio neto de la presentación completa; cero es válido.</param>
public sealed record CreateItemPresentationPriceDto(
    string PresentationKey,
    Guid? PriceListId,
    [property: JsonRequired] decimal Price
);

/// <summary>
/// Solo valida lo propio de la solicitud (correlación y duplicados); las reglas de presentaciones y listas son
/// las de sus casos de uso.
/// </summary>
public sealed class CreateItemCommercialConfigurationValidator
    : AbstractValidator<CreateItemCommercialConfiguration>
{
    private static readonly ReplaceItemPackagingLevelsCommandValidator Levels = new();
    private static readonly SetItemPriceListsCommandValidator Lists = new();

    public CreateItemCommercialConfigurationValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleForEach(x => x.Presentations).NotNull().WithMessage("La presentación no es válida.");
        RuleForEach(x => x.PresentationPrices).NotNull().WithMessage("El precio de la presentación no es válido.");
        RuleForEach(x => x.Presentations)
            .ChildRules(p =>
                p.RuleFor(x => x.Key)
                    .NotEmpty()
                    .WithMessage("Indique el identificador temporal de la presentación.")
                    .MaximumLength(64)
                    .WithMessage("El identificador temporal de la presentación no puede exceder 64 caracteres.")
            );
        RuleFor(x => x.Presentations)
            .Must(list => list!.Select(p => p.Key).Distinct(StringComparer.Ordinal).Count() == list!.Count)
            .When(x => x.Presentations is not null)
            .WithMessage("No se puede repetir el identificador temporal de una presentación.");
        RuleFor(x => x)
            .Custom(
                (configuration, context) =>
                {
                    if (configuration.Presentations is { Count: > 0 } presentations)
                        Report(
                            Levels.Validate(
                                new ReplaceItemPackagingLevelsCommand(
                                    Guid.NewGuid(),
                                    presentations.Select(p => p.ToLevel(null)).ToList()
                                )
                            ),
                            nameof(ReplaceItemPackagingLevelsCommand.Levels),
                            nameof(CreateItemCommercialConfiguration.Presentations)
                        );
                    if (configuration.PriceListIds is { } lists)
                        Report(
                            Lists.Validate(new SetItemPriceListsCommand(Guid.NewGuid(), lists)),
                            nameof(SetItemPriceListsCommand.PriceListIds),
                            nameof(CreateItemCommercialConfiguration.PriceListIds)
                        );

                    void Report(ValidationResult result, string source, string target)
                    {
                        foreach (var error in result.Errors)
                            context.AddFailure(
                                context.PropertyChain.BuildPropertyName(
                                    error.PropertyName.Replace(source, target, StringComparison.Ordinal)
                                ),
                                error.ErrorMessage
                            );
                    }
                }
            );
        RuleForEach(x => x.PresentationPrices)
            .Must(
                (configuration, price) =>
                    configuration.Presentations?.Any(p => p.Key == price.PresentationKey) == true
            )
            .WithMessage("El precio hace referencia a una presentación que no está en la solicitud.");
        RuleFor(x => x.PresentationPrices)
            .Must(list => list!.Select(p => (p.PresentationKey, p.PriceListId)).Distinct().Count() == list!.Count)
            .When(x => x.PresentationPrices is not null)
            .WithMessage("No se puede enviar más de un precio para la misma presentación y lista.");
    }
}

/// <summary>Alta de un ítem que trae configuración comercial; la envía <see cref="CreateItemCommandHandler"/>.</summary>
public sealed record CreateItemWithCommercialConfigurationCommand(
    CreateItemCommand Item,
    CreateItemCommercialConfiguration Configuration
) : IRequest<Result<ItemDto>>, ICompanyScopedRequest;

/// <summary>
/// Compone en una sola transacción los casos de uso que el usuario ejecutaría por separado —alta, presentaciones,
/// listas y precios—: sus validaciones, permisos de Pricing, eventos y auditoría son los mismos. El primer fallo
/// revierte todo, incluido el ítem.
/// </summary>
public sealed class CreateItemWithCommercialConfigurationHandler(
    ISender mediator,
    IItemRepository items,
    IRuntimePermissionAuthorizer authorizer,
    IUnitOfWork unitOfWork,
    ICurrentTenant tenant,
    ICurrentUser user
) : IRequestHandler<CreateItemWithCommercialConfigurationCommand, Result<ItemDto>>
{
    public async Task<Result<ItemDto>> Handle(
        CreateItemWithCommercialConfigurationCommand cmd,
        CancellationToken ct
    )
    {
        // Es el permiso de los endpoints de presentaciones, listas y precios; el alta solo exige crear.
        if (
            !await authorizer.IsAuthorizedAsync(
                InventoryPermissions.ItemsEdit,
                user.UserId,
                user.Role ?? string.Empty,
                ct
            )
        )
            return Result<ItemDto>.Forbidden(
                "No tiene permiso para configurar presentaciones, listas ni precios del ítem."
            );

        // Con una transacción ajena abierta, su dueño decide el rollback.
        if (unitOfWork.HasActiveTransaction)
            return await CreateAsync(cmd, ct);

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var result = await CreateAsync(cmd, ct);
            if (result.IsSuccess)
                await unitOfWork.CommitAsync(ct);
            else
                await RollbackAsync();
            return result;
        }
        catch
        {
            await RollbackAsync();
            throw;
        }

        async Task RollbackAsync()
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearChangeTracker();
        }
    }

    private async Task<Result<ItemDto>> CreateAsync(
        CreateItemWithCommercialConfigurationCommand cmd,
        CancellationToken ct
    )
    {
        var created = await mediator.Send(cmd.Item with { CommercialConfiguration = null }, ct);
        if (!created.IsSuccess)
            return created;
        var dto = created.Value!;
        var itemId = dto.Id;

        var levelIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
        if (cmd.Configuration.Presentations is { Count: > 0 } presentations)
        {
            var item = (await items.GetByIdAsync(itemId, tenant.TenantId, ct))!;
            var packaging = await mediator.Send(
                new ReplaceItemPackagingLevelsCommand(
                    itemId,
                    ToLevels(presentations, item.PackagingLevels.SingleOrDefault(l => l.IsBaseUnit))
                ),
                ct
            );
            if (!packaging.IsSuccess)
                return Failed(packaging);
            dto = dto with { UpdatedAt = packaging.Value!.UpdatedAt };
            // El nivel es único en el ítem: identifica a cada presentación recién creada.
            foreach (var presentation in presentations)
                levelIds[presentation.Key] = packaging
                    .Value.PackagingLevels.Single(l => l.Level == presentation.Level)
                    .Id;
        }

        if (cmd.Configuration.PriceListIds is { Count: > 0 } lists)
        {
            var assigned = await mediator.Send(new SetItemPriceListsCommand(itemId, lists), ct);
            if (!assigned.IsSuccess)
                return Failed(assigned);
        }

        foreach (var price in cmd.Configuration.PresentationPrices ?? [])
        {
            var priced = await mediator.Send(
                new CreatePresentationPriceCommand(
                    itemId,
                    levelIds[price.PresentationKey],
                    price.PriceListId,
                    price.Price
                ),
                ct
            );
            if (!priced.IsSuccess)
                return Failed(priced);
        }
        return Result<ItemDto>.Success(dto);
    }

    /// <summary>La base enviada configura la creada con el producto; nunca añade una segunda.</summary>
    private static List<PackagingLevelInput> ToLevels(
        IReadOnlyList<CreateItemPresentationDto> presentations,
        ItemPackagingLevel? createdBase
    )
    {
        var levels = presentations.Select(p => p.ToLevel(p.IsBaseUnit ? createdBase?.Id : null)).ToList();
        if (createdBase is not null && !levels.Any(l => l.IsBaseUnit))
            levels.Insert(
                0,
                new(
                    createdBase.Id,
                    createdBase.Name,
                    createdBase.Level,
                    createdBase.BaseQuantity,
                    createdBase.UomCode,
                    createdBase.Barcode,
                    createdBase.Weight,
                    IsBaseUnit: true,
                    IsPurchaseDefault: !levels.Any(l => l.IsPurchaseDefault),
                    IsSaleDefault: !levels.Any(l => l.IsSaleDefault)
                )
            );
        return levels;
    }

    private static Result<ItemDto> Failed<T>(Result<T> result) =>
        Result<ItemDto>.Failure(result.Error!, result.Code);
}
