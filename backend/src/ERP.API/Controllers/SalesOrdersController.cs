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
/// PEDIDOS-VENTA-V1 F1 (ADR-049) — Órdenes de Pedido en borrador: alta, edición, cancelación,
/// consultas e historial. Controller delgado: HTTP → MediatR → <c>Result</c>. Ningún permiso de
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
    private sealed class CanPrepareLinesAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var authorization =
                context.HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
            foreach (
                var key in new[] { SalesOrderPermissions.Create, SalesOrderPermissions.Update }
            )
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

    /// <summary>Lista los pedidos de la sucursal activa, del más reciente al más antiguo.</summary>
    /// <param name="search">Número, nombre o identificación del cliente.</param>
    /// <param name="status">Filtra por estado (<c>Draft</c> o <c>Cancelled</c>).</param>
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
        [FromQuery] SalesOrderStatus? status = null,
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
                    status,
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

    /// <summary>Busca productos y servicios para agregarlos a un pedido, con su precio resuelto.</summary>
    /// <remarks>
    /// Misma búsqueda, precios y disponibilidad que Ventas, sin costos. La disponibilidad es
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
        CancellationToken ct
    )
    {
        return this.ToOkOrBadRequest(
            await _mediator.Send(new GetSalesItemPricingQuery(itemId, customerId), ct)
        );
    }
}
