using ERP.Application.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Sales;

public sealed class SalesInvoiceRepository : ISalesInvoiceRepository
{
    private readonly ErpDbContext _db;
    private readonly ICurrentCompany _company;

    public SalesInvoiceRepository(ErpDbContext db, ICurrentCompany company)
    {
        _db = db;
        _company = company;
    }

    private IQueryable<SalesInvoice> Scoped(Guid tenantId) =>
        _db.SalesInvoices.ForOperationalScope(tenantId, _company);

    public async Task<SalesInvoice?> GetByIdForUpdateAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    )
    {
        // Mismo patrón oficial que SalesReceivableRepository.GetByIdsForUpdateAsync (lock → lectura
        // acotada → Reload).
        if (_company.HasCompanyContext)
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM sales_invoices WHERE tenant_id = {tenantId} AND company_id = {_company.CompanyId} AND id = {id} FOR UPDATE",
                ct
            );
        else
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM sales_invoices WHERE tenant_id = {tenantId} AND id = {id} FOR UPDATE",
                ct
            );

        var invoice = await GetByIdAsync(tenantId, id, ct);
        if (invoice is not null)
            await _db.Entry(invoice).ReloadAsync(ct);
        return invoice;
    }

    public async Task<SalesInvoiceStatus?> GetCurrentStatusAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        bool forUpdate,
        CancellationToken ct = default
    )
    {
        // Escalar leído de la BD (no de la instancia trackeada, que puede ser previa al lock).
        // ToListAsync no compone la consulta: el FOR UPDATE queda en la sentencia de nivel superior.
        var statuses = forUpdate
            ? await _db
                .Database.SqlQuery<int>(
                    $"SELECT status AS \"Value\" FROM sales_invoices WHERE tenant_id = {tenantId} AND company_id = {companyId} AND id = {id} FOR UPDATE"
                )
                .ToListAsync(ct)
            : await _db
                .Database.SqlQuery<int>(
                    $"SELECT status AS \"Value\" FROM sales_invoices WHERE tenant_id = {tenantId} AND company_id = {companyId} AND id = {id}"
                )
                .ToListAsync(ct);
        return statuses.Count == 0 ? null : (SalesInvoiceStatus)statuses[0];
    }

    public Task<SalesInvoice?> GetByIdAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    ) =>
        Scoped(tenantId)
            .Include(x => x.Lines.OrderBy(l => l.SortOrder))
                .ThenInclude(l => l.Taxes)
            .Include(x => x.Payments)
            .Include(x => x.AdvanceApplications.OrderBy(a => a.SortOrder))
            .Include(x => x.PaymentSchedules.OrderBy(s => s.InstallmentNumber))
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<(IReadOnlyList<SalesInvoice> Items, int Total)> GetPagedAsync(
        Guid tenantId,
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct = default
    )
    {
        var q = Scoped(tenantId);

        if (
            !string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<SalesInvoiceStatus>(status.Trim(), true, out var ss)
        )
            q = q.Where(x => x.Status == ss);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x => x.InvoiceNumber.Contains(s) || x.Customer.Name.Contains(s));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(x => x.IssueDate)
            .ThenByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            // ADR-053: los totales de un borrador se proyectan desde las filas de impuestos de sus
            // líneas; sin ellas la invariante de IVA falla (HTTP 500 del historial).
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<
        IReadOnlyDictionary<Guid, (string InvoiceNumber, string CustomerName)>
    > GetSummariesByIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default
    )
    {
        if (ids.Count == 0)
            return new Dictionary<Guid, (string, string)>();

        var rows = await Scoped(tenantId)
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.InvoiceNumber,
                CustomerName = x.Customer.Name,
            })
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.Id, x => (x.InvoiceNumber, x.CustomerName));
    }

    public async Task<
        IReadOnlyDictionary<
            Guid,
            (string InvoiceNumber, string CustomerName, string Status, DateOnly IssueDate)
        >
    > GetJournalSourceSummariesByIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default
    )
    {
        if (ids.Count == 0)
            return new Dictionary<Guid, (string, string, string, DateOnly)>();

        var rows = await Scoped(tenantId)
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.InvoiceNumber,
                CustomerName = x.Customer.Name,
                x.Status,
                x.IssueDate,
            })
            .ToListAsync(ct);

        return rows.ToDictionary(
            x => x.Id,
            x => (x.InvoiceNumber, x.CustomerName, x.Status.ToString(), x.IssueDate)
        );
    }

    public async Task<
        IReadOnlyDictionary<
            Guid,
            (
                string InvoiceNumber,
                string CustomerName,
                string CustomerTaxId,
                string CustomerIdentificationType,
                Guid BranchId,
                Guid CreatedBy,
                DateOnly IssueDate,
                DateTime CreatedAt
            )
        >
    > GetReceivableSummariesByIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default
    )
    {
        if (ids.Count == 0)
            return new Dictionary<
                Guid,
                (string, string, string, string, Guid, Guid, DateOnly, DateTime)
            >();

        var rows = await Scoped(tenantId)
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.InvoiceNumber,
                CustomerName = x.Customer.Name,
                CustomerTaxId = x.Customer.TaxId,
                CustomerIdentificationType = x.Customer.IdentificationType,
                x.BranchId,
                x.CreatedBy,
                x.IssueDate,
                x.CreatedAt,
            })
            .ToListAsync(ct);

        return rows.ToDictionary(
            x => x.Id,
            x =>
                (
                    x.InvoiceNumber,
                    x.CustomerName,
                    x.CustomerTaxId,
                    x.CustomerIdentificationType,
                    x.BranchId,
                    x.CreatedBy,
                    x.IssueDate,
                    x.CreatedAt
                )
        );
    }

    public async Task<IReadOnlyList<SalesInvoice>> GetForDailyReportAsync(
        Guid tenantId,
        DateOnly dateFrom,
        DateOnly dateTo,
        CancellationToken ct = default
    ) =>
        await Scoped(tenantId)
            .Where(x => x.IssueDate >= dateFrom && x.IssueDate <= dateTo)
            .OrderBy(x => x.IssueDate)
            .ThenBy(x => x.CreatedAt)
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .AsNoTracking()
            .ToListAsync(ct);

    public async Task<
        IReadOnlyList<SalesInvoiceCashSessionPaymentRow>
    > GetCollectionSummaryByCashSessionAsync(
        Guid tenantId,
        Guid branchId,
        Guid cashSessionId,
        CancellationToken ct = default
    ) =>
        await Scoped(tenantId)
            .Where(x =>
                x.BranchId == branchId
                && x.CashSessionId == cashSessionId
                && x.Status == SalesInvoiceStatus.Authorized
            )
            .SelectMany(
                x => x.Payments,
                (x, p) =>
                    new SalesInvoiceCashSessionPaymentRow(
                        x.CashSessionId,
                        x.Id,
                        x.InvoiceNumber,
                        x.UpdatedAt ?? x.CreatedAt,
                        x.Customer.Name,
                        x.AuthorizedGrandTotal!.Value,
                        p.PaymentMethodId,
                        p.PaymentMethodCode,
                        p.PaymentMethodName,
                        p.Amount,
                        p.Reference,
                        p.TransferDetail == null ? null : p.TransferDetail.CompanyBankAccountId,
                        p.TransferDetail == null ? null : p.TransferDetail.BankName,
                        p.TransferDetail == null ? null : p.TransferDetail.ReceiptNumber,
                        p.TransferDetail == null ? null : p.TransferDetail.TransferDate
                    )
            )
            .AsNoTracking()
            .ToListAsync(ct);

    public async Task<
        IReadOnlyList<SalesInvoiceCashSessionPaymentRow>
    > GetCollectionSummaryByCashSessionsAsync(
        Guid tenantId,
        Guid branchId,
        IReadOnlyCollection<Guid> cashSessionIds,
        CancellationToken ct = default
    )
    {
        if (cashSessionIds.Count == 0)
            return Array.Empty<SalesInvoiceCashSessionPaymentRow>();

        return await Scoped(tenantId)
            .Where(x =>
                x.BranchId == branchId
                && cashSessionIds.Contains(x.CashSessionId)
                && x.Status == SalesInvoiceStatus.Authorized
            )
            .SelectMany(
                x => x.Payments,
                (x, p) =>
                    new SalesInvoiceCashSessionPaymentRow(
                        x.CashSessionId,
                        x.Id,
                        x.InvoiceNumber,
                        x.UpdatedAt ?? x.CreatedAt,
                        x.Customer.Name,
                        x.AuthorizedGrandTotal!.Value,
                        p.PaymentMethodId,
                        p.PaymentMethodCode,
                        p.PaymentMethodName,
                        p.Amount,
                        p.Reference,
                        p.TransferDetail == null ? null : p.TransferDetail.CompanyBankAccountId,
                        p.TransferDetail == null ? null : p.TransferDetail.BankName,
                        p.TransferDetail == null ? null : p.TransferDetail.ReceiptNumber,
                        p.TransferDetail == null ? null : p.TransferDetail.TransferDate
                    )
            )
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public Task AddAsync(SalesInvoice invoice, CancellationToken ct = default) =>
        _db.SalesInvoices.AddAsync(invoice, ct).AsTask();

    public async Task RemoveLinesByInvoiceAsync(
        Guid invoiceId,
        IEnumerable<SalesInvoiceDetail> newLines,
        CancellationToken ct = default
    )
    {
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM sales_invoice_details WHERE invoice_id = {invoiceId}",
            ct
        );

        foreach (var entry in _db.ChangeTracker.Entries<SalesInvoiceDetail>().ToList())
            entry.State = EntityState.Detached;

        foreach (var line in newLines)
            _db.Set<SalesInvoiceDetail>().Add(line);
    }

    public async Task RemovePaymentsByInvoiceAsync(Guid invoiceId, CancellationToken ct = default)
    {
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM sales_invoice_payments WHERE sales_invoice_id = {invoiceId}",
            ct
        );

        foreach (var entry in _db.ChangeTracker.Entries<SalesInvoicePayment>().ToList())
            entry.State = EntityState.Detached;
    }

    public async Task RemovePaymentSchedulesByInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default
    )
    {
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM sales_payment_schedules WHERE sales_invoice_id = {invoiceId}",
            ct
        );

        foreach (var entry in _db.ChangeTracker.Entries<SalesPaymentSchedule>().ToList())
            entry.State = EntityState.Detached;
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
