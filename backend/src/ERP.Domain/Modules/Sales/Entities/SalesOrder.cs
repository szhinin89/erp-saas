using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.ValueObjects;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>Datos de cabecera ya validados por Application.</summary>
public sealed record SalesOrderHeader(
    DateOnly OrderDate,
    Guid CustomerId,
    string CustomerName,
    string CustomerTaxId,
    PaymentTermSnapshot PaymentTerm,
    string? Notes
);

/// <summary>
/// Orden de Pedido de venta (ADR-049, PEDIDOS-VENTA-V1). Propietaria de la edición comercial. En
/// borrador no reserva existencias ni produce Kardex, Caja, factura, cuenta por cobrar, asiento ni
/// comprobante SRI. Nunca se elimina: se cancela y conserva su historial.
/// </summary>
public sealed class SalesOrder : AuditableEntity, ITenantScopedEntity, ICompanyOperationalEntity
{
    public const int OrderNumberMaxLen = 20;
    public const int CustomerNameMaxLen = 300;
    public const int CustomerTaxIdMaxLen = 30;
    public const int NotesMaxLen = 1000;
    public const int ReasonMaxLen = 500;

    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }

    /// <summary>Correlativo interno por empresa (<c>PED-00000001</c>); inmutable, nunca SRI.</summary>
    public string OrderNumber { get; private set; } = null!;
    public DateOnly OrderDate { get; private set; }
    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; } = null!;
    public string CustomerTaxId { get; private set; } = null!;

    public Guid PaymentTermId { get; private set; }
    public string PaymentTermName { get; private set; } = null!;
    public int PaymentTermInstallments { get; private set; }
    public int PaymentTermDaysBetween { get; private set; }

    public string? Notes { get; private set; }
    public SalesOrderStatus Status { get; private set; } = SalesOrderStatus.Draft;

    public string? CancelledReason { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }

    /// <summary>Intención de creación (ADR-049, TP-10): única por tenant.</summary>
    public Guid ClientRequestId { get; private set; }
    public string RequestPayloadHash { get; private set; } = null!;

    /// <summary>Concurrencia optimista (<c>xmin</c> de PostgreSQL).</summary>
    public uint RowVersion { get; private set; }

    private readonly List<SalesOrderLine> _lines = new();
    public IReadOnlyList<SalesOrderLine> Lines => _lines.OrderBy(l => l.SortOrder).ToList();

    /// <summary>Total con impuestos (referencial): total declarado de la proyección de sus líneas.</summary>
    public decimal TotalAmount => Totals.TotalAmount;

    /// <summary>Desglose declarado de las líneas exactas registradas (ADR-053 §20).</summary>
    public SalesOrderTotals Totals => SalesOrderTotals.From(Lines.Select(l => l.Amounts));

    private SalesOrder() { }

    public static SalesOrder CreateDraft(
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        string orderNumber,
        SalesOrderHeader header,
        IReadOnlyList<SalesOrderLineData> lines,
        ClientRequestKey request,
        Guid userId
    )
    {
        if (tenantId == Guid.Empty || companyId == Guid.Empty || branchId == Guid.Empty)
            throw new DomainRuleViolationException(
                "El pedido requiere empresa y sucursal operativas."
            );
        if (string.IsNullOrWhiteSpace(orderNumber))
            throw new DomainRuleViolationException("El número de pedido es obligatorio.");

        var order = new SalesOrder
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            BranchId = branchId,
            OrderNumber = orderNumber.Trim(),
            ClientRequestId = request.Id,
            RequestPayloadHash = request.PayloadHash,
        };
        order.ApplyHeader(header);
        order.ReplaceLines(lines);
        order.SetCreated(userId);
        order.RaiseDomainEvent(
            new SalesOrderDraftCreatedEvent(
                order.Id,
                tenantId,
                companyId,
                branchId,
                order.OrderNumber,
                userId,
                order.Snapshot()
            )
        );
        return order;
    }

    public void UpdateDraft(
        SalesOrderHeader header,
        IReadOnlyList<SalesOrderLineData> lines,
        Guid userId
    )
    {
        EnsureDraft();
        var previous = Snapshot();
        ApplyHeader(header);
        ReplaceLines(lines);
        SetUpdated(userId);
        RaiseDomainEvent(
            new SalesOrderDraftUpdatedEvent(
                Id,
                TenantId,
                CompanyId,
                BranchId,
                OrderNumber,
                userId,
                previous,
                Snapshot()
            )
        );
    }

    public void Cancel(string reason, Guid userId)
    {
        EnsureDraft();
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolationException(
                "El motivo de la cancelación es obligatorio."
            );

        var previous = Snapshot();
        Status = SalesOrderStatus.Cancelled;
        CancelledReason = reason.Trim();
        CancelledAt = DateTime.UtcNow;
        CancelledBy = userId;
        SetUpdated(userId);
        RaiseDomainEvent(
            new SalesOrderCancelledEvent(
                Id,
                TenantId,
                CompanyId,
                BranchId,
                OrderNumber,
                userId,
                previous,
                Snapshot(),
                CancelledReason
            )
        );
    }

    /// <summary>
    /// Registra en el historial que se creó una factura desde el pedido. No cambia sus valores ni
    /// su estado; la modificación del documento invalida ediciones concurrentes.
    /// </summary>
    public void RecordInvoiceLinked(string invoiceNumber, Guid userId)
    {
        EnsureDraft();
        SetUpdated(userId);
        var current = Snapshot();
        RaiseDomainEvent(
            new SalesOrderInvoiceLinkedEvent(
                Id,
                TenantId,
                CompanyId,
                BranchId,
                OrderNumber,
                userId,
                current,
                $"Factura {invoiceNumber}"
            )
        );
    }

    /// <summary>Registra en el historial la liberación manual de un borrador de factura.</summary>
    public void RecordInvoiceReleased(string invoiceNumber, string reason, Guid userId)
    {
        EnsureDraft();
        SetUpdated(userId);
        var current = Snapshot();
        RaiseDomainEvent(
            new SalesOrderInvoiceReleasedEvent(
                Id,
                TenantId,
                CompanyId,
                BranchId,
                OrderNumber,
                userId,
                current,
                $"Factura {invoiceNumber}: {reason.Trim()}"
            )
        );
    }

    private void ApplyHeader(SalesOrderHeader header)
    {
        if (header.CustomerId == Guid.Empty || string.IsNullOrWhiteSpace(header.CustomerName))
            throw new DomainRuleViolationException("El cliente es obligatorio.");
        if (header.OrderDate == default)
            throw new DomainRuleViolationException("La fecha del pedido es obligatoria.");

        OrderDate = header.OrderDate;
        CustomerId = header.CustomerId;
        CustomerName = header.CustomerName.Trim();
        CustomerTaxId = header.CustomerTaxId.Trim();
        PaymentTermId = header.PaymentTerm.Id;
        PaymentTermName = header.PaymentTerm.Name;
        PaymentTermInstallments = header.PaymentTerm.Installments;
        PaymentTermDaysBetween = header.PaymentTerm.DaysBetween;
        Notes = string.IsNullOrWhiteSpace(header.Notes) ? null : header.Notes.Trim();
    }

    /// <summary>
    /// Sincroniza las líneas conservando la identidad de las existentes: actualiza por Id, agrega
    /// las nuevas y quita las que ya no vienen (solo posible en borrador).
    /// </summary>
    private void ReplaceLines(IReadOnlyList<SalesOrderLineData> lines)
    {
        if (lines.Count == 0)
            throw new DomainRuleViolationException("El pedido requiere al menos una línea.");

        var keptIds = lines.Where(l => l.Id.HasValue).Select(l => l.Id!.Value).ToList();
        if (keptIds.Count != keptIds.Distinct().Count())
            throw new DomainRuleViolationException("Una línea del pedido está repetida.");
        if (keptIds.Any(id => _lines.All(l => l.Id != id)))
            throw new DomainRuleViolationException("Una línea indicada no pertenece al pedido.");

        _lines.RemoveAll(l => !keptIds.Contains(l.Id));
        for (var index = 0; index < lines.Count; index++)
        {
            var data = lines[index];
            if (data.Id is { } id)
                _lines.Single(l => l.Id == id).Apply(index + 1, data);
            else
                _lines.Add(SalesOrderLine.Create(this, index + 1, data));
        }
    }

    private void EnsureDraft()
    {
        if (Status != SalesOrderStatus.Draft)
            throw new DomainRuleViolationException(
                "Solo un pedido en borrador puede modificarse o cancelarse."
            );
    }

    private SalesOrderSnapshot Snapshot()
    {
        var totals = Totals;
        return new(
            Status.ToString(),
            OrderDate,
            CustomerId,
            CustomerName,
            PaymentTermId,
            PaymentTermName,
            Notes,
            totals.TotalAmount,
            totals.Subtotal,
            totals.TotalDiscount,
            totals.Taxes,
            Lines
                .Select(l => new SalesOrderLineSnapshot(
                    l.Id,
                    l.ItemId,
                    l.Description,
                    l.WarehouseId,
                    l.UomCode,
                    l.Quantity,
                    l.UnitPrice,
                    l.DiscountPct,
                    l.TaxableBase,
                    l.TaxInclusiveTotal,
                    l.Notes
                ))
                .ToList()
        );
    }
}
