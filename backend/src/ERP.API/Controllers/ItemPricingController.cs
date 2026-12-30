using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.Application.Modules.Items.UseCases.Profitability;
using ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation;
using ERP.Application.Modules.Pricing.UseCases.PriceListItems;
using ERP.Application.Modules.Pricing.UseCases.PricingRules;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Kernel.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ERP.API.Controllers;

// Split out of ItemsController (B-controller max-lines) — mismo Route base, mismos
// endpoints, mismos permisos. Ver ItemsController.cs para el resto del recurso Items.
[ApiController]
[Route("api/v1/items")]
[Authorize]
[Produces("application/json")]
public sealed class ItemPricingController : ControllerBase
{
    private readonly IMediator _mediator;

    public ItemPricingController(IMediator mediator) => _mediator = mediator;

    // ══════════════════════════════════════════════════════════════════════
    // PROFITABILITY & PRICE SIMULATION
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Calcula la rentabilidad de un ítem.
    /// </summary>
    /// <remarks>
    /// Consulta de solo lectura con el costo y el precio de venta vigentes del ítem.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Rentabilidad del ítem.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    [HttpGet("{id:guid}/profitability")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<ItemProfitabilityDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfitability(Guid id, CancellationToken ct) =>
        this.ToOkOrBadRequest(await _mediator.Send(new GetItemProfitabilityQuery(id), ct));

    /// <summary>
    /// Simula un nuevo precio de venta para un ítem.
    /// </summary>
    /// <remarks>
    /// Consulta de solo lectura: calcula el efecto del precio indicado y no guarda nada.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="request">Nuevo precio de venta a simular.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Resultado de la simulación.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    [HttpPost("{id:guid}/simulate-price")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<PriceSimulationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SimulatePrice(
        Guid id,
        [FromBody] SimulatePriceRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(new SimulateItemPricingQuery(id, request.NewPvp), ct)
        );

    /// <summary>
    /// Simula el precio de un ítem en todas sus listas de precio vigentes.
    /// </summary>
    /// <remarks>
    /// Simulación contra todas las listas de precio activas y vigentes del ítem. Los valores enviados como
    /// <c>baseSalePrice</c>, <c>maxDiscountPercent</c> y <c>exceptionPreview</c> son del tipo «qué pasaría si»
    /// (formulario no guardado); sin ellos usa el valor persistido. Nada de lo calculado se guarda.
    /// <c>clearMaxDiscountPercent</c> en <c>true</c> simula sin descuento máximo del producto aunque tenga uno
    /// guardado; junto con <c>maxDiscountPercent</c> responde 422.
    ///
    /// Con <c>presentation</c>, cada fila incluye además el precio de esa presentación completa (normal y con el
    /// descuento indicado), sus impuestos y total oficiales de factura, el costo y la rentabilidad; y se antepone
    /// una fila sin lista (<c>priceListId</c> null) con el precio que rige cuando ninguna lista aplica. En ese caso
    /// las filas de listas exigen además <c>pricing.view</c>: sin él se devuelve solo la fila sin lista, y enviar
    /// <c>exceptionPreview</c> o <c>presentation.listPrices</c> responde 403.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="request">Valores opcionales a simular en lugar de los persistidos.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Simulación por lista de precio.</response>
    /// <response code="403">Valores de listas enviados con <c>presentation</c> sin permiso para ver precios.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    /// <response code="422">Valores a simular inválidos.</response>
    [HttpPost("{id:guid}/pricing-simulation")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ItemPricingSimulationRowDto>>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetPricingSimulation(
        Guid id,
        [FromBody] PricingSimulationRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new GetItemPricingSimulationQuery(
                    id,
                    request.BaseSalePrice,
                    request.MaxDiscountPercent,
                    request.ExceptionPreview,
                    request.Presentation,
                    request.ClearMaxDiscountPercent
                ),
                ct
            ),
            "OK"
        );

    /// <summary>
    /// Simula el precio de un ítem que aún no existe.
    /// </summary>
    /// <remarks>
    /// Misma simulación que la del ítem, para el formulario de creación: sin ítem no hay reglas por ítem ni
    /// asignaciones, solo las reglas generales de cada lista de precio. <c>baseSalePrice</c> es obligatorio porque
    /// no hay un ítem persistido del que heredarlo. Nada se guarda. Con <c>presentation</c> admite una presentación
    /// aún no guardada (<c>conversionFactor</c>) y exige <c>presentation.taxes</c>; el costo se informa como null.
    /// Las listas exigen además <c>pricing.view</c>, igual que en la simulación del ítem.
    /// </remarks>
    /// <param name="request">Precio base y demás valores a simular.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Simulación por lista de precio.</response>
    /// <response code="403">Valores de listas enviados con <c>presentation</c> sin permiso para ver precios.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    /// <response code="422">Valores a simular inválidos.</response>
    [HttpPost("pricing-simulation-preview")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsCreate}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ItemPricingSimulationRowDto>>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetPricingSimulationPreview(
        [FromBody] PricingSimulationRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new GetItemPricingSimulationQuery(
                    null,
                    request.BaseSalePrice,
                    request.MaxDiscountPercent,
                    request.ExceptionPreview,
                    request.Presentation,
                    request.ClearMaxDiscountPercent
                ),
                ct
            ),
            "OK"
        );

    /// <summary>
    /// Consulta el precio general de varias presentaciones de un ítem.
    /// </summary>
    /// <remarks>
    /// Una sola consulta de lectura para el precio sin impuestos que rige en cada presentación cuando ninguna lista
    /// aplica: su precio general activo o, sin él, el precio base por su cantidad. No incluye impuestos, costo ni
    /// rentabilidad (ver <c>pricing-simulation</c>). <c>baseSalePrice</c> simula un precio base aún no guardado.
    /// Cada resultado se identifica en <c>key</c> con el id de la presentación.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="request">Presentaciones guardadas y precio base en edición.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Precio general por presentación.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    /// <response code="422">Presentación ajena o inactiva, o ítem sin precio base.</response>
    [HttpPost("{id:guid}/general-presentation-prices")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<GeneralPresentationPriceDto>>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetGeneralPresentationPrices(
        Guid id,
        [FromBody] GeneralPresentationPricesRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new GetGeneralPresentationPricesQuery(id, request.PackagingLevelIds, request.BaseSalePrice),
                ct
            ),
            "OK"
        );

    /// <summary>
    /// Consulta el precio general de las presentaciones de un ítem que aún no existe.
    /// </summary>
    /// <remarks>
    /// Misma consulta que la del ítem, para el formulario de creación: cada presentación se describe con su cantidad
    /// base y su precio propio, y se identifica con una clave temporal que se devuelve en <c>key</c>. Nada se guarda.
    /// </remarks>
    /// <param name="query">Precio base y presentaciones del formulario.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Precio general por presentación.</response>
    /// <response code="422">Cantidades, precios o claves inválidos.</response>
    [HttpPost("general-presentation-prices-preview")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsCreate}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<GeneralPresentationPriceDto>>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PreviewGeneralPresentationPrices(
        [FromBody] PreviewGeneralPresentationPricesQuery query,
        CancellationToken ct
    ) => this.ToOkOrBadRequest(await _mediator.Send(query, ct), "OK");

    /// <summary>
    /// Cotiza el precio de venta oficial de una unidad para una o varias líneas (ADR-053).
    /// </summary>
    /// <remarks>
    /// Cada línea, desde el precio sin impuestos o desde un precio final objetivo, con la misma
    /// configuración tributaria y el mismo motor de cálculo que la factura. Indica si el precio final
    /// objetivo no es representable con la precisión de precios de la empresa. Nada se guarda.
    /// </remarks>
    /// <param name="query">Líneas: ítem (opcional), código IVA y precio sin impuestos o precio final objetivo.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Precio sin impuestos, impuestos y precio final oficial de una unidad.</response>
    /// <response code="404">El ítem indicado no existe o no es visible para la empresa activa.</response>
    /// <response code="422">Datos inválidos o configuración tributaria no resoluble.</response>
    [HttpPost("sale-price-quote")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SaleUnitPriceQuoteDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> QuoteSalePrice(
        [FromBody] QuoteSaleUnitPriceQuery query,
        CancellationToken ct
    ) => this.ToOkOrBadRequest(await _mediator.Send(query, ct), "OK");

    // ══════════════════════════════════════════════════════════════════════
    // PRICE LISTS (asignación administrativa — no crea reglas ni precios)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Lista las listas de precio asignadas a un ítem.
    /// </summary>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="cancellationToken">Token de cancelación de la solicitud.</param>
    /// <response code="200">Listas de precio del ítem.</response>
    [HttpGet("{id:guid}/price-lists")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<Guid>>), 200)]
    public async Task<IActionResult> GetPriceLists(Guid id, CancellationToken cancellationToken) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(new GetItemPriceListsQuery(id), cancellationToken),
            "OK"
        );

    /// <summary>
    /// Asigna las listas de precio de un ítem.
    /// </summary>
    /// <remarks>
    /// El conjunto de identificadores enviado define las listas de precio del ítem. Al retirarlo de una lista se
    /// desactivan su regla y los precios de sus presentaciones en ella; volver a asignarlo no los reactiva.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="request">Ids de las listas de precio a asignar.</param>
    /// <param name="cancellationToken">Token de cancelación de la solicitud.</param>
    /// <response code="200">Listas de precio del ítem actualizadas.</response>
    /// <response code="404">El recurso indicado no existe o no es visible para la empresa activa.</response>
    [HttpPut("{id:guid}/price-lists")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsEdit}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<Guid>>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetPriceLists(
        Guid id,
        [FromBody] SetItemPriceListsRequest request,
        CancellationToken cancellationToken
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new SetItemPriceListsCommand(id, request.PriceListIds),
                cancellationToken
            )
        );
}

