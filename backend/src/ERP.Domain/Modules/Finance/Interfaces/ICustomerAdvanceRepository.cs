using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;

namespace ERP.Domain.Modules.Finance.Interfaces;

/// <summary>Filtros opcionales del listado de anticipos.</summary>
public sealed record CustomerAdvanceSearchCriteria(
    Guid? CustomerId,
    CustomerAdvanceStatus? Status,
    Guid? BranchId
);

/// <summary>
/// ADR-052 — persistencia de <see cref="CustomerAdvance"/>. Toda lectura devuelve el agregado con su
/// libro completo y está acotada a tenant y empresa operativa (fuera de alcance → null). La sucursal
/// nunca filtra.
/// </summary>
public interface ICustomerAdvanceRepository
{
    Task<CustomerAdvance?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Bloquea la fila (<c>FOR UPDATE</c>) hasta el fin de la transacción ambiente y recarga bajo el
    /// lock: la decisión de saldo se toma solo con esta lectura. Requiere transacción abierta.
    /// </summary>
    Task<CustomerAdvance?> GetByIdForUpdateAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>
    /// B04 — bloquea (<c>FOR UPDATE</c>) varios anticipos de la empresa en Id ascendente, el mismo orden
    /// en toda transacción, y los recarga bajo el lock. Omite los que están fuera de alcance.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CustomerAdvance>> GetByIdsForUpdateAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default
    );

    /// <summary>
    /// B04 — aplicaciones directas a una factura y sus reversos, de la empresa, en orden de registro.
    /// </summary>
    Task<IReadOnlyList<CustomerAdvanceMovement>> ListInvoiceMovementsAsync(
        Guid tenantId,
        Guid salesInvoiceId,
        CancellationToken ct = default
    );

    /// <summary>
    /// B05 — Id del anticipo que originó una devolución de venta, de la empresa: relación persistida
    /// <c>SalesReturnId</c>, única por tenant y empresa
    /// (<c>uq_customer_advances_tenant_company_sales_return</c>). Null si no generó anticipo o está
    /// fuera de alcance. Solo lectura, sin tracking.
    /// </summary>
    Task<Guid?> FindIdBySalesReturnAsync(
        Guid tenantId,
        Guid salesReturnId,
        CancellationToken ct = default
    );

    /// <summary>Anticipo de la empresa que ya registró esta intención del cliente (replay).</summary>
    Task<CustomerAdvance?> GetByClientRequestIdAsync(
        Guid tenantId,
        Guid clientRequestId,
        CancellationToken ct = default
    );

    /// <summary>Página de la empresa, sin movimientos, del anticipo más reciente al más antiguo.</summary>
    Task<(IReadOnlyList<CustomerAdvance> Items, int Total)> SearchAsync(
        Guid tenantId,
        CustomerAdvanceSearchCriteria criteria,
        int page,
        int pageSize,
        CancellationToken ct = default
    );

    /// <summary>
    /// Anticipos <c>Confirmed</c> del cliente en la empresa con saldo disponible, sin movimientos ni
    /// tracking: base del saldo financiero y del utilizable del cliente.
    /// </summary>
    Task<IReadOnlyList<CustomerAdvance>> ListWithAvailableBalanceAsync(
        Guid tenantId,
        Guid customerId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Aplicaciones recibidas por una CxC y sus reversas, de la empresa, en orden de registro.
    /// </summary>
    Task<IReadOnlyList<CustomerAdvanceMovement>> ListReceivableMovementsAsync(
        Guid tenantId,
        Guid receivableId,
        CancellationToken ct = default
    );

    Task AddAsync(CustomerAdvance advance, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
