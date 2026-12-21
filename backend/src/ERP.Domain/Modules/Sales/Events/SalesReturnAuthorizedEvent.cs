using ERP.Domain.Audit;
using ERP.Domain.Common;

namespace ERP.Domain.Modules.Sales.Events;

/// <summary>
/// Devolución de venta autorizada (P0-01). Implementa <see cref="IAuditEvent"/> — listo para que
/// una fase posterior lo audite (Entity Audit) sin modificar este evento. Los 5 campos de monto
/// replican exactamente el contrato exigido por <c>PostingFact</c> (Accounting), consumidos tal
/// cual por el translator de una fase posterior, nunca recalculados.
/// </summary>
public sealed class SalesReturnAuthorizedEvent : BaseDomainEvent, IAuditEvent
{
    public Guid SalesReturnId { get; }
    public Guid SalesInvoiceId { get; }
    public string ReturnNumber { get; }
    public decimal GrandTotal { get; }
    public Guid UserId { get; }
    public Guid CompanyId { get; }

    /// <summary>
    /// Montos ya resueltos por el dominio de <c>SalesReturn</c> — Accounting los consume tal cual,
    /// nunca los recalcula (mismo criterio que <c>SalesInvoiceAuthorizedEvent</c>).
    /// </summary>
    public decimal Subtotal { get; }
    public decimal TotalVat { get; }
    public decimal TotalIce { get; }
    public decimal TotalDiscount { get; }

    /// <summary>TAX-LINE-SSOT-ICE-IRBPNR-01 Fase 5E — ya resuelto por el dominio de <c>SalesReturn</c> (<c>SalesReturn.TotalIrbpnr</c>), Accounting lo consume tal cual, nunca lo recalcula (mismo criterio que <see cref="TotalVat"/>/<see cref="TotalIce"/>).</summary>
    public decimal TotalIrbpnr { get; }

    /// <summary>
    /// ACCOUNTING-10 — destino del reembolso, ya resuelto por el agregado desde
    /// <c>RefundAllocations</c> (SSOT): Σ asignaciones <c>Cash</c> y Σ <c>ReceivableCredit</c>.
    /// </summary>
    public decimal CashRefunded { get; }
    public decimal ReceivableCredited { get; }

    /// <summary>
    /// ACCOUNTING-10 — caja de la sesión donde se registró el <c>SaleRefund</c>; <c>null</c> sin
    /// reembolso en efectivo. Su cuenta contable la resuelve Accounting en cada intento.
    /// </summary>
    public Guid? RefundCashRegisterId { get; }

    /// <summary>
    /// SALES-RETURN-CUSTOMER-ADVANCE-01 — excedente sobre el saldo de la CxC acreditado como anticipo
    /// del cliente (Σ asignaciones <c>CustomerAdvance</c>). No es dinero: nunca se expresa como
    /// <see cref="CashRefunded"/>. 0 en devoluciones sin excedente e históricas.
    /// </summary>
    public decimal CustomerAdvanceCredited { get; }

    public string Reason { get; }

    Guid IAuditEvent.EntityId => SalesReturnId;
    string IAuditEvent.Action => "Authorized";
    string? IAuditEvent.Reason => Reason;

    public SalesReturnAuthorizedEvent(
        Guid salesReturnId,
        Guid salesInvoiceId,
        string returnNumber,
        decimal grandTotal,
        Guid userId,
        Guid tenantId,
        Guid companyId,
        decimal subtotal,
        decimal totalVat,
        decimal totalIce,
        decimal totalDiscount,
        string reason,
        decimal totalIrbpnr = 0m,
        decimal cashRefunded = 0m,
        decimal receivableCredited = 0m,
        Guid? refundCashRegisterId = null,
        decimal customerAdvanceCredited = 0m
    )
    {
        SalesReturnId = salesReturnId;
        SalesInvoiceId = salesInvoiceId;
        ReturnNumber = returnNumber;
        GrandTotal = grandTotal;
        UserId = userId;
        TenantId = tenantId;
        CompanyId = companyId;
        Subtotal = subtotal;
        TotalVat = totalVat;
        TotalIce = totalIce;
        TotalDiscount = totalDiscount;
        Reason = reason;
        TotalIrbpnr = totalIrbpnr;
        CashRefunded = cashRefunded;
        ReceivableCredited = receivableCredited;
        RefundCashRegisterId = refundCashRegisterId;
        CustomerAdvanceCredited = customerAdvanceCredited;
    }
}
