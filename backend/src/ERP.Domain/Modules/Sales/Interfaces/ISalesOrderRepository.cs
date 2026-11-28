using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;

namespace ERP.Domain.Modules.Sales.Interfaces;

public sealed record SalesOrderSearchCriteria(
    Guid BranchId,
    string? Search,
    SalesOrderStatus? Status,
    Guid? CustomerId,
    DateOnly? FromDate,
    DateOnly? ToDate
);

/// <summary>Todas las lecturas se acotan a tenant y empresa operativa (fail-closed).</summary>
public interface ISalesOrderRepository
{
    /// <summary>Pedido con sus líneas; null si no pertenece a la sucursal indicada.</summary>
    Task<SalesOrder?> GetByIdAsync(
        Guid tenantId,
        Guid branchId,
        Guid id,
        CancellationToken ct = default
    );

    /// <summary>Pedido registrado con esa intención en el tenant, de cualquier empresa o sucursal.</summary>
    Task<SalesOrder?> GetByClientRequestIdAsync(
        Guid tenantId,
        Guid clientRequestId,
        CancellationToken ct = default
    );

    Task<(IReadOnlyList<SalesOrder> Items, int Total)> SearchAsync(
        Guid tenantId,
        SalesOrderSearchCriteria criteria,
        int page,
        int pageSize,
        CancellationToken ct = default
    );

    Task AddAsync(SalesOrder order, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
