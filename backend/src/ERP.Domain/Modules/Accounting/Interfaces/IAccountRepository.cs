using ERP.Domain.Modules.Accounting.Entities;

namespace ERP.Domain.Modules.Accounting.Interfaces;

public interface IAccountRepository
{
    Task<Account?> GetByIdAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>Lectura autoritativa sin tracking para validar configuración bajo el lock del plan.</summary>
    Task<Account?> GetByIdForValidationAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>
    /// P0-02 Fase 8 — bloqueo real <c>SELECT ... FOR SHARE</c> sobre la fila (§6.4quater paso 5),
    /// adquirido dentro de la transacción ambiente ya abierta por <c>RegisterSupplierCreditRefundUseCases</c>.
    /// Se libera automáticamente al COMMIT/ROLLBACK — nunca abre transacción propia.
    /// </summary>
    Task<Account?> GetByIdForShareAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        CancellationToken ct = default
    );

    Task<IReadOnlyList<Account>> GetByCompanyAsync(
        Guid tenantId,
        Guid companyId,
        CancellationToken ct = default
    );

    /// <summary>Búsqueda por la clave única (CompanyId, Code) — ver uq_accounts_company_code.</summary>
    Task<Account?> FindByCodeAsync(
        Guid tenantId,
        Guid companyId,
        string code,
        CancellationToken ct = default
    );

    /// <summary>
    /// ACCOUNTING-CHART-INTEGRITY-01 — lock exclusivo del Plan de Cuentas de la Company
    /// (<c>pg_advisory_xact_lock</c>, misma clave para crear, editar, activar y desactivar
    /// cuentas). Exige la transacción ambiente: se libera al COMMIT/ROLLBACK y nunca abre una propia.
    /// Debe adquirirse antes de leer las cuentas y referencias que se validan.
    /// </summary>
    Task AcquireChartLockAsync(Guid companyId, CancellationToken ct = default);

    Task AddAsync(Account account, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
