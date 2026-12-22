using ERP.Application.Common;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Finance;

/// <summary>Implementación de <see cref="ICustomerAdvanceRepository"/> — ADR-052 §7.</summary>
public sealed class CustomerAdvanceRepository : ICustomerAdvanceRepository
{
    private readonly ErpDbContext _db;
    private readonly ICurrentCompany _company;

    public CustomerAdvanceRepository(ErpDbContext db, ICurrentCompany company)
    {
        _db = db;
        _company = company;
    }

    public Task<CustomerAdvance?> GetByIdAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    ) =>
        _db
            .CustomerAdvances.ForOperationalScope(tenantId, _company)
            .Include(x => x.Movements)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<CustomerAdvance?> GetByIdForUpdateAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    )
    {
        // Fail-closed: sin empresa operativa no se bloquea ni se devuelve nada.
        if (!_company.HasCompanyContext)
            return null;

        // Patrón oficial de saldos compartidos (backend.md): lock → lectura acotada → Reload.
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM customer_advances WHERE tenant_id = {tenantId} AND company_id = {_company.CompanyId} AND id = {id} FOR UPDATE",
            ct
        );
        var advance = await GetByIdAsync(tenantId, id, ct);
        if (advance is null)
            return null;
        await _db.Entry(advance).ReloadAsync(ct);
        return advance;
    }

    public async Task<IReadOnlyDictionary<Guid, CustomerAdvance>> GetByIdsForUpdateAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default
    )
    {
        // Orden ascendente por Id (mismo patrón que las CxC): dos confirmaciones que comparten
        // anticipos los bloquean en el mismo orden y nunca se interbloquean.
        var result = new Dictionary<Guid, CustomerAdvance>();
        foreach (var id in ids.Distinct().OrderBy(x => x))
        {
            var advance = await GetByIdForUpdateAsync(tenantId, id, ct);
            if (advance is not null)
                result[id] = advance;
        }
        return result;
    }

    public async Task<IReadOnlyList<CustomerAdvanceMovement>> ListInvoiceMovementsAsync(
        Guid tenantId,
        Guid salesInvoiceId,
        CancellationToken ct = default
    ) =>
        await _db
            .CustomerAdvanceMovements.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Where(x => x.SalesInvoiceId == salesInvoiceId)
            .OrderBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.CustomerAdvanceId)
            .ToListAsync(ct);

    public async Task<CustomerAdvance?> GetByClientRequestIdAsync(
        Guid tenantId,
        Guid clientRequestId,
        CancellationToken ct = default
    )
    {
        var advanceId = await _db
            .CustomerAdvanceMovements.ForOperationalScope(tenantId, _company)
            .Where(x => x.ClientRequestId == clientRequestId)
            .Select(x => (Guid?)x.CustomerAdvanceId)
            .FirstOrDefaultAsync(ct);
        return advanceId is { } id ? await GetByIdAsync(tenantId, id, ct) : null;
    }

    public async Task<(IReadOnlyList<CustomerAdvance> Items, int Total)> SearchAsync(
        Guid tenantId,
        CustomerAdvanceSearchCriteria criteria,
        int page,
        int pageSize,
        CancellationToken ct = default
    )
    {
        var query = _db.CustomerAdvances.ForOperationalScope(tenantId, _company).AsNoTracking();
        if (criteria.CustomerId is { } customerId)
            query = query.Where(x => x.CustomerId == customerId);
        if (criteria.Status is { } status)
            query = query.Where(x => x.Status == status);
        if (criteria.BranchId is { } branchId)
            query = query.Where(x => x.BranchId == branchId);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.AdvanceDate)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<Guid?> FindIdBySalesReturnAsync(
        Guid tenantId,
        Guid salesReturnId,
        CancellationToken ct = default
    ) =>
        await _db
            .CustomerAdvances.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Where(x => x.SalesReturnId == salesReturnId)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CustomerAdvance>> ListWithAvailableBalanceAsync(
        Guid tenantId,
        Guid customerId,
        CancellationToken ct = default
    ) =>
        await _db
            .CustomerAdvances.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Where(x =>
                x.CustomerId == customerId
                && x.Status == CustomerAdvanceStatus.Confirmed
                && x.AvailableAmount > 0
            )
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CustomerAdvanceMovement>> ListReceivableMovementsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken ct = default
    ) =>
        await _db
            .CustomerAdvanceMovements.ForOperationalScope(tenantId, _company)
            .AsNoTracking()
            .Where(x => x.ReceivableId == receivableId)
            .OrderBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(ct);

    public Task AddAsync(CustomerAdvance advance, CancellationToken ct = default) =>
        _db.CustomerAdvances.AddAsync(advance, ct).AsTask();

    public Task SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
