using ERP.Application.Audit;
using ERP.Domain.Audit;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Events;
using MediatR;

namespace ERP.Application.Modules.Pricing.EventHandlers;

/// <summary>
/// Traduce los domain events de <see cref="PresentationPrice"/> a <see cref="PresentationPriceAudit"/>.
/// Mismo patrón que <c>PricingRuleAuditHandler</c> — único lugar que conoce ambos lados.
/// </summary>
public sealed class PresentationPriceAuditHandler
    : INotificationHandler<PresentationPriceCreatedEvent>,
        INotificationHandler<PresentationPriceUpdatedEvent>,
        INotificationHandler<PresentationPriceDisabledEvent>,
        INotificationHandler<PresentationPriceEnabledEvent>
{
    private readonly IAuditService _audit;
    private readonly IAuditContext _context;

    public PresentationPriceAuditHandler(IAuditService audit, IAuditContext context)
    {
        _audit = audit;
        _context = context;
    }

    public Task Handle(PresentationPriceCreatedEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(PresentationPriceUpdatedEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(PresentationPriceDisabledEvent e, CancellationToken ct) => RecordAsync(e, ct);

    public Task Handle(PresentationPriceEnabledEvent e, CancellationToken ct) => RecordAsync(e, ct);

    private Task RecordAsync(PresentationPriceEvent e, CancellationToken ct) =>
        _audit.RecordAsync(
            PresentationPriceAudit.Create(
                _context.Actor,
                e.CompanyId,
                e.PresentationPriceId,
                e.ItemId,
                e.PackagingLevelId,
                e.PriceListId,
                ((IAuditEvent)e).Action,
                e.OldPrice,
                e.NewPrice
            ),
            ct
        );
}
