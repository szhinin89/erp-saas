using ERP.Application.Common;
using ERP.Application.Common.Idempotency;
using ERP.Application.Common.Persistence;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// PEDIDOS-VENTA-V1 F1 (ADR-049) — alta y edición del pedido en borrador. Tenant, empresa, sucursal
// y actor salen del contexto. Sin reservas, Kardex, factura, cuenta por cobrar ni contabilidad.

/// <param name="OrderDate">Fecha de negocio del pedido.</param>
/// <param name="CustomerId">Cliente activo del tenant.</param>
/// <param name="Lines">Productos y servicios.</param>
/// <param name="PaymentTermId">Condición de pago; si se omite se usa la predeterminada del cliente.</param>
/// <param name="Notes">Observaciones.</param>
/// <param name="ClientRequestId">Intención del cliente, estable en reintentos; obligatoria.</param>
public sealed record CreateSalesOrderCommand(
    DateOnly OrderDate,
    Guid CustomerId,
    IReadOnlyList<SalesOrderLineInput> Lines,
    Guid? PaymentTermId = null,
    string? Notes = null,
    Guid ClientRequestId = default
) : IRequest<Result<SalesOrderDto>>, IBranchScopedRequest;

/// <param name="Id">Pedido en borrador de la sucursal activa.</param>
/// <param name="RowVersion">Versión leída; si ya no es la vigente se responde conflicto.</param>
/// <param name="OrderDate">Fecha de negocio del pedido.</param>
/// <param name="CustomerId">Cliente activo del tenant.</param>
/// <param name="Lines">Contenido completo; las líneas existentes conservan su id.</param>
/// <param name="PaymentTermId">Condición de pago; si se omite se usa la del cliente.</param>
/// <param name="Notes">Observaciones.</param>
public sealed record UpdateSalesOrderCommand(
    Guid Id,
    uint RowVersion,
    DateOnly OrderDate,
    Guid CustomerId,
    IReadOnlyList<SalesOrderLineInput> Lines,
    Guid? PaymentTermId = null,
    string? Notes = null
) : IRequest<Result<SalesOrderDto>>, IBranchScopedRequest;

/// <summary>
/// Representación canónica V1 de la intención de alta: solo datos del usuario. Cambiar su forma = V2.
/// </summary>
internal sealed record SalesOrderCreationIntentV1(
    string Operation,
    DateOnly OrderDate,
    Guid CustomerId,
    Guid? PaymentTermId,
    string? Notes,
    IReadOnlyList<SalesOrderLineInput> Lines
)
{
    public static string ComputeHash(CreateSalesOrderCommand cmd) =>
        CanonicalRequestFingerprint.Compute(
            new SalesOrderCreationIntentV1(
                "SalesOrder.Create",
                cmd.OrderDate,
                cmd.CustomerId,
                cmd.PaymentTermId,
                CanonicalRequestFingerprint.NormalizeText(cmd.Notes),
                cmd.Lines.Select(l => l with
                    {
                        Description = CanonicalRequestFingerprint.NormalizeText(l.Description),
                        Notes = CanonicalRequestFingerprint.NormalizeText(l.Notes),
                    })
                    .ToList()
            )
        );
}

internal sealed class SalesOrderLineInputValidator : AbstractValidator<SalesOrderLineInput>
{
    public SalesOrderLineInputValidator()
    {
        RuleFor(l => l.ItemId).NotEmpty().WithMessage("Seleccione un producto o servicio.");
        RuleFor(l => l.Quantity)
            .GreaterThan(0)
            .WithMessage("La cantidad debe ser mayor a cero.");
        RuleFor(l => l.UnitPrice)
            .GreaterThanOrEqualTo(0)
            .WithMessage("El precio no puede ser negativo.");
        RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
        RuleFor(l => l.Description).MaximumLength(SalesOrderLine.DescriptionMaxLen);
        RuleFor(l => l.Notes).MaximumLength(SalesOrderLine.NotesMaxLen);
    }
}

public sealed class CreateSalesOrderValidator : AbstractValidator<CreateSalesOrderCommand>
{
    public CreateSalesOrderValidator()
    {
        RuleFor(x => x.ClientRequestId)
            .NotEmpty()
            .WithMessage("El identificador de idempotencia es obligatorio.");
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("El cliente es obligatorio.");
        RuleFor(x => x.OrderDate).NotEmpty().WithMessage("La fecha del pedido es obligatoria.");
        RuleFor(x => x.Notes).MaximumLength(SalesOrder.NotesMaxLen);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines).SetValidator(new SalesOrderLineInputValidator());
    }
}

