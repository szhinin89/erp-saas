using ERP.Application.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Sales;

public sealed class SalesOrderInvoiceLinkRepository : ISalesOrderInvoiceLinkRepository
{
    private readonly ErpDbContext _db;
    private readonly ICurrentCompany _company;

    public SalesOrderInvoiceLinkRepository(ErpDbContext db, ICurrentCompany company)
    {
        _db = db;
        _company = company;
    }

    /// <summary>Fail-closed: sin empresa operativa no se devuelve ningún vínculo.</summary>
    private IQueryable<SalesOrderInvoiceLink> Scoped(Guid tenantId) =>
        _company.HasCompanyContext
            ? _db.SalesOrderInvoiceLinks.ForOperationalScope(tenantId, _company)
            : _db.SalesOrderInvoiceLinks.Where(_ => false);

    public Task AddAsync(SalesOrderInvoiceLink link, CancellationToken ct = default) =>
        _db.SalesOrderInvoiceLinks.AddAsync(link, ct).AsTask();

    public async Task<IReadOnlyList<SalesOrderLinkedInvoice>> GetByOrdersAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken ct = default
    )
    {
        if (orderIds.Count == 0)
            return [];

        var rows = await (
            from link in Scoped(tenantId).AsNoTracking()
            join invoice in _db.SalesInvoices.AsNoTracking() on link.InvoiceId equals invoice.Id
            where orderIds.Contains(link.OrderId) && invoice.TenantId == tenantId
            orderby link.LinkedAt descending
            select new
            {
                Link = link,
                invoice.InvoiceNumber,
                invoice.IssueDate,
                invoice.Status,
            }
        ).ToListAsync(ct);

        return rows.Select(r => new SalesOrderLinkedInvoice(
                r.Link,
                r.InvoiceNumber,
                r.IssueDate,
                r.Status
            ))
            .ToList();
    }

    public Task<SalesOrderInvoiceLink?> GetOpenByOrderAsync(
        Guid tenantId,
        Guid orderId,
        CancellationToken ct = default
    ) => Scoped(tenantId).FirstOrDefaultAsync(x => x.OrderId == orderId && x.ClosedAt == null, ct);

    public async Task<SalesInvoiceOrderOrigin?> GetByInvoiceAsync(
        Guid tenantId,
        Guid invoiceId,
        CancellationToken ct = default
    )
    {
        var row = await (
            from link in Scoped(tenantId).AsNoTracking()
            join order in _db.SalesOrders.AsNoTracking() on link.OrderId equals order.Id
            where link.InvoiceId == invoiceId && order.TenantId == tenantId
            select new { Link = link, order.OrderNumber }
        ).FirstOrDefaultAsync(ct);

        return row is null ? null : new SalesInvoiceOrderOrigin(row.Link, row.OrderNumber);
    }

    public async Task<SalesInvoiceCommercialData?> GetCommercialDataAsync(
        Guid tenantId,
        Guid invoiceId,
        CancellationToken ct = default
    )
    {
        if (!_company.HasCompanyContext)
            return null;

        var invoice = await _db
            .SalesInvoices.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == invoiceId, ct);

        return invoice is null
            ? null
            : new SalesInvoiceCommercialData(
                invoice.BranchId,
                invoice.CustomerId,
                invoice.PaymentTerm.Id,
                invoice
                    .Lines.OrderBy(l => l.SortOrder)
                    .Select(l => new SalesInvoiceCommercialLine(
                        l.ItemId,
                        l.Description,
                        l.WarehouseId,
                        l.PackagingLevelId,
                        l.Quantity,
                        l.UnitPrice,
                        l.DiscountPct,
                        l.VatCode
                    ))
                    .ToList()
            );
    }

    public async Task<IAsyncDisposable> LockInvoiceAsync(
        Guid invoiceId,
        CancellationToken ct = default
    )
    {
        // Candado de sesión sobre la conexión del propio contexto: sigue tomado mientras la
        // operación protegida abre y cierra sus transacciones, y se libera explícitamente.
        await _db.Database.OpenConnectionAsync(ct);
        try
        {
            var key = LockKey(invoiceId);
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_lock(hashtextextended({key}, 0))",
                ct
            );
        }
        catch
        {
            await _db.Database.CloseConnectionAsync();
            throw;
        }
        return new SessionLock(_db, LockKey(invoiceId));
    }

    public Task LockInvoiceInTransactionAsync(Guid invoiceId, CancellationToken ct = default)
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("El bloqueo de la factura requiere una transacción.");
        var key = LockKey(invoiceId);
        return _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            ct
        );
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);

    private static string LockKey(Guid invoiceId) => $"sales-order-invoice:{invoiceId:N}";

    private sealed class SessionLock(ErpDbContext db, string key) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await UnlockAsync();
            }
            catch (Exception) when (db.Database.CurrentTransaction is not null)
            {
                // Una transacción fallida impide ejecutar el desbloqueo: se revierte primero, para
                // no devolver al pool una conexión que conserve el candado.
                await db.Database.CurrentTransaction.RollbackAsync(CancellationToken.None);
                await db.Database.CurrentTransaction!.DisposeAsync();
                await UnlockAsync();
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }

        private Task UnlockAsync() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_unlock(hashtextextended({key}, 0))",
                CancellationToken.None
            );
    }
}
