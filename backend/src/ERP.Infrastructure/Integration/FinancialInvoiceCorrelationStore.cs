using ERP.Application.Modules.Integration.Finance;
using ERP.Domain.FinancialIntegration;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-B2 — persistencia de la correlación con sentencias atómicas: el registro usa
/// <c>INSERT … ON CONFLICT DO NOTHING</c> sobre la obligación (unicidad en BD) y cada transición está
/// condicionada al arrendamiento vigente (<c>lease_id</c>), de modo que un proceso interrumpido o vencido
/// nunca sobrescribe el avance de otro. Cada sentencia es su propia transacción corta: ninguna queda abierta
/// durante las operaciones de Ventas ni la comunicación con el SRI.
/// </summary>
public sealed class FinancialInvoiceCorrelationStore : IFinancialInvoiceCorrelationStore
{
    private readonly ErpDbContext _db;

    public FinancialInvoiceCorrelationStore(ErpDbContext db) => _db = db;

    public Task<FinancialInvoiceCorrelation?> FindAsync(string externalOperationId, CancellationToken ct) =>
        _db.FinancialInvoiceCorrelations.AsNoTracking()
            .SingleOrDefaultAsync(c => c.ExternalOperationId == externalOperationId, ct);

    public Task<FinancialInvoiceCorrelation?> FindByIdAsync(Guid id, CancellationToken ct) =>
        _db.FinancialInvoiceCorrelations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<bool> TryRegisterAsync(FinancialInvoiceCorrelation c, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO financial_invoice_correlations (
                id, external_operation_id, tenant_id, company_id, branch_id, cash_register_id, emission_point_id,
                technical_client_id, technical_actor_id, operator_user_id, request_fingerprint, status,
                attempt_count, lease_id, lease_expires_at_utc, created_at_utc, updated_at_utc)
            VALUES (
                {c.Id}, {c.ExternalOperationId}, {c.TenantId}, {c.CompanyId}, {c.BranchId}, {c.CashRegisterId},
                {c.EmissionPointId}, {c.TechnicalClientId}, {c.TechnicalActorId}, {c.OperatorUserId},
                {c.RequestFingerprint}, {c.Status.ToString()}, {c.AttemptCount}, {c.LeaseId}, {c.LeaseExpiresAtUtc},
                {c.CreatedAtUtc}, {c.UpdatedAtUtc})
            ON CONFLICT (external_operation_id) DO NOTHING
            """,
            ct
        ) == 1;

    public async Task<bool> TryAcquireLeaseAsync(
        Guid id, Guid leaseId, string fingerprint, DateTime nowUtc, DateTime untilUtc, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET
                lease_id = {leaseId}, lease_expires_at_utc = {untilUtc},
                attempt_count = attempt_count + 1, updated_at_utc = {nowUtc}
            WHERE id = {id} AND status <> 'Authorized' AND request_fingerprint = {fingerprint}
              AND (lease_id IS NULL OR lease_expires_at_utc < {nowUtc})
            """,
            ct
        ) == 1;

    public async Task<bool> TryRestartRejectedAsync(
        Guid id, Guid leaseId, string fingerprint, DateTime nowUtc, DateTime untilUtc, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET
                request_fingerprint = {fingerprint}, status = 'Received', last_failure_code = NULL,
                last_failure_at_utc = NULL, lease_id = {leaseId}, lease_expires_at_utc = {untilUtc},
                attempt_count = attempt_count + 1, updated_at_utc = {nowUtc}
            WHERE id = {id} AND status = 'Rejected' AND sales_invoice_id IS NULL
              AND NOT EXISTS (SELECT 1 FROM sales_invoices s WHERE s.financial_correlation_id = {id})
              AND (lease_id IS NULL OR lease_expires_at_utc < {nowUtc})
            """,
            ct
        ) == 1;

    public async Task<bool> MarkDraftAsync(Guid id, Guid leaseId, Guid salesInvoiceId, DateTime nowUtc, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET
                sales_invoice_id = {salesInvoiceId}, status = 'DraftCreated', updated_at_utc = {nowUtc}
            WHERE id = {id} AND lease_id = {leaseId}
              AND (sales_invoice_id IS NULL OR sales_invoice_id = {salesInvoiceId})
              AND EXISTS (SELECT 1 FROM sales_invoices s
                          WHERE s.id = {salesInvoiceId} AND s.financial_correlation_id = {id})
            """,
            ct
        ) == 1;

    public async Task<bool> MarkAuthorizedAsync(Guid id, Guid leaseId, DateTime nowUtc, CancellationToken ct) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET
                status = 'Authorized', authorized_at_utc = COALESCE(authorized_at_utc, {nowUtc}),
                last_failure_code = NULL, last_failure_at_utc = NULL, updated_at_utc = {nowUtc}
            WHERE id = {id} AND lease_id = {leaseId} AND sales_invoice_id IS NOT NULL
            """,
            ct
        ) == 1;

    public Task RecordFailureAsync(Guid id, Guid leaseId, string failureCode, DateTime nowUtc, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET
                last_failure_code = {Truncate(failureCode)}, last_failure_at_utc = {nowUtc}, updated_at_utc = {nowUtc},
                status = CASE
                    WHEN sales_invoice_id IS NULL
                         AND NOT EXISTS (SELECT 1 FROM sales_invoices s WHERE s.financial_correlation_id = {id})
                    THEN 'Rejected' ELSE status END
            WHERE id = {id} AND lease_id = {leaseId} AND status <> 'Authorized'
            """,
            ct
        );

    public Task ReleaseLeaseAsync(Guid id, Guid leaseId, DateTime nowUtc, CancellationToken ct) =>
        _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET lease_id = NULL, lease_expires_at_utc = NULL
            WHERE id = {id} AND lease_id = {leaseId}
            """,
            ct
        );

    /// <summary>
    /// F5B2-01/03 — dentro de la transacción ambiente de <paramref name="db"/>: bloquea la fila de la correlación
    /// solo si sigue con este arrendamiento vigente, esta huella, en <c>Received</c> y sin borrador. El bloqueo
    /// se mantiene hasta confirmar, de modo que la reapertura de un rechazo, otra adquisición o un fallo esperan.
    /// </summary>
    internal static async Task<bool> TryLockForDraftAsync(
        ErpDbContext db, Guid id, Guid leaseId, string fingerprint, DateTime nowUtc, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations SET updated_at_utc = {nowUtc}
            WHERE id = {id} AND lease_id = {leaseId} AND lease_expires_at_utc >= {nowUtc}
              AND request_fingerprint = {fingerprint} AND status = 'Received' AND sales_invoice_id IS NULL
            """,
            ct
        ) == 1;

    /// <summary>
    /// F5B2-01/03 — en la misma transacción que insertó el borrador: lo marca en la correlación bloqueada. Como
    /// cambia columnas de la fila, toda sentencia que esperaba el bloqueo reevalúa su condición sobre la versión
    /// confirmada (<c>sales_invoice_id</c> asignado) y no puede reabrirla ni marcarla rechazada.
    /// </summary>
    internal static async Task<bool> BindLockedDraftAsync(ErpDbContext db, Guid id, Guid leaseId, DateTime nowUtc, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE financial_invoice_correlations c SET
                sales_invoice_id = s.id, status = 'DraftCreated', updated_at_utc = {nowUtc}
            FROM sales_invoices s
            WHERE c.id = {id} AND c.lease_id = {leaseId} AND c.sales_invoice_id IS NULL
              AND s.financial_correlation_id = c.id
            """,
            ct
        ) == 1;

    private static string Truncate(string value) => value.Length <= 200 ? value : value[..200];
}
