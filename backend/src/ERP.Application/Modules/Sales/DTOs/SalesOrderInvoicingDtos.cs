using ERP.Application.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;

namespace ERP.Application.Modules.Sales.DTOs;

/// <summary>
/// Situación de facturación de un pedido, derivada del estado real de su factura. Un borrador nunca
/// se informa como facturado.
/// </summary>
/// <param name="State"><c>None</c>, <c>Draft</c>, <c>Invoiced</c> o <c>Annulled</c>.</param>
/// <param name="InvoiceId">Factura que origina el estado; null sin factura.</param>
/// <param name="InvoiceNumber">Referencia documental de esa factura.</param>
/// <param name="CanEdit">El pedido puede editarse.</param>
/// <param name="CanCancel">El pedido puede cancelarse.</param>
/// <param name="OperationalState">
/// Estado operativo único del pedido (<c>NotInvoiced</c>, <c>InvoicingInProgress</c>, <c>Invoiced</c>,
/// <c>Cancelled</c>), según <see cref="SalesOrderOperationalStates"/>; la interfaz solo lo presenta.
/// </param>
public sealed record SalesOrderBillingDto(
    string State,
    Guid? InvoiceId,
    string? InvoiceNumber,
    bool CanEdit,
    bool CanCancel,
    string OperationalState
)
{
    public const string None = "None";
    public const string Draft = "Draft";
    public const string Invoiced = "Invoiced";
    public const string Annulled = "Annulled";

    /// <param name="status">Estado del pedido.</param>
    /// <param name="links">Historial de vínculos del pedido, del más reciente al más antiguo.</param>
    public static SalesOrderBillingDto From(
        SalesOrderStatus status,
        IReadOnlyList<SalesOrderLinkedInvoice> links
    )
    {
        var current = links.FirstOrDefault(l => !l.Link.IsReleased);
        var state = current?.InvoiceStatus switch
        {
            SalesInvoiceStatus.Draft => Draft,
            SalesInvoiceStatus.Authorized => Invoiced,
            SalesInvoiceStatus.Cancelled => Annulled,
            _ => None,
        };
        var editable = status == SalesOrderStatus.Draft && state is None or Annulled;
        // Un pedido con una factura que llegó a autorizarse (vigente o anulada) no se cancela.
        var cancellable = status == SalesOrderStatus.Draft && state == None;
        return new(
            state,
            current?.Link.InvoiceId,
            current?.InvoiceNumber,
            editable,
            cancellable,
            SalesOrderOperationalStates.Of(status, current?.InvoiceStatus).ToString()
        );
    }
}

/// <summary>Un vínculo del historial pedido–factura.</summary>
/// <param name="InvoiceId">Factura relacionada.</param>
/// <param name="InvoiceNumber">Referencia documental.</param>
/// <param name="IssueDate">Fecha de emisión registrada.</param>
/// <param name="InvoiceStatus"><c>Draft</c>, <c>Authorized</c> o <c>Cancelled</c>.</param>
/// <param name="LinkState"><c>Active</c>, <c>Released</c> o <c>InvoiceCancelled</c>.</param>
/// <param name="LinkedAtUtc">Creación del vínculo.</param>
/// <param name="ClosedAtUtc">Cierre del vínculo, si ocurrió.</param>
/// <param name="CloseReason">Motivo del cierre.</param>
public sealed record SalesOrderInvoiceLinkDto(
    Guid InvoiceId,
    string InvoiceNumber,
    DateOnly IssueDate,
    string InvoiceStatus,
    string LinkState,
    DateTime LinkedAtUtc,
    DateTime? ClosedAtUtc,
    string? CloseReason
)
{
    public const string Active = "Active";

    public static SalesOrderInvoiceLinkDto From(SalesOrderLinkedInvoice linked) =>
        new(
            linked.Link.InvoiceId,
            linked.InvoiceNumber,
            linked.IssueDate,
            linked.InvoiceStatus.ToString(),
            linked.Link.Closure?.ToString()
                ?? (
                    linked.InvoiceStatus == SalesInvoiceStatus.Cancelled
                        ? nameof(SalesOrderInvoiceLinkClosure.InvoiceCancelled)
                        : Active
                ),
            linked.Link.LinkedAt,
            linked.Link.ClosedAt,
            linked.Link.CloseReason
        );
}

public sealed record SalesOrderInvoicesDto(
    SalesOrderBillingDto Billing,
    IReadOnlyList<SalesOrderInvoiceLinkDto> Links
);

/// <summary>Origen de una factura creada desde un pedido.</summary>
/// <param name="OrderId">Pedido de origen.</param>
/// <param name="OrderNumber">Número del pedido.</param>
/// <param name="Released">El borrador fue liberado: no puede modificarse ni autorizarse.</param>
public sealed record SalesInvoiceOrderOriginDto(Guid OrderId, string OrderNumber, bool Released);

/// <summary>Comparación previa a crear la factura (DT-2). No guarda nada.</summary>
/// <param name="OrderTotals">Valores registrados en el pedido.</param>
/// <param name="CurrentTotals">Cálculo con la configuración vigente.</param>
/// <param name="HasDifferences">Exige confirmación expresa.</param>
/// <param name="ConfirmationToken">Se envía al crear para confirmar exactamente estos valores.</param>
public sealed record SalesOrderInvoicePreviewDto(
    SalesOrderTotals OrderTotals,
    SalesOrderTotals CurrentTotals,
    bool HasDifferences,
    string ConfirmationToken
);

/// <param name="InvoiceId">Borrador de factura para abrir en Facturación.</param>
/// <param name="Reused">Ya existía un borrador vigente y no se creó otro.</param>
public sealed record SalesOrderInvoiceCreatedDto(Guid InvoiceId, bool Reused);

public sealed record SalesOrderStockLineInput(
    Guid ItemId,
    Guid? WarehouseId,
    Guid? PackagingLevelId = null
);

/// <summary>Existencia informativa de una línea. No reserva ni bloquea el pedido.</summary>
/// <param name="Status">
/// <c>Available</c>; <c>NotTracked</c> (servicio o ítem sin inventario); <c>Unavailable</c> (no se
/// pudo determinar: nunca equivale a cero).
/// </param>
/// <param name="Quantity">Disponible en la presentación consultada, redondeado hacia abajo.</param>
/// <param name="UomCode">Unidad de la presentación.</param>
/// <param name="BaseQuantity">Disponible en unidad base.</param>
/// <param name="BaseUomCode">Unidad base.</param>
public sealed record SalesOrderStockLineDto(
    string Status,
    decimal? Quantity,
    string? UomCode,
    ExactDecimal? BaseQuantity,
    string? BaseUomCode
)
{
    public const string Available = "Available";
    public const string NotTracked = "NotTracked";
    public const string Unavailable = "Unavailable";

    public static SalesOrderStockLineDto Without(string status) =>
        new(status, null, null, null, null);
}
