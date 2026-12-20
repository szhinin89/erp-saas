using ERP.Application.Modules.Integration.Finance;
using ERP.Domain.FinancialIntegration;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-C — persistencia de la correlación de cobro con sentencias atómicas cortas: el registro usa
/// <c>INSERT … ON CONFLICT DO NOTHING</c> sobre la operación externa (unicidad en BD), de modo que solicitudes
/// concurrentes comparten la misma intención (<c>client_request_id</c>). Ninguna transacción queda abierta durante
/// la ejecución del motor; sin arrendamientos (la idempotencia del motor es la barrera de escritura).
/// </summary>
public sealed class FinancialCollectionCorrelationStore : IFinancialCollectionCorrelationStore
{
    private readonly ErpDbContext _db;

    public FinancialCollectionCorrelationStore(ErpDbContext db) => _db = db;

    public Task<FinancialCollectionCorrelation?> FindAsync(string externalOperationId, CancellationToken ct) =>
        _db.FinancialCollectionCorrelations.AsNoTracking()
            .SingleOrDefaultAsync(c => c.ExternalOperationId == externalOperationId, ct);

    public Task<FinancialCollectionCorrelation?> FindByIdAsync(Guid id, CancellationToken ct) =>
        _db.FinancialCollectionCorrelations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<bool> TryRegisterAsync(FinancialCollectionCorrelation c, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO financial_collection_correlations (
                id, external_operation_id, tenant_id, company_id, invoice_correlation_id, sales_invoice_id,
                receivable_id, client_request_id, request_fingerprint, technical_client_id, technical_actor_id,
                operator_user_id, attempt_count, created_at_utc, updated_at_utc)
            VALUES (
                {c.Id}, {c.ExternalOperationId}, {c.TenantId}, {c.CompanyId}, {c.InvoiceCorrelationId},
                {c.SalesInvoiceId}, {c.ReceivableId}, {c.ClientRequestId}, {c.RequestFingerprint},
                {c.TechnicalClientId}, {c.TechnicalActorId}, {c.OperatorUserId}, {c.AttemptCount},
                {c.CreatedAtUtc}, {c.UpdatedAtUtc})
            ON CONFLICT (external_operation_id) DO NOTHING
            """,
            ct
        ) == 1;

    public Task RecordAttemptAsync(Guid id, DateTime nowUtc, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_collection_correlations SET
                attempt_count = attempt_count + 1, updated_at_utc = {nowUtc}
            WHERE id = {id}
            """,
            ct
        );

    public Task RecordFailureAsync(Guid id, string failureCode, DateTime nowUtc, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_collection_correlations SET
                last_failure_code = {Truncate(failureCode)}, last_failure_at_utc = {nowUtc}, updated_at_utc = {nowUtc}
            WHERE id = {id}
            """,
            ct
        );

    private static string Truncate(string value) => value.Length <= 200 ? value : value[..200];
}