public sealed class UpdateSalesOrderValidator : AbstractValidator<UpdateSalesOrderCommand>
{
    public UpdateSalesOrderValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("El cliente es obligatorio.");
        RuleFor(x => x.OrderDate).NotEmpty().WithMessage("La fecha del pedido es obligatoria.");
        RuleFor(x => x.Notes).MaximumLength(SalesOrder.NotesMaxLen);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines).SetValidator(new SalesOrderLineInputValidator());
    }
}

internal static class SalesOrderMessages
{
    public const string NotFound = "Pedido no encontrado.";
    public const string NotDraft = "Solo un pedido en borrador puede modificarse o cancelarse.";
    public const string NotBillable = "Solo un pedido en borrador puede facturarse.";
    public const string HasActiveInvoice =
        "El pedido tiene una factura asociada. Libere el borrador o anule la factura antes de modificarlo.";
    public const string HasInvoiceHistory =
        "El pedido tiene una factura autorizada en su historial y no puede cancelarse.";
    public const string StaleVersion =
        "El pedido fue modificado por otro usuario. Vuelva a cargarlo e inténtelo de nuevo.";
    public const string ClientRequestConflict =
        "Ya existe una operación con este identificador pero con datos distintos.";
}

/// <remarks>
/// Una intención produce como máximo un pedido: replay por tenant + clave (misma huella → el pedido
/// original; distinta, u otra empresa o sucursal → 409) y, como barrera definitiva, el índice único.
/// La numeración se captura dentro de la misma transacción, justo antes de persistir: un intento
/// rechazado o revertido no consume número.
/// </remarks>
public sealed class CreateSalesOrderHandler
    : IRequestHandler<CreateSalesOrderCommand, Result<SalesOrderDto>>
{
    private const string ClientRequestIndex = "uq_sales_orders_tenant_client_request";

    private readonly ISalesOrderRepository _orders;
    private readonly ISalesOrderSequenceRepository _sequences;
    private readonly SalesOrderLineBuilder _builder;
    private readonly IUnitOfWork _uow;
    private readonly IDatabaseExceptionTranslator _databaseErrors;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;

    public CreateSalesOrderHandler(
        ISalesOrderRepository orders,
        ISalesOrderSequenceRepository sequences,
        IBusinessPartnerRepository partners,
        IBusinessPartnerRoleRepository roles,
        IPaymentTermDefaultResolver paymentTerms,
        IItemRepository items,
        IWarehouseRepository warehouses,
        IPricingResolver pricing,
        ISriTaxResolver taxes,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        ICompanySpecialTaxResponsibilityRepository companyTaxes,
        IUnitOfWork uow,
        IDatabaseExceptionTranslator databaseErrors,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u
    )
    {
        _orders = orders;
        _sequences = sequences;
        _builder = new(partners, roles, paymentTerms, items, warehouses, pricing, taxes,
            preferences, precision, companyTaxes, t, c, b);
        _uow = uow;
        _databaseErrors = databaseErrors;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
    }

    public async Task<Result<SalesOrderDto>> Handle(
        CreateSalesOrderCommand cmd,
        CancellationToken ct
    )
    {
        var key = new ClientRequestKey(
            cmd.ClientRequestId,
            SalesOrderCreationIntentV1.ComputeHash(cmd)
        );
        if (await ReplayAsync(key, ct) is { } replay)
            return replay;

        await _uow.BeginTransactionAsync(ct);
        Result<SalesOrderDto> result;
        try
        {
            result = await CreateAsync(cmd, key, ct);
            if (result.IsSuccess)
                await _uow.CommitAsync(ct);
            else
                await _uow.RollbackAsync(ct);
        }
        catch (Exception ex)
        {
            await _uow.RollbackAsync(ct);
            _uow.ClearChangeTracker();
            if (await ReplayAsync(key, ct) is { } raced)
                return raced;
            if (_databaseErrors.TryGetUniqueViolation(ex, out var violation)
                && violation.ConstraintName == ClientRequestIndex)
                return Result<SalesOrderDto>.Conflict(SalesOrderMessages.ClientRequestConflict);
            throw;
        }
        return result.IsSuccess ? result : await ReplayAsync(key, ct) ?? result;
    }

    private async Task<Result<SalesOrderDto>> CreateAsync(
        CreateSalesOrderCommand cmd,
        ClientRequestKey key,
        CancellationToken ct
    )
    {
        if (cmd.Lines.Any(l => l.Id.HasValue))
            return Result<SalesOrderDto>.ValidationFailure(
                "Un pedido nuevo no admite líneas existentes."
            );

        var content = new SalesOrderContent(
            cmd.OrderDate,
            cmd.CustomerId,
            cmd.PaymentTermId,
            cmd.Notes,
            cmd.Lines
        );
        var built = await _builder.BuildAsync(content, ct);
        if (built.Failure is not null)
            return built.Failure;

        var number = await _sequences.CaptureNextAsync(_t.TenantId, _c.CompanyId, ct);
        var order = SalesOrder.CreateDraft(
            _t.TenantId,
            _c.CompanyId,
            _b.BranchId,
            number,
            built.Header!,
            built.Lines!,
            key,
            _u.UserId
        );
        await _orders.AddAsync(order, ct);
        await _orders.SaveChangesAsync(ct);
        return Result<SalesOrderDto>.Success(SalesOrderMapper.ToDto(order));
    }

    private async Task<Result<SalesOrderDto>?> ReplayAsync(
        ClientRequestKey key,
        CancellationToken ct
    )
    {
        var existing = await _orders.GetByClientRequestIdAsync(_t.TenantId, key.Id, ct);
        if (existing is null)
            return null;
        // Una clave usada en otra empresa o sucursal se rechaza sin exponer ese pedido.
        return existing.CompanyId == _c.CompanyId
            && existing.BranchId == _b.BranchId
            && key.Matches(existing.RequestPayloadHash)
            ? Result<SalesOrderDto>.Success(SalesOrderMapper.ToDto(existing))
            : Result<SalesOrderDto>.Conflict(SalesOrderMessages.ClientRequestConflict);
    }
}

