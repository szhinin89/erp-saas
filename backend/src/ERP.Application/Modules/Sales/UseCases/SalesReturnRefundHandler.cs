using ERP.Application.Common.Idempotency;
using ERP.Domain.Common;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 — liquidación automática de una <see cref="SalesReturn"/> al
/// autorizarla: crédito a la CxC de la factura hasta su saldo pendiente vigente y el excedente como
/// anticipo del cliente (<see cref="CustomerAdvance.CreateFromSalesReturn"/>). Ningún destino mueve
/// caja ni banco. Invocado exclusivamente de forma <b>síncrona</b> desde
/// <c>AuthorizeSalesReturnHandler</c>, dentro de su transacción (nunca hace commit/rollback): una
/// falla revierte toda la autorización. Registrado en DI por convención (nombre termina en
/// "Handler" dentro de un namespace "UseCases").
/// </summary>
public sealed class SalesReturnRefundHandler
{
    private readonly ISalesReceivableRepository _receivableRepo;
    private readonly ICustomerAdvanceRepository _advanceRepo;
    private readonly ICompanyRepository _companyRepo;

    public SalesReturnRefundHandler(
        ISalesReceivableRepository receivableRepo,
        ICustomerAdvanceRepository advanceRepo,
        ICompanyRepository companyRepo
    )
    {
        _receivableRepo = receivableRepo;
        _advanceRepo = advanceRepo;
        _companyRepo = companyRepo;
    }

    /// <summary>
    /// Bloquea la CxC de la factura (dentro de la transacción, tras el advisory lock de la
    /// devolución y el lock de la factura), liquida la devolución con su saldo pendiente vigente
    /// (<see cref="SalesReturn.SettleRefund"/>) y aplica el crédito con
    /// <see cref="SalesReceivable.ApplyReturnCredit"/>. Sin CxC todo el total es anticipo. Devuelve
    /// <c>null</c> en éxito o el mensaje de rechazo.
    /// </summary>
    public async Task<string?> SettleAsync(
        SalesReturn salesReturn,
        Guid tenantId,
        Guid userId,
        CancellationToken ct
    )
    {
        // ZH-COLLECTIONS-RECEIVABLE-CONCURRENCY-01 — el crédito compite por el mismo saldo que un
        // cobro concurrente: la decisión de liquidación se toma solo con la lectura bajo lock.
        var receivable = await _receivableRepo.GetByInvoiceIdForUpdateAsync(
            tenantId,
            salesReturn.SalesInvoiceId,
            ct
        );
        if (receivable is { Status: "cancelled" })
            return "La cuenta por cobrar de la factura está anulada. Revise la factura antes de autorizar la devolución.";

        salesReturn.SettleRefund(receivable?.BalanceDue, userId);

        var receivableCredit = salesReturn.RefundedTo(SalesReturnRefundMethod.ReceivableCredit);
        // Una regla de la CxC (DomainRuleViolationException) sube hasta el handler de autorización,
        // que revierte la transacción; DomainRuleBehavior la traduce (sin traducción paralela aquí).
        if (receivableCredit > 0m)
            receivable!.ApplyReturnCredit(receivableCredit, userId);

        return null;
    }

    /// <summary>
    /// Crea el anticipo del excedente (si es positivo), después de capturar el número de la nota
    /// de crédito y antes del commit. Identidad determinista: la intención es la propia devolución
    /// (<c>ClientRequestId</c> = Id de la devolución), y la base rechaza un segundo anticipo de la
    /// misma devolución (<c>uq_customer_advances_tenant_company_sales_return</c>). No usa el flujo de
    /// registro de anticipos directos: el movimiento <c>SalesReturnCredit</c> no es dinero.
    /// </summary>
    public async Task<string?> CreateCustomerAdvanceAsync(
        SalesReturn salesReturn,
        SalesInvoice invoice,
        DateOnly advanceDate,
        Guid userId,
        CancellationToken ct
    )
    {
        var amount = salesReturn.RefundedTo(SalesReturnRefundMethod.CustomerAdvance);
        if (amount <= 0m)
            return null;

        var company = await _companyRepo.GetByIdAsync(salesReturn.CompanyId, ct);
        if (company is null)
            return "La empresa activa no fue encontrada.";

        var advance = CustomerAdvance.CreateFromSalesReturn(
            invoice,
            salesReturn,
            company.CurrencyCode,
            amount,
            advanceDate,
            userId,
            new ClientRequestKey(salesReturn.Id, SalesReturnCustomerAdvanceIntentV1.ComputeHash(salesReturn, amount))
        );
        await _advanceRepo.AddAsync(advance, ct);
        return null;
    }

    /// <summary>
    /// B05 — Id del anticipo que generó la devolución, leído de la relación persistida después del
    /// commit (respuesta de la autorización); misma resolución que la consulta de la devolución.
    /// Solo lectura: no interviene en la liquidación ni en la creación del anticipo.
    /// </summary>
    public Task<Guid?> FindCustomerAdvanceIdAsync(
        SalesReturn salesReturn,
        Guid tenantId,
        CancellationToken ct
    ) => SalesReturnMapper.ResolveCustomerAdvanceIdAsync(_advanceRepo, tenantId, salesReturn, ct);
}

/// <summary>
/// Representación canónica V1 de la intención que origina el anticipo de una devolución: la
/// operación, la devolución y el importe liquidado. Cambiar su forma = V2.
/// </summary>
internal sealed record SalesReturnCustomerAdvanceIntentV1(
    string Operation,
    Guid SalesReturnId,
    Guid SalesInvoiceId,
    decimal Amount
)
{
    public static string ComputeHash(SalesReturn salesReturn, decimal amount) =>
        CanonicalRequestFingerprint.Compute(
            new SalesReturnCustomerAdvanceIntentV1(
                "CustomerAdvance.SalesReturnCredit",
                salesReturn.Id,
                salesReturn.SalesInvoiceId,
                amount
            )
        );
}