// ── Request body types ─────────────────────────────────────────────────────

public record SimulatePriceRequest(decimal NewPvp);

/// <summary>Valores de un formulario no guardado; los omitidos toman el persistido del ítem.</summary>
/// <param name="BaseSalePrice">Precio base sin impuestos.</param>
/// <param name="MaxDiscountPercent">Descuento máximo del producto, entre 0 y 100.</param>
/// <param name="ExceptionPreview">Regla de lista en edición.</param>
/// <param name="Presentation">Presentación a simular.</param>
/// <param name="ClearMaxDiscountPercent">
/// Simula sin descuento máximo del producto. Excluyente con <paramref name="MaxDiscountPercent"/>.
/// </param>
public record PricingSimulationRequest(
    decimal? BaseSalePrice = null,
    decimal? MaxDiscountPercent = null,
    SetPricingRuleCommand? ExceptionPreview = null,
    ItemPresentationSimulationInput? Presentation = null,
    bool ClearMaxDiscountPercent = false
);

/// <param name="PackagingLevelIds">Presentaciones activas del ítem.</param>
/// <param name="BaseSalePrice">Precio base sin impuestos en edición; omitido usa el guardado.</param>
public record GeneralPresentationPricesRequest(
    IReadOnlyList<Guid> PackagingLevelIds,
    decimal? BaseSalePrice = null
);

public record SetItemPriceListsRequest(IReadOnlyList<Guid> PriceListIds);
