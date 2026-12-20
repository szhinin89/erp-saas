using ERP.Domain.Audit;
using ERP.Domain.Common;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Auditoría de dominio (ADR-022) de la Orden de Pedido: alta, edición y cancelación del borrador,
/// y creación o liberación de su factura, con los valores comerciales anteriores y nuevos. Append-only — nunca se edita ni se borra.
/// </summary>
public sealed class SalesOrderAudit : AuditRecordBase, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public string OrderNumber { get; private set; } = null!;
    public decimal TotalAmount { get; private set; }

    /// <summary>JSON de la fotografía comercial anterior; null en el alta.</summary>
    public string? PreviousSnapshot { get; private set; }

    /// <summary>JSON de la fotografía comercial resultante.</summary>
    public string NewSnapshot { get; private set; } = null!;

    private SalesOrderAudit() { }

    public static SalesOrderAudit Create(
        AuditActor actor,
        Guid companyId,
        Guid branchId,
        Guid salesOrderId,
        string orderNumber,
        string action,
        decimal totalAmount,
        string? previousSnapshot,
        string newSnapshot,
        string? reason = null
    )
    {
        if (companyId == Guid.Empty)
            throw new ArgumentException("companyId requerido.", nameof(companyId));

        var audit = new SalesOrderAudit
        {
            CompanyId = companyId,
            BranchId = branchId,
            OrderNumber = orderNumber,
            TotalAmount = totalAmount,
            PreviousSnapshot = previousSnapshot,
            NewSnapshot = newSnapshot,
        };
        audit.SetCommon(actor, salesOrderId, action, reason);
        return audit;
    }
}
