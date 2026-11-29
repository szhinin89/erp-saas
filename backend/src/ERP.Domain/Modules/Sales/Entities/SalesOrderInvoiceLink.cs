using ERP.Domain.Common;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>Motivo por el que un vínculo pedido–factura dejó de estar vigente.</summary>
public enum SalesOrderInvoiceLinkClosure
{
    /// <summary>Liberado a mano mientras la factura era borrador: ese borrador ya no se autoriza.</summary>
    Released = 1,

    /// <summary>La factura fue anulada oficialmente y el pedido se volvió a cargar.</summary>
    InvoiceCancelled = 2,
}

/// <summary>
/// Trazabilidad entre una Orden de Pedido y la factura creada desde ella (ADR-049 §17). Un pedido
/// tiene a lo sumo un vínculo vigente y una factura pertenece a un solo vínculo. El historial se
/// conserva: un vínculo cerrado es irreversible y nunca se elimina.
/// </summary>
public sealed class SalesOrderInvoiceLink : ITenantScopedEntity, ICompanyOperationalEntity
{
    public const int ReasonMaxLen = 500;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public DateTime LinkedAt { get; private set; }
    public Guid LinkedBy { get; private set; }
    public DateTime? ClosedAt { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public SalesOrderInvoiceLinkClosure? Closure { get; private set; }
    public string? CloseReason { get; private set; }

    public bool IsOpen => ClosedAt is null;
    public bool IsReleased => Closure == SalesOrderInvoiceLinkClosure.Released;

    private SalesOrderInvoiceLink() { }

    public static SalesOrderInvoiceLink Create(SalesOrder order, Guid invoiceId, Guid userId)
    {
        if (invoiceId == Guid.Empty || userId == Guid.Empty)
            throw new DomainRuleViolationException("El vínculo requiere factura y usuario.");

        return new SalesOrderInvoiceLink
        {
            Id = Guid.NewGuid(),
            TenantId = order.TenantId,
            CompanyId = order.CompanyId,
            BranchId = order.BranchId,
            OrderId = order.Id,
            InvoiceId = invoiceId,
            LinkedAt = DateTime.UtcNow,
            LinkedBy = userId,
        };
    }

    /// <summary>Liberación documental manual (DEC-04). El estado de la factura lo valida el caso de uso.</summary>
    public void Release(string reason, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolationException("El motivo de la liberación es obligatorio.");
        Close(SalesOrderInvoiceLinkClosure.Released, reason.Trim(), userId);
    }

    public void CloseAsInvoiceCancelled(Guid userId) =>
        Close(SalesOrderInvoiceLinkClosure.InvoiceCancelled, "Factura anulada", userId);

    private void Close(SalesOrderInvoiceLinkClosure closure, string reason, Guid userId)
    {
        if (!IsOpen)
            throw new DomainRuleViolationException("El vínculo con la factura ya no está vigente.");

        Closure = closure;
        CloseReason = reason.Length > ReasonMaxLen ? reason[..ReasonMaxLen] : reason;
        ClosedAt = DateTime.UtcNow;
        ClosedBy = userId;
    }
}
