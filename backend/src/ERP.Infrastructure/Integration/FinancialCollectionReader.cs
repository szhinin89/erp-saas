using ERP.Application.Modules.Finance.DTOs;
using ERP.Application.Modules.Integration.Finance;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-C — lecturas de los cobros integrados, siempre acotadas al tenant y la empresa de la operación
/// (<c>AsPlatformQuery</c> con todos los predicados), sin tracking ni escrituras. Resuelve la obligación facturada
/// (correlación F5-B2), la factura, la cartera, el cliente y las cuotas; valida forma de pago bancaria no física y
/// cuenta bancaria de la empresa. No crea maestros ni decide saldos: el motor de Finanzas revalida todo bajo
/// bloqueo.
/// </summary>
public sealed class FinancialCollectionReader : IFinancialCollectionReader
{
    private readonly ErpDbContext _db;

    public FinancialCollectionReader(ErpDbContext db) => _db = db;

    public async Task<FinancialCollectionResolution> ResolveAsync(
        Guid tenantId,
        Guid companyId,
        IntegrationFinancialCollectionRequest request,
        bool validateRegistration,
        CancellationToken ct
    )
    {
        // Solo obligaciones facturadas por F5-B2 en ESTA empresa: nunca se resuelve en otra empresa facturadora.
        var invoiceCorrelation = await _db.FinancialInvoiceCorrelations.AsNoTracking()
            .Where(c => c.ExternalOperationId == request.InvoiceExternalOperationId
                && c.TenantId == tenantId && c.CompanyId == companyId)
            .Select(c => new { c.Id, c.Status, c.SalesInvoiceId })
            .FirstOrDefaultAsync(ct);
        if (invoiceCorrelation?.SalesInvoiceId is not { } salesInvoiceId)
            return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.InvoiceNotFound);

