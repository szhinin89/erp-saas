using ERP.Application.Access.Authorization;
using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Pricing.UseCases.PresentationPrices;

// ── Commands & Queries ──────────────────────────────────────────────────

/// <summary>
/// Configuraciones activas e inactivas del ítem. Las de lista solo se incluyen si el usuario tiene
/// <see cref="PricingPermissions.View"/>.
/// </summary>
public sealed record GetItemPresentationPricesQuery(Guid ItemId)
    : IRequest<Result<IReadOnlyList<PresentationPriceDto>>>,
        ICompanyScopedRequest;

/// <summary>Nunca reactiva ni duplica: si la identidad ya existe (activa o inactiva) devuelve conflicto.</summary>
public sealed record CreatePresentationPriceCommand(
    Guid ItemId,
    Guid PackagingLevelId,
    Guid? PriceListId,
    decimal Price
) : IRequest<Result<PresentationPriceDto>>, ICompanyScopedRequest;

public sealed record UpdatePresentationPriceCommand(
    Guid ItemId,
    Guid Id,
    decimal Price,
    uint RowVersion
) : IRequest<Result<PresentationPriceDto>>, ICompanyScopedRequest;

public sealed record SetPresentationPriceActiveCommand(
    Guid ItemId,
    Guid Id,
    bool IsActive,
    uint RowVersion
) : IRequest<Result<PresentationPriceDto>>, ICompanyScopedRequest;

// ── Validators ──────────────────────────────────────────────────────────

public sealed class CreatePresentationPriceCommandValidator
    : AbstractValidator<CreatePresentationPriceCommand>
{
    public CreatePresentationPriceCommandValidator()
    {
        RuleFor(x => x.ItemId).NotEmpty();
        RuleFor(x => x.PackagingLevelId).NotEmpty().WithMessage("Seleccione la presentación.");
        RuleFor(x => x.PriceListId)
            .NotEqual(Guid.Empty)
            .When(x => x.PriceListId.HasValue)
            .WithMessage("La lista de precios indicada no es válida.");
    }
}

public sealed class UpdatePresentationPriceCommandValidator
    : AbstractValidator<UpdatePresentationPriceCommand>
{
    public const string RowVersionRequired =
        "Indique la versión del precio que está modificando (rowVersion).";

    public UpdatePresentationPriceCommandValidator()
    {
        RuleFor(x => x.ItemId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.RowVersion).NotEmpty().WithMessage(RowVersionRequired);
    }
}

