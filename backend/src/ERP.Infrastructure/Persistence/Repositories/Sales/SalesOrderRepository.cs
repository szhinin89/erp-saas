using ERP.Application.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Sales;

public sealed class SalesOrderRepository : ISalesOrderRepository
{
    private readonly ErpDbContext _db;
    private readonly ICurrentCompany _company;

    public SalesOrderRepository(ErpDbContext db, ICurrentCompany company)
    {
        _db = db;
        _company = company;
    }

    /// <summary>Fail-closed: sin empresa operativa no se devuelve ningún pedido.</summary>
    private IQueryable<SalesOrder> Scoped(Guid tenantId) =>
        _company.HasCompanyContext
            ? _db.SalesOrders.ForOperationalScope(tenantId, _company)
            : _db.SalesOrders.Where(_ => false);

    public Task<SalesOrder?> GetByIdAsync(
        Guid tenantId,
        Guid branchId,
        Guid id,
        CancellationToken ct = default
    ) =>
        Scoped(tenantId)
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .FirstOrDefaultAsync(x => x.Id == id && x.BranchId == branchId, ct);

    public Task LockForUpdateAsync(
        Guid tenantId,
        Guid branchId,
        Guid id,
        CancellationToken ct = default
    ) =>
        _company.HasCompanyContext
            ? _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM sales_orders WHERE tenant_id = {tenantId} AND company_id = {_company.CompanyId} AND branch_id = {branchId} AND id = {id} FOR UPDATE",
                ct
            )
            : Task.CompletedTask;

    public Task<SalesOrder?> GetByClientRequestIdAsync(
        Guid tenantId,
        Guid clientRequestId,
        CancellationToken ct = default
    ) =>
        _db
            .SalesOrders.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .FirstOrDefaultAsync(x => x.ClientRequestId == clientRequestId, ct);

    public async Task<(IReadOnlyList<SalesOrder> Items, int Total)> SearchAsync(
        Guid tenantId,
        SalesOrderSearchCriteria criteria,
        int page,
        int pageSize,
        CancellationToken ct = default
    )
    {
        var query = Scoped(tenantId).AsNoTracking().Where(x => x.BranchId == criteria.BranchId);
        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var pattern = $"%{EscapeLike(criteria.Search.Trim())}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.OrderNumber, pattern, "\\")
                || EF.Functions.ILike(x.CustomerName, pattern, "\\")
                || EF.Functions.ILike(x.CustomerTaxId, pattern, "\\")
            );
        }
        if (criteria.State is { } state)
            query = WhereState(query, tenantId, state);
        if (criteria.CustomerId is { } customerId)
            query = query.Where(x => x.CustomerId == customerId);
        if (criteria.FromDate is { } from)
            query = query.Where(x => x.OrderDate >= from);
        if (criteria.ToDate is { } to)
            query = query.Where(x => x.OrderDate <= to);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.OrderDate)
            .ThenByDescending(x => x.OrderNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            // ADR-053 §20: el total del listado es la proyección declarada de las líneas exactas, que
            // necesita sus impuestos.
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }

    /// <summary>
    /// Estado operativo sobre todo el conjunto (en SQL, antes de paginar): traducción de
    /// <see cref="SalesOrderOperationalStates.Of"/> sobre la factura del vínculo vigente (no liberado)
    /// y su estado real; una factura anulada deja el pedido sin facturar.
    /// </summary>
    private IQueryable<SalesOrder> WhereState(
        IQueryable<SalesOrder> query,
        Guid tenantId,
        SalesOrderOperationalState state
    )
    {
        var current = _db
            .SalesOrderInvoiceLinks.Where(l => l.TenantId == tenantId && l.ClosedAt == null)
            .Join(
                _db.SalesInvoices.Where(i => i.TenantId == tenantId),
                l => l.InvoiceId,
                i => i.Id,
                (l, i) => new { l.OrderId, i.Status }
            );
        var draft = query.Where(x => x.Status == SalesOrderStatus.Draft);
        return state switch
        {
            SalesOrderOperationalState.Cancelled => query.Where(x =>
                x.Status == SalesOrderStatus.Cancelled
            ),
            SalesOrderOperationalState.InvoicingInProgress => draft.Where(x =>
                current.Any(c => c.OrderId == x.Id && c.Status == SalesInvoiceStatus.Draft)
            ),
            SalesOrderOperationalState.Invoiced => draft.Where(x =>
                current.Any(c => c.OrderId == x.Id && c.Status == SalesInvoiceStatus.Authorized)
            ),
            _ => draft.Where(x =>
                !current.Any(c =>
                    c.OrderId == x.Id
                    && (c.Status == SalesInvoiceStatus.Draft || c.Status == SalesInvoiceStatus.Authorized)
                )
            ),
        };
    }

    public Task AddAsync(SalesOrder order, CancellationToken ct = default) =>
        _db.SalesOrders.AddAsync(order, ct).AsTask();

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);

    internal static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
