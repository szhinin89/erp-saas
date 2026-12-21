using ERP.Domain.Modules.Finance.Entities;

namespace ERP.Application.Modules.Finance.UseCases.CustomerAdvances;

/// <summary>
/// Fila del listado de anticipos de clientes. <c>AvailableAmount</c> es el saldo financiero;
/// <c>UsableAmount</c>, la parte que puede aplicarse o devolverse hoy
/// (<see cref="CustomerAdvanceUsabilityPolicy"/>).
/// </summary>
public sealed record CustomerAdvanceListItemDto(
    Guid Id,
    Guid CustomerId,
    string? CustomerName,
    Guid BranchId,
    DateOnly AdvanceDate,
    string CurrencyCode,
    decimal OriginalAmount,
    decimal AvailableAmount,
    decimal UsableAmount,
    string Status,
    string Origin,
    Guid? PaymentMethodId,
    Guid? CompanyBankAccountId,
    Guid? CashRegisterId,
    string? ExternalReference,
    Guid? SalesInvoiceId,
    Guid? SalesReturnId,
    string? CreditNoteDocumentNumber
);

/// <summary>Detalle de un anticipo con su historial completo de movimientos.</summary>
public sealed record CustomerAdvanceDto(
    Guid Id,
    Guid CustomerId,
    string? CustomerName,
    Guid BranchId,
    DateOnly AdvanceDate,
    string CurrencyCode,
    decimal OriginalAmount,
    decimal AvailableAmount,
    decimal UsableAmount,
    string Status,
    string Origin,
    Guid? PaymentMethodId,
    Guid? CompanyBankAccountId,
    Guid? CashRegisterId,
    string? ExternalReference,
    Guid? SalesInvoiceId,
    Guid? SalesReturnId,
    string? CreditNoteDocumentNumber,
    string? Note,
    IReadOnlyList<CustomerAdvanceMovementDto> Movements,
    IReadOnlyList<CustomerAdvanceRefundTransactionDto> RefundTransactions
);

/// <summary>Devolución de un anticipo o su reversa, con el destino realmente usado.</summary>
public sealed record CustomerAdvanceRefundTransactionDto(
    Guid Id,
    Guid MovementId,
    string TransactionType,
    Guid? OriginalTransactionId,
    Guid PaymentMethodId,
    Guid? CompanyBankAccountId,
    Guid? CashRegisterId,
    decimal Amount,
    DateOnly EffectiveDate,
    string Reference,
    string Reason,
    Guid? CashSessionId,
    Guid? CashMovementId,
    Guid CreatedByUserId,
    DateTime CreatedAtUtc,
    bool IsReversed
);

/// <summary>Movimiento del libro único del anticipo, en orden cronológico.</summary>
public sealed record CustomerAdvanceMovementDto(
    Guid Id,
    string MovementType,
    decimal Amount,
    int LineNumber,
    /// <summary>Operación a la que pertenece el movimiento; identifica una aplicación a revertir.</summary>
    Guid OperationId,
    Guid BranchId,
    DateOnly EffectiveDate,
    DateOnly? EvidenceDate,
    string? Reason,
    string? Reference,
    Guid? ReceivableId,
    Guid? InstallmentId,
    Guid? ReversalOfMovementId,
    Guid? CashSessionId,
    Guid? CashMovementId,
    Guid CreatedByUserId,
    DateTime CreatedAtUtc,
    /// <summary>Factura de una aplicación directa (InvoiceApplication) y de su reverso.</summary>
    Guid? SalesInvoiceId = null
);

/// <summary>Aplicación de anticipo recibida por una CxC, vigente o ya revertida.</summary>
public sealed record CustomerAdvanceReceivableApplicationDto(
    Guid CustomerAdvanceId,
    Guid OperationId,
    Guid MovementId,
    Guid? InstallmentId,
    decimal Amount,
    DateOnly EffectiveDate,
    Guid BranchId,
    Guid CreatedByUserId,
    DateTime CreatedAtUtc,
    bool IsReversed,
    Guid? ReversalMovementId,
    DateOnly? ReversalDate
);