public sealed class SetPresentationPriceActiveCommandValidator
    : AbstractValidator<SetPresentationPriceActiveCommand>
{
    public SetPresentationPriceActiveCommandValidator()
    {
        RuleFor(x => x.ItemId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithMessage(UpdatePresentationPriceCommandValidator.RowVersionRequired);
    }
}

// ── Handlers ────────────────────────────────────────────────────────────

public sealed class GetItemPresentationPricesHandler(
    IItemRepository items,
    IPresentationPriceRepository prices,
    IAuditReader<PresentationPriceAudit> audits,
    IRuntimePermissionAuthorizer authorizer,
    IOperationalContext context
)
    : IRequestHandler<
        GetItemPresentationPricesQuery,
        Result<IReadOnlyList<PresentationPriceDto>>
    >
{
    public async Task<Result<IReadOnlyList<PresentationPriceDto>>> Handle(
        GetItemPresentationPricesQuery q,
        CancellationToken ct
    )
    {
        if (await items.GetByIdLightAsync(q.ItemId, context.TenantId, ct) is null)
            return Result<IReadOnlyList<PresentationPriceDto>>.NotFound("Ítem no encontrado.");

        var rows = await prices.GetByItemAsync(context.TenantId, q.ItemId, ct);
        if (
            rows.Any(p => p.PriceListId.HasValue)
            && !await authorizer.IsAuthorizedAsync(
                PricingPermissions.View,
                context.UserId,
                context.Role ?? string.Empty,
                ct
            )
        )
            rows = rows.Where(p => p.PriceListId is null).ToList();

        return Result<IReadOnlyList<PresentationPriceDto>>.Success(
            await PresentationPriceMapping.ToDtosAsync(rows, prices, audits, context.TenantId, ct)
        );
    }
}

/// <summary>
/// PRICING-PRESENTATIONS-01 F3-A — mutaciones de <see cref="PresentationPrice"/>. Cada una bloquea la fila
/// del ítem antes de leer nada y mantiene el bloqueo hasta el commit: el retiro de una lista y el cambio de
/// presentaciones toman el mismo bloqueo, así que las validaciones no pueden quedar obsoletas al guardar.
/// </summary>
public sealed class PresentationPriceCommandHandler(
    IItemRepository items,
    IPriceListRepository priceLists,
    IPriceListItemRepository assignments,
    IPresentationPriceRepository prices,
    IAuditReader<PresentationPriceAudit> audits,
    ICompanyPrecisionPolicyProvider precision,
    IRuntimePermissionAuthorizer authorizer,
    IUnitOfWork unitOfWork,
    IOperationalContext context
)
    : IRequestHandler<CreatePresentationPriceCommand, Result<PresentationPriceDto>>,
        IRequestHandler<UpdatePresentationPriceCommand, Result<PresentationPriceDto>>,
        IRequestHandler<SetPresentationPriceActiveCommand, Result<PresentationPriceDto>>
{
    public Task<Result<PresentationPriceDto>> Handle(
        CreatePresentationPriceCommand cmd,
        CancellationToken ct
    ) =>
        WithLockedItemAsync(
            cmd.ItemId,
            async item =>
            {
                if (await PermissionErrorAsync(cmd.PriceListId, PricingPermissions.Create, ct) is { } denied)
                    return denied;
                if (await TargetErrorAsync(item, cmd.PackagingLevelId, cmd.PriceListId, ct) is { } invalid)
                    return invalid;
                var existing = await prices.FindByKeyAsync(
                    context.TenantId,
                    cmd.ItemId,
                    cmd.PackagingLevelId,
                    cmd.PriceListId,
                    ct
                );
                if (existing is not null)
                    return Result<PresentationPriceDto>.UniqueViolation(
                        existing.IsActive
                            ? "La presentación ya tiene un precio configurado; modifique el existente."
                            : "La presentación ya tiene un precio desactivado; reactívelo en lugar de crear otro."
                    );

                var price = PresentationPrice.Create(
                    context.TenantId,
                    context.CompanyId,
                    cmd.ItemId,
                    cmd.PackagingLevelId,
                    cmd.PriceListId,
                    cmd.Price,
                    await PriceDecimalsAsync(ct),
                    context.UserId
                );
                await prices.AddAsync(price, ct);
                return await SaveAsync(price, ct);
            },
            ct
        );

    public Task<Result<PresentationPriceDto>> Handle(
        UpdatePresentationPriceCommand cmd,
        CancellationToken ct
    ) =>
        MutateAsync(
            cmd.ItemId,
            cmd.Id,
            cmd.RowVersion,
            PricingPermissions.Update,
            requiresValidTarget: true,
            async price => price.ChangePrice(cmd.Price, await PriceDecimalsAsync(ct), context.UserId),
            ct
        );

    // Mismos permisos que las reglas de lista: desactivar es su «eliminar»; reactivar, actualizar.
    public Task<Result<PresentationPriceDto>> Handle(
        SetPresentationPriceActiveCommand cmd,
        CancellationToken ct
    ) =>
        MutateAsync(
            cmd.ItemId,
            cmd.Id,
            cmd.RowVersion,
            cmd.IsActive ? PricingPermissions.Update : PricingPermissions.Delete,
            // Desactivar siempre es posible, aunque la lista o la presentación ya no estén vigentes.
            requiresValidTarget: cmd.IsActive,
            price =>
            {
                if (cmd.IsActive)
                    price.Enable(context.UserId);
                else
                    price.Disable(context.UserId);
                return Task.CompletedTask;
            },
            ct
        );

    private Task<Result<PresentationPriceDto>> MutateAsync(
        Guid itemId,
        Guid priceId,
        uint rowVersion,
        string listPermission,
        bool requiresValidTarget,
        Func<PresentationPrice, Task> change,
        CancellationToken ct
    ) =>
        WithLockedItemAsync(
            itemId,
            async item =>
            {
                var price = await prices.GetByIdAsync(context.TenantId, priceId, ct);
                if (price is null || price.ItemId != itemId)
                    return Result<PresentationPriceDto>.NotFound("Precio de presentación no encontrado.");
                if (await PermissionErrorAsync(price.PriceListId, listPermission, ct) is { } denied)
                    return denied;
                if (prices.GetRowVersion(price) != rowVersion)
                    return Result<PresentationPriceDto>.Failure(
                        "El precio fue modificado por otro usuario. Actualice los datos e intente nuevamente.",
                        ApiResponseCodes.Common.ConcurrencyConflict
                    );
                if (
                    requiresValidTarget
                    && await TargetErrorAsync(item, price.PackagingLevelId, price.PriceListId, ct)
                        is { } invalid
                )
                    return invalid;

                prices.SetExpectedRowVersion(price, rowVersion);
                await change(price);
                return await SaveAsync(price, ct);
            },
            ct
        );

    private async Task<Result<PresentationPriceDto>> WithLockedItemAsync(
        Guid itemId,
        Func<Item, Task<Result<PresentationPriceDto>>> operation,
        CancellationToken ct
    )
    {
        var result = Result<PresentationPriceDto>.NotFound("Ítem no encontrado.");
        await unitOfWork.ExecuteInCurrentOrNewTransactionAsync(
            async token =>
            {
                if (!await items.LockForUpdateAsync(itemId, context.TenantId, token))
                    return;
                var item = await items.GetByIdForSalesPricingAsync(itemId, context.TenantId, token);
                if (item is not null)
                    result = await operation(item);
            },
            ct
        );
        return result;
    }

    /// <summary>Un precio de lista exige además el permiso de Pricing de la operación; el general, no.</summary>
    private async Task<Result<PresentationPriceDto>?> PermissionErrorAsync(
        Guid? priceListId,
        string permission,
        CancellationToken ct
    ) =>
        priceListId is null
        || await authorizer.IsAuthorizedAsync(
            permission,
            context.UserId,
            context.Role ?? string.Empty,
            ct
        )
            ? null
            : Result<PresentationPriceDto>.Forbidden(
                "No tiene permiso para administrar precios de listas."
            );

    private async Task<Result<PresentationPriceDto>?> TargetErrorAsync(
        Item item,
        Guid packagingLevelId,
        Guid? priceListId,
        CancellationToken ct
    )
    {
        var level = item.PackagingLevels.FirstOrDefault(l => l.Id == packagingLevelId);
        if (level is not { IsActive: true })
            return Result<PresentationPriceDto>.ValidationFailure(
                "La presentación seleccionada no pertenece al ítem o está inactiva."
            );
        if (level.IsBaseUnit)
            return Result<PresentationPriceDto>.ValidationFailure(
                "La presentación base usa el precio base del ítem y las reglas de sus listas; no admite un precio independiente."
            );
        if (priceListId is not { } listId)
            return null;

        var list = await priceLists.GetByIdAsync(context.TenantId, listId, ct);
        if (list is not { IsActive: true })
            return Result<PresentationPriceDto>.ValidationFailure(
                "La lista de precios no existe o no está activa."
            );
        var assignment = await assignments.FindByKeyAsync(context.TenantId, listId, item.Id, ct);
        return assignment is { IsActive: true }
            ? null
            : Result<PresentationPriceDto>.ValidationFailure(
                "El ítem no está asignado a esta lista de precios (o la asignación está deshabilitada)."
            );
    }

    private async Task<int> PriceDecimalsAsync(CancellationToken ct) =>
        (await precision.GetEffectiveAsync(ct)).SalesUnitPriceDecimals;

    private async Task<Result<PresentationPriceDto>> SaveAsync(
        PresentationPrice price,
        CancellationToken ct
    )
    {
        await prices.SaveChangesAsync(ct);
        return Result<PresentationPriceDto>.Success(
            (
                await PresentationPriceMapping.ToDtosAsync(
                    [price],
                    prices,
                    audits,
                    context.TenantId,
                    ct
                )
            )[0]
        );
    }
}

file static class PresentationPriceMapping
{
    public static async Task<IReadOnlyList<PresentationPriceDto>> ToDtosAsync(
        IReadOnlyList<PresentationPrice> rows,
        IPresentationPriceRepository prices,
        IAuditReader<PresentationPriceAudit> audits,
        Guid tenantId,
        CancellationToken ct
    )
    {
        if (rows.Count == 0)
            return [];
        var lastAudits = await audits.GetLastByEntityIdsAsync(
            tenantId,
            rows.Select(p => p.Id).ToArray(),
            ct
        );
        return rows.Select(p =>
            {
                var last = lastAudits.GetValueOrDefault(p.Id);
                return new PresentationPriceDto(
                    p.Id,
                    p.ItemId,
                    p.PackagingLevelId,
                    p.PriceListId,
                    p.Price,
                    p.IsActive,
                    prices.GetRowVersion(p),
                    p.CreatedAt,
                    last?.OccurredAtUtc ?? p.UpdatedAt ?? p.CreatedAt,
                    last?.UserName
                );
            })
            .ToList();
    }
}
