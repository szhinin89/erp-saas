using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;

namespace ERP.Domain.Modules.Sales.Interfaces;

public interface ISalesReturnRepository
{
    Task<SalesReturn?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken ct = default);

    Task<(IReadOnlyList<SalesReturn> Items, int Total)> GetPagedAsync(
        Guid tenantId,
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct = default
    );

    /// <summary>
    /// ADR-053 §15 — importes ya devueltos contra una línea de factura (cantidad, descuento, base e
    /// impuestos por código y tarifa), sumando exclusivamente devoluciones <c>Authorized</c> (excluye
    /// <c>Draft</c>/<c>Cancelled</c>). Saldo pendiente = importes de la línea original − este valor.
    /// </summary>
    Task<FiscalLineBalance> GetReturnedBalanceByInvoiceDetailAsync(
        Guid tenantId,
        Guid invoiceDetailId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Advisory lock transaccional por <c>(TenantId, SalesInvoiceId)</c> — serializa todas las
    /// devoluciones sobre la misma factura sin bloquear devoluciones de otras facturas. Se libera
    /// automáticamente al COMMIT/ROLLBACK de la transacción ambiente; nunca abre ni comitea una
    /// transacción propia. Mismo patrón que
    /// <c>IJournalEntryRepository.AcquireIdempotencyLockAsync</c> (Accounting), con un namespace
    /// de hash independiente para no colisionar con esas claves.
    /// </summary>
    Task AcquireReturnLockAsync(Guid tenantId, Guid salesInvoiceId, CancellationToken ct = default);

    /// <summary>
    /// ZH-SALES-CANCEL-AUTHORIZED-RETURN-RULE-01 — ¿la factura tiene alguna devolución
    /// <c>Authorized</c> dentro del alcance operativo? Insumo de
    /// <c>SalesInvoiceCancellationPolicy</c>; se consulta bajo el lock de la factura.
    /// </summary>
    Task<bool> ExistsAuthorizedBySalesInvoiceIdAsync(
        Guid tenantId,
        Guid salesInvoiceId,
        CancellationToken ct = default
    );

    /// <summary>
    /// R12 Fase A (ADR-036) — estado ACTUAL en BD de la devolución (escalar), filtrado por tenant y
    /// empresa; <c>null</c> si no existe en ese alcance. Con <paramref name="forUpdate"/> toma
    /// <c>SELECT … FOR UPDATE</c> sobre la fila: serializa el reclamo de envío de su Nota de Crédito.
    /// </summary>
    Task<SalesReturnStatus?> GetCurrentStatusAsync(
        Guid tenantId,
        Guid companyId,
        Guid id,
        bool forUpdate,
        CancellationToken ct = default
    );

    Task AddAsync(SalesReturn salesReturn, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
