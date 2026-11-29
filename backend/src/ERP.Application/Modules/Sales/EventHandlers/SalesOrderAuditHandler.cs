using ERP.Application.Audit;
using ERP.Application.Common.Idempotency;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Events;
using MediatR;

namespace ERP.Application.Modules.Sales.EventHandlers;

/// <summary>
/// Traduce los domain events de <see cref="SalesOrder"/> a <see cref="SalesOrderAudit"/>. Único
/// lugar que conoce ambos lados. Solo audita: el pedido en borrador no genera otros efectos.
/// </summary>
public sealed class SalesOrderAuditHandler(IAuditService audit, IAuditContext context)
    : INotificationHandler<SalesOrderDraftCreatedEvent>,
        INotificationHandler<SalesOrderDraftUpdatedEvent>,
        INotificationHandler<SalesOrderCancelledEvent>,
        INotificationHandler<SalesOrderInvoiceLinkedEvent>,
        INotificationHandler<SalesOrderInvoiceReleasedEvent>
{
    public Task Handle(SalesOrderDraftCreatedEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(SalesOrderDraftUpdatedEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(SalesOrderCancelledEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(SalesOrderInvoiceLinkedEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(SalesOrderInvoiceReleasedEvent e, CancellationToken ct) =>
        RecordAsync(e, ct);

    private Task RecordAsync(SalesOrderAuditEvent e, CancellationToken ct) =>
        audit.RecordAsync(
            SalesOrderAudit.Create(
                context.Actor,
                e.CompanyId,
                e.BranchId,
                e.SalesOrderId,
                e.OrderNumber,
                e.Action,
                e.Current.TotalAmount,
                e.Previous is null ? null : CanonicalRequestFingerprint.Serialize(e.Previous),
                CanonicalRequestFingerprint.Serialize(e.Current),
                e.Reason
            ),
            ct
        );
}