        var invoiceStatus = await _db.SalesInvoices.AsPlatformQuery().AsNoTracking()
            .Where(i => i.Id == salesInvoiceId && i.TenantId == tenantId && i.CompanyId == companyId)
            .Select(i => (SalesInvoiceStatus?)i.Status)
            .FirstOrDefaultAsync(ct);
        if (invoiceStatus is null)
            return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.InvoiceNotFound);

        var receivable = await _db.SalesReceivables.AsPlatformQuery().AsNoTracking()
            .Include(r => r.Installments)
            .Where(r => r.InvoiceId == salesInvoiceId && r.TenantId == tenantId && r.CompanyId == companyId)
            .FirstOrDefaultAsync(ct);
        if (receivable is null)
            return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.ReceivableNotCollectable);

        // Cuotas por número de la propia cartera (el identificador nunca viene de la solicitud).
        List<PaymentApplicationLineInput> lines;
        if (request.Installments is { Count: > 0 } installments)
        {
            lines = [];
            foreach (var requested in installments.OrderBy(i => i.InstallmentNumber))
            {
                var installment = receivable.Installments
                    .FirstOrDefault(i => i.InstallmentNumber == requested.InstallmentNumber);
                if (installment is null
                    || (validateRegistration && requested.Amount > installment.OutstandingAmount))
                    return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.InstallmentInvalid);
                lines.Add(new PaymentApplicationLineInput(receivable.Id, installment.Id, requested.Amount));
            }
        }
        else
        {
            // Sin cuotas explícitas: distribución existente del motor (cuotas por vencimiento).
            lines = [new PaymentApplicationLineInput(receivable.Id, null, request.Amount)];
        }

        if (validateRegistration)
        {
            if (invoiceCorrelation.Status != FinancialInvoiceCorrelationStatus.Authorized
                || invoiceStatus != SalesInvoiceStatus.Authorized)
                return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.InvoiceNotAuthorized);
            if (receivable.Status == "cancelled" || receivable.BalanceDue <= 0)
                return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.ReceivableNotCollectable);
            // Sin sobreaplicación ni conversión de excedentes en anticipos (el motor lo revalida bajo bloqueo).
            if (request.Amount > receivable.BalanceDue)
                return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.AmountExceedsBalance);

            // Medio no físico con destino bancario: transferencia o tarjeta, nunca efectivo, cheque ni crédito.
            var methodOk = await _db.PaymentMethods.AsPlatformQuery().AsNoTracking()
                .AnyAsync(m => m.Id == request.PaymentMethodId && m.TenantId == tenantId && m.IsActive
                    && !m.AffectsPhysicalCash && !m.IsCreditAllowed
                    && (m.DetailType == PaymentMethodDetailType.Transfer || m.DetailType == PaymentMethodDetailType.Card), ct);
            if (!methodOk)
                return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.PaymentMethodNotBank);

            // Cuenta bancaria activa de ESTA empresa con cuenta contable imputable y activa (sin destinos ajenos ni
            // cuentas de sustitución).
            var bankOk = await _db.CompanyBankAccounts.AsPlatformQuery().AsNoTracking()
                .Where(b => b.Id == request.CompanyBankAccountId && b.TenantId == tenantId && b.CompanyId == companyId
                    && b.IsActive)
                .Join(_db.Accounts.AsPlatformQuery().AsNoTracking(), b => b.AccountingAccountId, a => a.Id, (b, a) => a)
                .AnyAsync(a => a.TenantId == tenantId && a.CompanyId == companyId && a.IsActive && a.AllowsPosting, ct);
            if (!bankOk)
                return FinancialCollectionResolution.Rejected(FinancialCollectionRejections.BankAccountNotAuthorized);
        }

        return new FinancialCollectionResolution(
            null, invoiceCorrelation.Id, salesInvoiceId, receivable.Id, receivable.CustomerId, lines);
    }

    public Task<bool> PaymentExistsAsync(FinancialCollectionCorrelation c, CancellationToken ct) =>
        _db.Payments.AsPlatformQuery().AsNoTracking()
            .AnyAsync(p => p.TenantId == c.TenantId && p.CompanyId == c.CompanyId
                && p.ClientRequestId == c.ClientRequestId && p.Direction == PaymentDirection.Collection, ct);

    public async Task<IntegrationFinancialCollectionDto> ReadResultAsync(
        FinancialCollectionCorrelation c,
        CancellationToken ct
    )
    {
        var payment = await _db.Payments.AsPlatformQuery().AsNoTracking()
            .Include(p => p.Lines)
            .Where(p => p.TenantId == c.TenantId && p.CompanyId == c.CompanyId
                && p.ClientRequestId == c.ClientRequestId && p.Direction == PaymentDirection.Collection)
            .FirstOrDefaultAsync(ct);

        var invoice = await _db.SalesInvoices.AsPlatformQuery().AsNoTracking()
            .Where(i => i.Id == c.SalesInvoiceId && i.TenantId == c.TenantId && i.CompanyId == c.CompanyId)
            .Select(i => new { i.Status, i.InvoiceNumber })
            .FirstOrDefaultAsync(ct);
        var invoiceExternalId = await _db.FinancialInvoiceCorrelations.AsNoTracking()
            .Where(x => x.Id == c.InvoiceCorrelationId && x.TenantId == c.TenantId && x.CompanyId == c.CompanyId)
            .Select(x => x.ExternalOperationId)
            .FirstOrDefaultAsync(ct);

        var receivable = await _db.SalesReceivables.AsPlatformQuery().AsNoTracking()
            .Include(r => r.Installments)
            .Where(r => r.Id == c.ReceivableId && r.TenantId == c.TenantId && r.CompanyId == c.CompanyId)
            .FirstOrDefaultAsync(ct);

        var journal = payment is null
            ? null
            : await _db.JournalEntries.AsPlatformQuery().AsNoTracking()
                .Where(e => e.TenantId == c.TenantId && e.CompanyId == c.CompanyId && e.SourceEventId == payment.Id
                    && e.SourceEventType == "CollectionApplied")
                .Select(e => new { e.Id, e.EntryNumber })
                .FirstOrDefaultAsync(ct);

        var installmentNumbers = receivable?.Installments.ToDictionary(i => i.Id, i => i.InstallmentNumber)
            ?? new Dictionary<Guid, int>();
        var applications = payment?.Lines
            .OrderBy(l => l.SortOrder)
            .Select(l => new IntegrationFinancialCollectionApplication(
                l.ReceivableId ?? Guid.Empty,
                l.InstallmentId,
                l.InstallmentId is { } id && installmentNumbers.TryGetValue(id, out var n) ? n : null,
                l.AppliedAmount))
            .ToList() ?? [];

        var processing = payment is not null
            ? FinancialCollectionProcessingStatus.Registered
            : c.LastFailureCode is not null
                ? FinancialCollectionProcessingStatus.Rejected
                : FinancialCollectionProcessingStatus.Received;

        return new IntegrationFinancialCollectionDto(
            c.ExternalOperationId,
            c.Id,
            c.TenantId,
            c.CompanyId,
            processing,
            payment?.Id,
            payment?.Status.ToString(),
            invoiceExternalId,
            c.SalesInvoiceId,
            invoice?.Status == SalesInvoiceStatus.Authorized ? invoice.InvoiceNumber : null,
            c.ReceivableId,
            payment?.Amount,
            payment is null ? null : applications.Sum(a => a.AppliedAmount),
            receivable?.BalanceDue,
            receivable?.Status,
            payment?.PaymentDate,
            payment?.PaymentMethodId,
            payment?.CompanyBankAccountId,
            payment?.Reference,
            applications,
            journal?.Id,
            journal?.EntryNumber,
            payment is null ? c.LastFailureCode : null,
            c.CreatedAtUtc,
            c.UpdatedAtUtc,
            payment?.AppliedAtUtc
        );
    }
}
