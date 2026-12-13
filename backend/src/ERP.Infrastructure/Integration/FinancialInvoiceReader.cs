using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-B2 — lecturas de la emisión integrada, siempre acotadas al tenant y la empresa facturadora
/// (<c>AsPlatformQuery</c> con todos los predicados), sin tracking ni escrituras. Valida que cliente,
/// servicios, condición de pago y forma de cobro Crédito existan, estén activos y pertenezcan al ámbito; no
/// crea maestros.
/// </summary>
public sealed class FinancialInvoiceReader : IFinancialInvoiceReader
{
    private readonly ErpDbContext _db;

    public FinancialInvoiceReader(ErpDbContext db) => _db = db;

    public async Task<FinancialInvoiceMasterData> ResolveMasterDataAsync(
        IntegrationFinancialScope scope,
        IntegrationFinancialInvoiceRequest request,
        CancellationToken ct
    )
    {
        var (tenantId, companyId) = (scope.TenantId, scope.CompanyId);

        // Comprobante electrónico 01: el punto configurado debe ser electrónico.
        var emissionType = await _db.EmissionPoints.AsPlatformQuery().AsNoTracking()
            .Where(p => p.Id == scope.EmissionPointId && p.TenantId == tenantId && p.CompanyId == companyId)
            .Select(p => (EmissionType?)p.EmissionType)
            .FirstOrDefaultAsync(ct);
        if (emissionType != EmissionType.Electronic)
            return FinancialInvoiceMasterData.Rejected(FinancialInvoiceRejections.EmissionPointNotElectronic);

        var customerOk = await _db.BusinessPartners.AsPlatformQuery().AsNoTracking()
                .AnyAsync(b => b.Id == request.CustomerId && b.TenantId == tenantId && b.IsActive, ct)
            && await _db.BusinessPartnerRoles.AsPlatformQuery().AsNoTracking()
                .AnyAsync(r => r.BusinessPartnerId == request.CustomerId && r.TenantId == tenantId
                    && r.RoleType == RoleType.Customer && r.IsActive, ct);
        if (!customerOk)
            return FinancialInvoiceMasterData.Rejected(FinancialInvoiceRejections.CustomerInvalid);

        var termOk = await _db.PaymentTerms.AsPlatformQuery().AsNoTracking()
            .AnyAsync(t => t.Id == request.PaymentTermId && t.TenantId == tenantId && t.IsActive
                && (t.DaysBetweenInstallments > 0 || t.Installments > 1), ct);
        if (!termOk)
            return FinancialInvoiceMasterData.Rejected(FinancialInvoiceRejections.PaymentTermInvalid);

        var creditMethod = await _db.PaymentMethods.AsPlatformQuery().AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.IsActive && m.IsCreditAllowed && m.SriPaymentMethodCode != null)
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Code)
            .Select(m => new { m.Id, m.SriPaymentMethodCode })
            .FirstOrDefaultAsync(ct);
        if (creditMethod is null)
            return FinancialInvoiceMasterData.Rejected(FinancialInvoiceRejections.CreditPaymentMethodMissing);

        var itemIds = request.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await _db.Items.AsPlatformQuery().AsNoTracking()
            .Where(i => itemIds.Contains(i.Id) && i.TenantId == tenantId && i.CompanyId == companyId && i.IsActive
                && i.Nature == ItemNature.Service)
            .ToListAsync(ct);
        var eligible = items
            .Where(i => i.SaleConfig.IsForSale && !string.IsNullOrWhiteSpace(i.TaxConfig.SaleVatCode))
            .ToDictionary(i => i.Id, i => new FinancialInvoiceItem(i.Id, i.Code.ShortName, i.TaxConfig.SaleVatCode!));
        if (eligible.Count != itemIds.Count)
            return FinancialInvoiceMasterData.Rejected(FinancialInvoiceRejections.ItemInvalid);

        return new FinancialInvoiceMasterData(null, creditMethod.Id, creditMethod.SriPaymentMethodCode!, eligible);
    }

    /// <summary>
    /// F5B2-02 — vínculo persistente e inmutable: la columna técnica <c>financial_correlation_id</c> del borrador (única,
    /// fijada por el servidor en su INSERT), acotada al tenant y la empresa de la correlación. Las notas y referencias
    /// comerciales nunca se consultan.
    /// </summary>
    public Task<FinancialLinkedDraft?> FindLinkedDraftAsync(FinancialInvoiceCorrelation c, CancellationToken ct) =>
        _db.SalesInvoices.AsPlatformQuery().AsNoTracking()
            .Where(i => i.FinancialCorrelationId == c.Id && i.TenantId == c.TenantId && i.CompanyId == c.CompanyId)
            .Select(i => new FinancialLinkedDraft(i.Id, i.Status == SalesInvoiceStatus.Cancelled))
            .FirstOrDefaultAsync(ct);

    public async Task<IntegrationFinancialInvoiceDto> ReadResultAsync(FinancialInvoiceCorrelation c, CancellationToken ct)
    {
        var invoice = c.SalesInvoiceId is { } invoiceId
            ? await _db.SalesInvoices.AsPlatformQuery().AsNoTracking()
                .Where(i => i.Id == invoiceId && i.TenantId == c.TenantId && i.CompanyId == c.CompanyId)
                .Select(i => new
                {
                    i.Status, i.InvoiceNumber, i.IssueDate, i.AuthorizedSubtotal, i.AuthorizedTotalDiscount,
                    i.AuthorizedTotalTax, i.AuthorizedGrandTotal,
                })
                .FirstOrDefaultAsync(ct)
            : null;

        var document = c.SalesInvoiceId is { } sourceId
            ? await _db.ElectronicDocuments.AsPlatformQuery().AsNoTracking()
                .Where(d => d.TenantId == c.TenantId && d.CompanyId == c.CompanyId && d.SourceModule == "Sales"
                    && d.SourceEntityId == sourceId && d.DocumentType == ElectronicDocumentType.Invoice)
                .FirstOrDefaultAsync(ct)
            : null;

        var receivable = c.SalesInvoiceId is { } rxInvoiceId
            ? await _db.SalesReceivables.AsPlatformQuery().AsNoTracking()
                .Where(r => r.InvoiceId == rxInvoiceId && r.TenantId == c.TenantId && r.CompanyId == c.CompanyId)
                .FirstOrDefaultAsync(ct)
            : null;

        var authorized = invoice?.Status == SalesInvoiceStatus.Authorized;
        return new IntegrationFinancialInvoiceDto(
            c.ExternalOperationId,
            c.Id,
            c.TenantId,
            c.CompanyId,
            c.Status.ToString(),
            c.SalesInvoiceId,
            invoice?.Status.ToString(),
            authorized ? invoice!.InvoiceNumber : null,
            invoice?.IssueDate,
            invoice?.AuthorizedSubtotal,
            invoice?.AuthorizedTotalDiscount,
            invoice?.AuthorizedTotalTax,
            invoice?.AuthorizedGrandTotal,
            document?.CurrentState.ToString(),
            document?.CurrentState == ElectronicDocumentState.Authorized,
            document?.CurrentState == ElectronicDocumentState.Authorized ? document.AuthorizationNumber?.Value : null,
            document?.CurrentState == ElectronicDocumentState.Authorized ? document.AuthorizationDate : null,
            document?.AccessKey?.Value,
            receivable?.Id,
            receivable?.BalanceDue,
            receivable?.Status,
            c.LastFailureCode,
            c.CreatedAtUtc,
            c.UpdatedAtUtc,
            c.AuthorizedAtUtc
        );
    }
}
