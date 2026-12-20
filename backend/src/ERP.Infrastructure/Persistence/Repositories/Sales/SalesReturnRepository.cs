using ERP.Application.Common;
using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Sales;

public sealed class SalesReturnRepository : ISalesReturnRepository
{
    // Namespace de hash independiente del usado por Accounting
    // (IJournalEntryRepository.AcquireIdempotencyLockAsync) para que los advisory lock keys de
    // ambos módulos no colisionen — mismo criterio explícito exigido por el plan de
    // implementación (Fase 3).
    private const string LockNamespace = "SalesReturn.Lock";

    private readonly ErpDbContext _db;
    private readonly ICurrentCompany _company;

    public SalesReturnRepository(ErpDbContext db, ICurrentCompany company)
    {
        _db = db;
        _company = company;
    }

    private IQueryable<SalesReturn> Scoped(Guid tenantId) =>
        _db.SalesReturns.ForOperationalScope(tenantId, _company);

    public Task<SalesReturn?> GetByIdAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    ) =>
        // Las filas de impuestos (IVA/ICE/IRBPNR) son parte de los importes de la línea: sin ellas el
        // total autorizado y el saldo devuelto omitirían ICE/IRBPNR (ADR-053 §15).
        Scoped(tenantId)
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .Include(x => x.RefundAllocations)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<(IReadOnlyList<SalesReturn> Items, int Total)> GetPagedAsync(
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
            && Enum.TryParse<SalesReturnStatus>(status.Trim(), true, out var parsedStatus)
        )
            q = q.Where(x => x.Status == parsedStatus);

        if (!string.IsNullOrWhiteSpace(search))
        {
            // ADR-053 — referencias comerciales y fiscales: devolución, NC SRI, factura de origen y
            // su cliente (nombre o identificación).
            var s = search.Trim();
            q = q.Where(x =>
                x.ReturnNumber.Contains(s)
                || (x.CreditNoteDocumentNumber != null && x.CreditNoteDocumentNumber.Contains(s))
                || _db.SalesInvoices.Any(i =>
                    i.TenantId == tenantId
                    && i.Id == x.SalesInvoiceId
                    && (
                        i.InvoiceNumber.Contains(s)
                        || i.Customer.Name.Contains(s)
                        || i.Customer.TaxId.Contains(s)
                    )
                )
            );
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.Lines)
                .ThenInclude(l => l.Taxes)
            .Include(x => x.RefundAllocations)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<FiscalLineBalance> GetReturnedBalanceByInvoiceDetailAsync(
        Guid tenantId,
        Guid invoiceDetailId,
        CancellationToken ct = default
    )
    {
        var returned = await _db
            .SalesReturnDetails.AsNoTracking()
            .Include(d => d.Taxes)
            .Where(d =>
                d.TenantId == tenantId
                && d.OriginalInvoiceDetailId == invoiceDetailId
                && _db.SalesReturns.Any(r =>
                    r.Id == d.ReturnId
                    && r.TenantId == tenantId
                    && r.Status == SalesReturnStatus.Authorized
                )
            )
            .ToListAsync(ct);
        return returned.Aggregate(FiscalLineBalance.None, (sum, line) => sum.Plus(line.FiscalBalance));
    }

    public Task<bool> ExistsAuthorizedBySalesInvoiceIdAsync(
        Guid tenantId,
        Guid salesInvoiceId,
        CancellationToken ct = default
    ) =>
        Scoped(tenantId)
            .AnyAsync(
                x => x.SalesInvoiceId == salesInvoiceId && x.Status == SalesReturnStatus.Authorized,
                ct
            );

    public async Task<SalesReturnStatus?> GetCurrentStatusAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        bool forUpdate,
        CancellationToken ct = default
    )
    {
        // Mismo patrón que SalesInvoiceRepository.GetCurrentStatusAsync (escalar, FOR UPDATE de nivel superior).
        var statuses = forUpdate
            ? await _db
                .Database.SqlQuery<int>(
                    $"SELECT status AS \"Value\" FROM sales_returns WHERE tenant_id = {tenantId} AND company_id = {companyId} AND id = {id} FOR UPDATE"
                )
                .ToListAsync(ct)
            : await _db
                .Database.SqlQuery<int>(
                    $"SELECT status AS \"Value\" FROM sales_returns WHERE tenant_id = {tenantId} AND company_id = {companyId} AND id = {id}"
                )
                .ToListAsync(ct);
        return statuses.Count == 0 ? null : (SalesReturnStatus)statuses[0];
    }

    public async Task AcquireReturnLockAsync(
        Guid tenantId,
        Guid salesInvoiceId,
        CancellationToken ct = default
    )
    {
        // Advisory lock de transacción — serializa concurrentes para la misma factura
        // (TenantId, SalesInvoiceId) sin bloquear devoluciones de otras facturas.
        // pg_advisory_xact_lock(int4, int4) se libera automáticamente al hacer
        // COMMIT/ROLLBACK de la transacción ambiente — nunca abre ni comitea una transacción
        // propia (la persistencia pertenece exclusivamente a ErpDbContext.SaveChangesAsync).
        var hash1 = StableHash(
            System
                .Text.Encoding.UTF8.GetBytes(LockNamespace)
                .Concat(tenantId.ToByteArray())
                .ToArray()
        );
        var hash2 = StableHash(salesInvoiceId.ToByteArray());
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({hash1}, {hash2})",
            ct
        );
    }

    // Hash estable (no depende de HashCode.GetHashCode, no-determinístico en .NET 5+) — mismo
    // algoritmo que JournalEntryRepository/DocumentSequenceRepository, duplicado
    // deliberadamente (sin helper compartido: un solo consumidor adicional no justifica
    // extraerlo todavía). Un hash de 32 bits puede colisionar en teoría; una colisión solo
    // produce una espera adicional entre dos claves de negocio distintas (falso positivo de
    // contención), nunca un duplicado.
    private static int StableHash(byte[] bytes)
    {
        int h = 17;
        foreach (var b in bytes)
            h = unchecked(h * 31 + b);
        return h;
    }

    public Task AddAsync(SalesReturn salesReturn, CancellationToken ct = default) =>
        _db.SalesReturns.AddAsync(salesReturn, ct).AsTask();

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
