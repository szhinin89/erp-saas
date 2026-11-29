using ERP.Application.Common;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

/// <param name="Id">Pedido en borrador de la sucursal activa.</param>
/// <param name="RowVersion">Versión leída; si ya no es la vigente se responde conflicto.</param>
/// <param name="Reason">Motivo obligatorio.</param>
public sealed record CancelSalesOrderCommand(Guid Id, uint RowVersion, string Reason)
    : IRequest<Result<SalesOrderDto>>,
        IBranchScopedRequest;

public sealed class CancelSalesOrderValidator : AbstractValidator<CancelSalesOrderCommand>
{
    public CancelSalesOrderValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        // El motivo vacío se responde con su código propio desde el handler.
        RuleFor(x => x.Reason).MaximumLength(SalesOrder.ReasonMaxLen);
    }
}

/// <summary>Cancela un borrador: el documento y su historial se conservan, sin eliminación.</summary>
public sealed class CancelSalesOrderHandler(
    ISalesOrderRepository orders,
    ISalesOrderInvoiceLinkRepository links,
    ICurrentTenant tenant,
    ICurrentBranch branch,
    ICurrentUser user
) : IRequestHandler<CancelSalesOrderCommand, Result<SalesOrderDto>>
{
    public async Task<Result<SalesOrderDto>> Handle(
        CancelSalesOrderCommand cmd,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(cmd.Reason))
            return Result<SalesOrderDto>.ValidationFailure(
                "El motivo de la cancelación es obligatorio.",
                ApiResponseCodes.SalesOrders.ReasonRequired
            );

        var order = await orders.GetByIdAsync(tenant.TenantId, branch.BranchId, cmd.Id, ct);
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

        var invoices = await links.GetByOrdersAsync(tenant.TenantId, [order.Id], ct);
        var billing = SalesOrderBillingDto.From(order.Status, invoices);
        if (!billing.CanCancel)
            return billing.State == SalesOrderBillingDto.Draft
                ? Result<SalesOrderDto>.ValidationFailure(
                    SalesOrderMessages.HasActiveInvoice,
                    ApiResponseCodes.SalesOrders.HasActiveInvoice
                )
                : Result<SalesOrderDto>.ValidationFailure(
                    SalesOrderMessages.HasInvoiceHistory,
                    ApiResponseCodes.SalesOrders.HasInvoiceHistory
                );

        order.Cancel(cmd.Reason, user.UserId);
        await orders.SaveChangesAsync(ct);
        return Result<SalesOrderDto>.Success(SalesOrderMapper.ToDto(order, links: invoices));
    }
}
