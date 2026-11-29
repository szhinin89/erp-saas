using ERP.Domain.Audit;
using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;

namespace ERP.Domain.Modules.Sales.Events;

/// <summary>Fotografía comercial del pedido para la auditoría (valores anteriores y nuevos).</summary>
public sealed record SalesOrderSnapshot(
    string Status,
    DateOnly OrderDate,
    Guid CustomerId,
    string CustomerName,
    Guid PaymentTermId,
    string PaymentTermName,
    string? Notes,
    decimal TotalAmount,
    decimal Subtotal,
    decimal TotalDiscount,
    IReadOnlyList<SalesOrderTaxSummary> Taxes,
    IReadOnlyList<SalesOrderLineSnapshot> Lines
);

public sealed record SalesOrderLineSnapshot(
    Guid LineId,
    Guid ItemId,
    string Description,
    Guid? WarehouseId,
    string UomCode,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal TaxableBase,
    decimal TaxInclusiveTotal,
    string? Notes
);

/// <summary>Base de los eventos auditables de la Orden de Pedido. No generan efectos operativos.</summary>
public abstract class SalesOrderAuditEvent : BaseDomainEvent, IAuditEvent
{
    public Guid SalesOrderId { get; }
    public Guid CompanyId { get; }
    public Guid BranchId { get; }
    public string OrderNumber { get; }
    public Guid UserId { get; }
    public SalesOrderSnapshot? Previous { get; }
    public SalesOrderSnapshot Current { get; }
    public string? Reason { get; }

    public abstract string Action { get; }

    protected SalesOrderAuditEvent(
        Guid salesOrderId,
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        string orderNumber,
        Guid userId,
        SalesOrderSnapshot? previous,
        SalesOrderSnapshot current,
        string? reason
    )
    {
        SalesOrderId = salesOrderId;
        TenantId = tenantId;
        CompanyId = companyId;
        BranchId = branchId;
        OrderNumber = orderNumber;
        UserId = userId;
        Previous = previous;
        Current = current;
        Reason = reason;
    }

    Guid IAuditEvent.EntityId => SalesOrderId;
}

public sealed class SalesOrderDraftCreatedEvent(
    Guid salesOrderId,
    Guid tenantId,
    Guid companyId,
    Guid branchId,
    string orderNumber,
    Guid userId,
    SalesOrderSnapshot current
)
    : SalesOrderAuditEvent(
        salesOrderId,
        tenantId,
        companyId,
        branchId,
        orderNumber,
        userId,
        null,
        current,
        null
    )
{
    public override string Action => "Created";
}

public sealed class SalesOrderDraftUpdatedEvent(
    Guid salesOrderId,
    Guid tenantId,
    Guid companyId,
    Guid branchId,
    string orderNumber,
    Guid userId,
    SalesOrderSnapshot previous,
    SalesOrderSnapshot current
)
    : SalesOrderAuditEvent(
        salesOrderId,
        tenantId,
        companyId,
        branchId,
        orderNumber,
        userId,
        previous,
        current,
        null
    )
{
    public override string Action => "Updated";
}

public sealed class SalesOrderCancelledEvent(
    Guid salesOrderId,
    Guid tenantId,
    Guid companyId,
    Guid branchId,
    string orderNumber,
    Guid userId,
    SalesOrderSnapshot previous,
    SalesOrderSnapshot current,
    string reason
)
    : SalesOrderAuditEvent(
        salesOrderId,
        tenantId,
        companyId,
        branchId,
        orderNumber,
        userId,
        previous,
        current,
        reason
    )
{
    public override string Action => "Cancelled";
}

public sealed class SalesOrderInvoiceLinkedEvent(
    Guid salesOrderId,
    Guid tenantId,
    Guid companyId,
    Guid branchId,
    string orderNumber,
    Guid userId,
    SalesOrderSnapshot current,
    string reference
)
    : SalesOrderAuditEvent(
        salesOrderId,
        tenantId,
        companyId,
        branchId,
        orderNumber,
        userId,
        current,
        current,
        reference
    )
{
    public override string Action => "InvoiceLinked";
}

public sealed class SalesOrderInvoiceReleasedEvent(
    Guid salesOrderId,
    Guid tenantId,
    Guid companyId,
    Guid branchId,
    string orderNumber,
    Guid userId,
    SalesOrderSnapshot current,
    string reason
)
    : SalesOrderAuditEvent(
        salesOrderId,
        tenantId,
        companyId,
        branchId,
        orderNumber,
        userId,
        current,
        current,
        reason
    )
{
    public override string Action => "InvoiceReleased";
}