public sealed class UpdateSalesOrderHandler
    : IRequestHandler<UpdateSalesOrderCommand, Result<SalesOrderDto>>
{
    private readonly ISalesOrderRepository _orders;
    private readonly ISalesOrderInvoiceLinkRepository _links;
    private readonly SalesOrderLineBuilder _builder;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;

    public UpdateSalesOrderHandler(
        ISalesOrderRepository orders,
        ISalesOrderInvoiceLinkRepository links,
        IBusinessPartnerRepository partners,
        IBusinessPartnerRoleRepository roles,
        IPaymentTermDefaultResolver paymentTerms,
        IItemRepository items,
        IWarehouseRepository warehouses,
        IPricingResolver pricing,
        ISriTaxResolver taxes,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        ICompanySpecialTaxResponsibilityRepository companyTaxes,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u
    )
    {
        _orders = orders;
        _links = links;
        _builder = new(partners, roles, paymentTerms, items, warehouses, pricing, taxes,
            preferences, precision, companyTaxes, t, c, b);
        _t = t;
        _b = b;
        _u = u;
    }

    public async Task<Result<SalesOrderDto>> Handle(
        UpdateSalesOrderCommand cmd,
        CancellationToken ct
    )
    {
        var order = await _orders.GetByIdAsync(_t.TenantId, _b.BranchId, cmd.Id, ct);
        if (order is null)
            return Result<SalesOrderDto>.NotFound(SalesOrderMessages.NotFound);
        if (order.RowVersion != cmd.RowVersion)
            return Result<SalesOrderDto>.Conflict(
                SalesOrderMessages.StaleVersion,
                ApiResponseCodes.Common.ConcurrencyConflict
            );
        if (order.Status != SalesOrderStatus.Draft)
            return Result<SalesOrderDto>.ValidationFailure(
                SalesOrderMessages.NotDraft,
                ApiResponseCodes.SalesOrders.InvalidState
            );
        // Leído después del pedido: una factura creada en paralelo cambia su versión (409).
        var invoices = await _links.GetByOrdersAsync(_t.TenantId, [order.Id], ct);
        if (!SalesOrderBillingDto.From(order.Status, invoices).CanEdit)
            return Result<SalesOrderDto>.ValidationFailure(
                SalesOrderMessages.HasActiveInvoice,
                ApiResponseCodes.SalesOrders.HasActiveInvoice
            );

        var content = new SalesOrderContent(
            cmd.OrderDate,
            cmd.CustomerId,
            cmd.PaymentTermId,
            cmd.Notes,
            cmd.Lines
        );
        var built = await _builder.BuildAsync(content, ct);
        if (built.Failure is not null)
            return built.Failure;

        order.UpdateDraft(built.Header!, built.Lines!, _u.UserId);
        // El token xmin respalda la comparación anterior: una escritura concurrente falla (409).
        await _orders.SaveChangesAsync(ct);
        return Result<SalesOrderDto>.Success(SalesOrderMapper.ToDto(order, links: invoices));
    }
}