/// <summary>
/// Saldo de un cliente en la empresa activa, sin distinguir sucursal: financiero
/// (<c>AvailableAmount</c>) y utilizable (<c>UsableAmount</c>, el que admite consumo).
/// </summary>
public sealed record CustomerAdvanceBalanceDto(
    Guid CustomerId,
    string CurrencyCode,
    decimal AvailableAmount,
    decimal UsableAmount
);

/// <summary>Página del listado de anticipos.</summary>
public sealed record CustomerAdvanceListResultDto(
    IReadOnlyList<CustomerAdvanceListItemDto> Items,
    int Total,
    int Page,
    int PageSize
);

internal static class CustomerAdvanceMap
{
    public static CustomerAdvanceListItemDto ToListItem(
        CustomerAdvance a,
        string? customerName,
        decimal usableAmount
    ) =>
        new(
            a.Id,
            a.CustomerId,
            customerName,
            a.BranchId,
            a.AdvanceDate,
            a.CurrencyCode,
            a.OriginalAmount,
            a.AvailableAmount,
            usableAmount,
            a.Status.ToString(),
            a.Origin.ToString(),
            a.PaymentMethodId,
            a.CompanyBankAccountId,
            a.CashRegisterId,
            a.ExternalReference,
            a.SalesInvoiceId,
            a.SalesReturnId,
            a.CreditNoteDocumentNumber
        );

    public static CustomerAdvanceDto ToDto(
        CustomerAdvance a,
        string? customerName,
        IReadOnlyList<CustomerAdvanceRefundTransaction> refunds,
        decimal usableAmount
    ) =>
        new(
            a.Id,
            a.CustomerId,
            customerName,
            a.BranchId,
            a.AdvanceDate,
            a.CurrencyCode,
            a.OriginalAmount,
            a.AvailableAmount,
            usableAmount,
            a.Status.ToString(),
            a.Origin.ToString(),
            a.PaymentMethodId,
            a.CompanyBankAccountId,
            a.CashRegisterId,
            a.ExternalReference,
            a.SalesInvoiceId,
            a.SalesReturnId,
            a.CreditNoteDocumentNumber,
            a.Note,
            a.Movements.OrderBy(m => m.CreatedAtUtc)
                .ThenBy(m => m.LineNumber)
                .Select(ToDto)
                .ToList(),
            refunds
                .OrderBy(t => t.CreatedAtUtc)
                .Select(t => ToDto(t, refunds.Any(other => other.OriginalTransactionId == t.Id)))
                .ToList()
        );

    public static CustomerAdvanceReceivableApplicationDto ToApplication(
        CustomerAdvanceMovement application,
        CustomerAdvanceMovement? reversal
    ) =>
        new(
            application.CustomerAdvanceId,
            application.ClientRequestId,
            application.Id,
            application.InstallmentId,
            application.Amount,
            application.EffectiveDate,
            application.BranchId,
            application.CreatedByUserId,
            application.CreatedAtUtc,
            reversal is not null,
            reversal?.Id,
            reversal?.EffectiveDate
        );

    private static CustomerAdvanceRefundTransactionDto ToDto(
        CustomerAdvanceRefundTransaction t,
        bool isReversed
    ) =>
        new(
            t.Id,
            t.CustomerAdvanceMovementId,
            t.TransactionType.ToString(),
            t.OriginalTransactionId,
            t.PaymentMethodId,
            t.CompanyBankAccountId,
            t.CashRegisterId,
            t.Amount,
            t.EffectiveDate,
            t.Reference,
            t.Reason,
            t.CashSessionId,
            t.CashMovementId,
            t.CreatedByUserId,
            t.CreatedAtUtc,
            isReversed
        );

    private static CustomerAdvanceMovementDto ToDto(CustomerAdvanceMovement m) =>
        new(
            m.Id,
            m.MovementType.ToString(),
            m.Amount,
            m.LineNumber,
            m.ClientRequestId,
            m.BranchId,
            m.EffectiveDate,
            m.EvidenceDate,
            m.Reason,
            m.Reference,
            m.ReceivableId,
            m.InstallmentId,
            m.ReversalOfMovementId,
            m.CashSessionId,
            m.CashMovementId,
            m.CreatedByUserId,
            m.CreatedAtUtc,
            m.SalesInvoiceId
        );
}
