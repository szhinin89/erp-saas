using ERP.API.Authorization;
using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Modules.Sales.UseCases.GetSalesItemPricing;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Sales.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ERP.API.Controllers;

/// <summary>
/// PEDIDOS-VENTA-V1 (ADR-049) — Órdenes de Pedido: alta, edición, cancelación, consultas,
/// historial, stock informativo y su factura. Controller delgado: HTTP → MediatR → <c>Result</c>. Ningún permiso de
/// Facturación concede estas operaciones. Sin <c>[AppFeature]</c>: la navegación es la del Kernel.
/// </summary>
[ApiController]
[Route("api/v1/sales/orders")]
[Authorize]
[Produces("application/json")]
public sealed class SalesOrdersController : ControllerBase
{
    private readonly IMediator _mediator;

    public SalesOrdersController(IMediator mediator) => _mediator = mediator;

    /// <summary>
    /// Las consultas para preparar líneas sirven al alta y a la edición: basta
    /// <c>sales.orders.create</c> o <c>sales.orders.update</c>, evaluados con sus políticas
    /// oficiales. Corre en la fase de autorización, antes de leer el cuerpo de la solicitud.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    private class AnyOrderPermissionAttribute(params string[] keys)
        : Attribute,
            IAsyncAuthorizationFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var authorization =
                context.HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
            foreach (var key in keys)
            {
                var policy = $"{PermissionPolicyProvider.Prefix}{key}";
                var result = await authorization.AuthorizeAsync(
                    context.HttpContext.User,
                    resource: context.HttpContext,
                    policy
                );
                if (result.Succeeded)
                    return;
            }
            context.Result = new ForbidResult();
        }
    }

    private sealed class CanPrepareLinesAttribute()
        : AnyOrderPermissionAttribute(SalesOrderPermissions.Create, SalesOrderPermissions.Update);

    private sealed class CanViewOrPrepareAttribute()
        : AnyOrderPermissionAttribute(
            SalesOrderPermissions.View,
            SalesOrderPermissions.Create,
            SalesOrderPermissions.Update
        );

    /// <summary>Lista los pedidos de la sucursal activa, del más reciente al más antiguo.</summary>
    /// <param name="search">Número, nombre o identificación del cliente.</param>
    /// <param name="state">
    /// Filtra por estado operativo: <c>NotInvoiced</c>, <c>InvoicingInProgress</c>, <c>Invoiced</c> o
    /// <c>Cancelled</c> (derivado del pedido y de su factura vigente).
    /// </param>
    /// <param name="customerId">Filtra por cliente.</param>
    /// <param name="fromDate">Fecha del pedido desde (<c>YYYY-MM-DD</c>).</param>
    /// <param name="toDate">Fecha del pedido hasta (<c>YYYY-MM-DD</c>).</param>
    /// <param name="page">Página (base 1; por defecto 1).</param>
    /// <param name="pageSize">Tamaño de página (1–100; por defecto 25).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Página de pedidos con el total.</response>
    /// <response code="422">Paginación o filtro fuera de rango.</response>
    [HttpGet]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.View}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderListResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetList(
        [FromQuery] string? search = null,
        [FromQuery] SalesOrderOperationalState? state = null,
        [FromQuery] Guid? customerId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new GetSalesOrderListQuery(
                    search,
                    state,
                    customerId,
                    fromDate,
                    toDate,
                    page,
                    pageSize
                ),
                ct
            ),
            "OK"
        );

    /// <summary>Obtiene un pedido con sus líneas.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Pedido encontrado.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.View}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        this.ToOkOrNotFound(await _mediator.Send(new GetSalesOrderByIdQuery(id), ct));

    /// <summary>Historial de cambios del pedido, del más reciente al más antiguo.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Eventos con usuario, instante, motivo y valores anteriores y nuevos.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.View}")]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<SalesOrderHistoryEntryDto>>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetHistory(Guid id, CancellationToken ct) =>
        this.ToOkOrNotFound(await _mediator.Send(new GetSalesOrderHistoryQuery(id), ct));

    /// <summary>Crea un pedido en borrador y le asigna su número interno.</summary>
    /// <remarks>
    /// Valida cliente, condición de pago, ítems, presentaciones, bodegas, precios y descuentos con
    /// las mismas reglas del borrador de venta. No reserva existencias ni crea factura, cuenta por
    /// cobrar, movimientos de caja o inventario, asientos ni comprobantes. Idempotente por
    /// <c>clientRequestId</c> (obligatorio, estable en reintentos): con los mismos datos devuelve el
    /// pedido ya creado; con datos distintos responde 409.
    /// </remarks>
    /// <param name="command">Cabecera, líneas e identificador de idempotencia.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="201">Pedido creado (o el equivalente previo en un reintento).</response>
    /// <response code="404">El cliente no existe.</response>
    /// <response code="409">El <c>clientRequestId</c> ya se usó con datos distintos.</response>
    /// <response code="422">Datos inválidos o regla comercial incumplida.</response>
    [HttpPost]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.Create}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(
        [FromBody] CreateSalesOrderCommand command,
        CancellationToken ct
    ) => this.ToCreatedOrBadRequest(await _mediator.Send(command, ct));

    /// <summary>Cuerpo de <see cref="Update"/>.</summary>
    /// <param name="RowVersion">Versión leída del pedido.</param>
    /// <param name="OrderDate">Fecha de negocio del pedido.</param>
    /// <param name="CustomerId">Cliente.</param>
    /// <param name="Lines">Líneas completas; las existentes conservan su <c>id</c>.</param>
    /// <param name="PaymentTermId">Condición de pago; si se omite se usa la del cliente.</param>
    /// <param name="Notes">Observaciones.</param>
    public sealed record UpdateRequest(
        uint RowVersion,
        DateOnly OrderDate,
        Guid CustomerId,
        IReadOnlyList<SalesOrderLineInput> Lines,
        Guid? PaymentTermId = null,
        string? Notes = null
    );

    /// <summary>Edita un pedido en borrador.</summary>
    /// <remarks>Vuelve a validar las reglas comerciales vigentes sobre todas las líneas.</remarks>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="request">Contenido completo y versión leída.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Pedido actualizado.</response>
    /// <response code="404">El pedido o el cliente no existen.</response>
    /// <response code="409">El pedido cambió desde que se leyó.</response>
    /// <response code="422">El pedido no está en borrador, datos inválidos o regla incumplida.</response>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.Update}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new UpdateSalesOrderCommand(
                    id,
                    request.RowVersion,
                    request.OrderDate,
                    request.CustomerId,
                    request.Lines,
                    request.PaymentTermId,
                    request.Notes
                ),
                ct
            )
        );

    /// <summary>Cuerpo de <see cref="Cancel"/>.</summary>
    /// <param name="RowVersion">Versión leída del pedido.</param>
    /// <param name="Reason">Motivo; obligatorio, máximo 500 caracteres.</param>
    public sealed record CancelRequest(uint RowVersion, string Reason);

    /// <summary>Cancela un pedido en borrador; el documento y su historial se conservan.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="request">Motivo y versión leída.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Pedido cancelado.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    /// <response code="409">El pedido cambió desde que se leyó.</response>
    /// <response code="422">Falta el motivo o el pedido no está en borrador.</response>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.Update}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Cancel(
        Guid id,
        [FromBody] CancelRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new CancelSalesOrderCommand(id, request.RowVersion, request.Reason),
                ct
            )
        );

    /// <summary>Existencia informativa de las líneas en su bodega y presentación.</summary>
    /// <remarks>
    /// Disponible = existencia menos reservado, de bodegas de la sucursal activa. No reserva ni
    /// bloquea. <c>Unavailable</c> significa que no se pudo determinar y nunca equivale a cero.
    /// </remarks>
    /// <param name="query">Ítem, bodega y presentación por línea (máximo 200).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Existencia por línea, en el orden enviado.</response>
    /// <response code="422">Datos inválidos o bodega ajena a la sucursal activa.</response>
    [HttpPost("stock")]
    [Authorize(Policy = "Session")]
    [CanViewOrPrepare]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<SalesOrderStockLineDto>>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetStock(
        [FromBody] GetSalesOrderStockQuery query,
        CancellationToken ct
    ) => this.ToOkOrBadRequest(await _mediator.Send(query, ct), "OK");

    /// <summary>Facturas relacionadas con el pedido y su situación de facturación.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Situación actual e historial de vínculos, sin importes.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    [HttpGet("{id:guid}/invoices")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.View}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderInvoicesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetInvoices(Guid id, CancellationToken ct) =>
        this.ToOkOrNotFound(await _mediator.Send(new GetSalesOrderInvoicesQuery(id), ct));

    /// <summary>Pedido que originó una factura.</summary>
    /// <remarks>Consulta propia de Facturación: exige <c>sales.view</c>.</remarks>
    /// <param name="invoiceId">Factura de venta.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Origen de la factura; sin datos si es una venta directa.</response>
    [HttpGet("by-invoice/{invoiceId:guid}")]
    [Authorize(Policy = $"perm:{SalesPermissions.View}")]
    [ProducesResponseType(
        typeof(ApiResponse<SalesInvoiceOrderOriginDto>),
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetByInvoice(Guid invoiceId, CancellationToken ct) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(new GetSalesInvoiceOrderOriginQuery(invoiceId), ct),
            "OK"
        );

    /// <summary>Compara el pedido con la factura que se generaría, sin guardar nada.</summary>
    /// <remarks>Exige <c>sales.orders.invoice</c> y <c>sales.create</c>.</remarks>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Totales del pedido, totales vigentes y si requieren confirmación.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    /// <response code="422">El pedido no es facturable o las reglas vigentes rechazan sus datos.</response>
    [HttpPost("{id:guid}/invoice-preview")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.Invoice}")]
    [Authorize(Policy = $"perm:{SalesPermissions.Create}")]
    [ProducesResponseType(
        typeof(ApiResponse<SalesOrderInvoicePreviewDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PreviewInvoice(Guid id, CancellationToken ct) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(new PreviewSalesOrderInvoiceQuery(id), ct),
            "OK"
        );

    /// <summary>Cuerpo de <see cref="CreateInvoice"/>.</summary>
    /// <param name="ConfirmationToken">Valores confirmados en la comparación previa.</param>
    public sealed record CreateInvoiceRequest(string? ConfirmationToken = null);

    /// <summary>Crea el borrador de factura del pedido completo o devuelve el vigente.</summary>
    /// <remarks>
    /// Usa el borrador oficial de Facturación (requiere turno de caja abierto) con sus validaciones.
    /// Idempotente por pedido: mientras exista un borrador vigente se devuelve ese. No autoriza ni
    /// produce inventario, caja, cuentas por cobrar ni contabilidad. Exige
    /// <c>sales.orders.invoice</c> y <c>sales.create</c>.
    /// </remarks>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="request">Confirmación de diferencias, cuando corresponda.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Borrador creado o reutilizado.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    /// <response code="422">Pedido no facturable, ya facturado, diferencias sin confirmar o regla de Facturación.</response>
    [HttpPost("{id:guid}/invoice")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.Invoice}")]
    [Authorize(Policy = $"perm:{SalesPermissions.Create}")]
    [ProducesResponseType(
        typeof(ApiResponse<SalesOrderInvoiceCreatedDto>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateInvoice(
        Guid id,
        [FromBody] CreateInvoiceRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new CreateSalesOrderInvoiceCommand(id, request.ConfirmationToken),
                ct
            )
        );

    /// <summary>Cuerpo de <see cref="ReleaseInvoice"/>.</summary>
    /// <param name="Reason">Motivo; obligatorio, máximo 500 caracteres.</param>
    public sealed record ReleaseInvoiceRequest(string Reason);

    /// <summary>Libera el borrador de factura de un pedido.</summary>
    /// <remarks>
    /// Irreversible: el borrador se conserva y no puede modificarse ni autorizarse; el pedido vuelve
    /// a poder editarse y facturarse. Exige <c>sales.orders.selection.release</c>.
    /// </remarks>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="invoiceId">Borrador vigente del pedido.</param>
    /// <param name="request">Motivo.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Vínculo liberado.</response>
    /// <response code="404">El pedido no existe en la sucursal activa.</response>
    /// <response code="422">Falta el motivo, el vínculo no está vigente o la factura no es borrador.</response>
    [HttpPost("{id:guid}/invoices/{invoiceId:guid}/release")]
    [Authorize(Policy = $"perm:{SalesOrderPermissions.ReleaseSelection}")]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderInvoicesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReleaseInvoice(
        Guid id,
        Guid invoiceId,
        [FromBody] ReleaseInvoiceRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new ReleaseSalesOrderInvoiceCommand(id, invoiceId, request.Reason),
                ct
            )
        );

    /// <summary>Busca productos y servicios para agregarlos a un pedido, con su precio resuelto.</summary>
    /// <remarks>
    /// Misma búsqueda, precios (también <c>presentationPrice</c>) y disponibilidad que Ventas, sin costos. La disponibilidad es
    /// informativa: no reserva existencias. Con menos de 2 caracteres responde una lista vacía.
    /// Exige <c>sales.orders.create</c> o <c>sales.orders.update</c>; sin ninguno responde 403.
    /// </remarks>
    /// <param name="q">Texto de búsqueda (mínimo 2 caracteres).</param>
    /// <param name="warehouseId">Bodega opcional para consultar existencias; de la sucursal activa.</param>
    /// <param name="pageSize">Máximo de resultados; se limita a 1–20.</param>
    /// <param name="customerId">Cliente opcional para resolver su lista de precios.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Ítems encontrados (posiblemente vacío).</response>
    /// <response code="422">La bodega no pertenece a la sucursal activa o no se pudo resolver el precio.</response>
    [HttpGet("item-search")]
    [Authorize(Policy = "Session")]
    [CanPrepareLines]
    [ProducesResponseType(
        typeof(ApiResponse<IReadOnlyList<SalesOrderItemSearchResultDto>>),
        StatusCodes.Status200OK
    )]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> SearchItems(
        [FromQuery] string? q,
        [FromQuery] Guid? warehouseId,
        [FromQuery] int pageSize = 10,
        [FromQuery] Guid? customerId = null,
        CancellationToken ct = default
    )
    {
        return this.ToOkOrBadRequest(
            await _mediator.Send(
                new SearchSalesOrderItemsQuery(
                    q ?? string.Empty,
                    warehouseId,
                    pageSize,
                    customerId
                ),
                ct
            ),
            "OK"
        );
    }

    /// <summary>Calcula importes e impuestos de las líneas sin guardar el pedido.</summary>
    /// <remarks>
    /// Mismas reglas del guardado (precios, descuentos, presentaciones, precisión e impuestos de la
    /// factura). No guarda, no numera y no produce efectos. La bodega no interviene. Exige
    /// <c>sales.orders.create</c> o <c>sales.orders.update</c>; sin ninguno responde 403.
    /// </remarks>
    /// <param name="query">Cliente opcional y líneas a calcular.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Importes por línea, en el orden enviado, y totales.</response>
    /// <response code="422">Datos inválidos, regla comercial incumplida o impuesto no disponible.</response>
    [HttpPost("calculate")]
    [Authorize(Policy = "Session")]
    [CanPrepareLines]
    [ProducesResponseType(typeof(ApiResponse<SalesOrderCalculationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Calculate(
        [FromBody] CalculateSalesOrderQuery query,
        CancellationToken ct
    )
    {
        return this.ToOkOrBadRequest(await _mediator.Send(query, ct), "OK");
    }

    /// <summary>Precio e impuestos oficiales de un ítem para una línea de pedido.</summary>
    /// <remarks>
    /// Exige <c>sales.orders.create</c> o <c>sales.orders.update</c>; sin ninguno responde 403.
    /// </remarks>
    /// <param name="itemId">Id del ítem.</param>
    /// <param name="customerId">Cliente opcional para resolver su lista de precios.</param>
    /// <param name="packagingLevelId">Presentación de la línea (opcional; sin ella, unidad base): su precio llega en <c>presentationUnitPrice</c> (ADR-053 §21).</param>
    /// <param name="sourceUnitPrice">Precio unitario de origen (opcional, no negativo) que se convierte a la presentación de la línea en lugar del precio resuelto por la lista; está expresado en <c>sourcePackagingLevelId</c>.</param>
    /// <param name="sourcePackagingLevelId">Presentación en la que está expresado <c>sourceUnitPrice</c> (opcional; sin ella, unidad base). Solo se usa junto con <c>sourceUnitPrice</c>.</param>
    /// <param name="sourcePriceIsAutomatic">Indica que <c>sourceUnitPrice</c> es el precio propuesto por el servidor, sin editar (opcional; por defecto, no). Si alguna de las dos presentaciones tiene precio propio, se propone el precio vigente de la presentación de la línea; en otro caso se convierte igual que un precio manual.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <response code="200">Precio, impuestos referenciales y descuento máximo del ítem.</response>
    /// <response code="404">El ítem no existe.</response>
    /// <response code="422">El ítem no está habilitado para venta o no se pudo resolver su precio.</response>
    [HttpGet("items/{itemId:guid}/pricing")]
    [Authorize(Policy = "Session")]
    [CanPrepareLines]
    [ProducesResponseType(typeof(ApiResponse<SalesItemPricingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetItemPricing(
        Guid itemId,
        [FromQuery] Guid? customerId,
        [FromQuery] Guid? packagingLevelId,
        [FromQuery] decimal? sourceUnitPrice,
        [FromQuery] Guid? sourcePackagingLevelId,
        [FromQuery] bool sourcePriceIsAutomatic = false,
        CancellationToken ct = default
    )
    {
        return this.ToOkOrBadRequest(
            await _mediator.Send(new GetSalesItemPricingQuery(itemId, customerId, packagingLevelId, sourceUnitPrice, sourcePackagingLevelId, sourcePriceIsAutomatic), ct)
        );
    }
}
