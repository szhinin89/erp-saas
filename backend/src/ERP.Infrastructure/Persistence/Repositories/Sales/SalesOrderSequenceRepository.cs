using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Sales;

/// <summary>
/// Patrón de <c>PurchaseReturnSequenceRepository</c>: nunca abre ni confirma una transacción ni
/// guarda por su cuenta. El advisory lock se libera con la transacción del alta y el incremento
/// viaja en su mismo <c>SaveChanges</c>.
/// </summary>
public sealed class SalesOrderSequenceRepository : ISalesOrderSequenceRepository
{
    private const string LockNamespace = "SalesOrder.Sequence";

    private readonly ErpDbContext _db;

    public SalesOrderSequenceRepository(ErpDbContext db) => _db = db;

    public async Task<string> CaptureNextAsync(
        Guid tenantId,
        Guid companyId,
        CancellationToken ct = default
    )
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException(
                "La numeración de pedidos requiere la transacción activa del alta."
            );

        var key = $"{LockNamespace}:{tenantId}:{companyId}";
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            ct
        );

        var sequence = await _db.SalesOrderSequences.FirstOrDefaultAsync(
            s => s.TenantId == tenantId && s.CompanyId == companyId,
            ct
        );
        if (sequence is null)
        {
            sequence = SalesOrderSequence.Create(tenantId, companyId);
            await _db.SalesOrderSequences.AddAsync(sequence, ct);
        }

        return sequence.CaptureNextOrderNumber();
    }
}
