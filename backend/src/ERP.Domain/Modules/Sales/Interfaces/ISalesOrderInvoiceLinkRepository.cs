using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;

namespace ERP.Domain.Modules.Sales.Interfaces;

/// <summary>Vínculo con los datos documentales vigentes de su factura.</summary>
public sealed record SalesOrderLinkedInvoice(
    SalesOrderInvoiceLink Link,
    string InvoiceNumber,
    DateOnly IssueDate,
    SalesInvoiceStatus InvoiceStatus
);

/// <summary>Origen de una factura creada desde un pedido.</summary>
public sealed record SalesInvoiceOrderOrigin(SalesOrderInvoiceLink Link, string OrderNumber);

public sealed record SalesInvoiceCommercialLine(
    Guid? ItemId,
    string Description,
    Guid? WarehouseId,
    Guid? PackagingLevelId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    string VatCode
);

/// <summary>Datos comerciales registrados de una factura, en el orden de sus líneas.</summary>
public sealed record SalesInvoiceCommercialData(
    Guid BranchId,
    Guid CustomerId,
    Guid PaymentTermId,
    IReadOnlyList<SalesInvoiceCommercialLine> Lines
);

/// <summary>Todas las lecturas se acotan a tenant y empresa operativa (fail-closed).</summary>
public interface ISalesOrderInvoiceLinkRepository
{
    Task AddAsync(SalesOrderInvoiceLink link, CancellationToken ct = default);

    /// <summary>Historial de vínculos de los pedidos indicados, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<SalesOrderLinkedInvoice>> GetByOrdersAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken ct = default
    );

    /// <summary>Vínculo vigente del pedido, rastreado para poder cerrarlo.</summary>
    Task<SalesOrderInvoiceLink?> GetOpenByOrderAsync(
        Guid tenantId,
        Guid orderId,
        CancellationToken ct = default
    );

    /// <summary>Origen de la factura (vínculo vigente o cerrado), sin rastreo; null si es venta directa.</summary>
    Task<SalesInvoiceOrderOrigin?> GetByInvoiceAsync(
        Guid tenantId,
        Guid invoiceId,
        CancellationToken ct = default
    );

    /// <summary>Datos comerciales registrados, sin rastreo.</summary>
    Task<SalesInvoiceCommercialData?> GetCommercialDataAsync(
        Guid tenantId,
        Guid invoiceId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Exclusión mutua por factura que dura hasta liberar el objeto devuelto, aunque la operación
    /// protegida abra, confirme o revierta sus propias transacciones.
    /// </summary>
    Task<IAsyncDisposable> LockInvoiceAsync(Guid invoiceId, CancellationToken ct = default);

    /// <summary>La misma exclusión, atada a la transacción ya abierta por el llamador.</summary>
    Task LockInvoiceInTransactionAsync(Guid invoiceId, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
