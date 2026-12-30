using ERP.API.Contracts;
using ERP.API.Extensions;
using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.UseCases.PresentationPrices;
using ERP.Domain.Kernel.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ERP.API.Controllers;

/// <summary>
/// Precios independientes por presentación de un ítem, generales o de una lista.
/// </summary>
// El permiso de Pricing de los precios de lista lo verifica Application: depende del precio y no de la ruta.
[ApiController]
[Route("api/v1/items/{id:guid}/presentation-prices")]
[Authorize]
[Produces("application/json")]
public sealed class ItemPresentationPricesController : ControllerBase
{
    private readonly IMediator _mediator;

    public ItemPresentationPricesController(IMediator mediator) => _mediator = mediator;

    /// <summary>
    /// Lista los precios por presentación de un ítem.
    /// </summary>
    /// <remarks>
    /// Incluye configuraciones activas e inactivas. <c>priceListId</c> null es el precio general. Los precios de
    /// listas solo se incluyen si el usuario tiene además <c>pricing.view</c>. <c>rowVersion</c> es la versión que
    /// debe devolverse para modificar cada precio.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Precios por presentación del ítem.</response>
    /// <response code="404">El ítem no existe o no es visible para la empresa activa.</response>
    [HttpGet]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsView}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PresentationPriceDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(Guid id, CancellationToken ct) =>
        this.ToOkOrBadRequest(await _mediator.Send(new GetItemPresentationPricesQuery(id), ct));

    /// <summary>
    /// Crea el precio independiente de una presentación.
    /// </summary>
    /// <remarks>
    /// Precio neto (sin impuestos) de la presentación completa; cero es válido. Sin <c>priceListId</c> es el precio
    /// general; con él exige una lista activa, el ítem asignado a ella y además <c>pricing.create</c>. La
    /// presentación base no admite un precio independiente. Si ya existe un precio para la misma presentación y
    /// lista, activo o desactivado, responde conflicto: se modifica o se reactiva el existente.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="request">Presentación, lista opcional y precio.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="201">Precio creado.</response>
    /// <response code="403">Sin permiso para administrar precios de listas.</response>
    /// <response code="404">El ítem no existe o no es visible para la empresa activa.</response>
    /// <response code="409">La presentación ya tiene un precio en ese ámbito.</response>
    /// <response code="422">Precio, presentación, lista o asignación no válidos.</response>
    [HttpPost]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsEdit}")]
    [ProducesResponseType(typeof(ApiResponse<PresentationPriceDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(
        Guid id,
        [FromBody] CreatePresentationPriceRequest request,
        CancellationToken ct
    ) =>
        this.ToCreatedOrBadRequest(
            await _mediator.Send(
                new CreatePresentationPriceCommand(
                    id,
                    request.PackagingLevelId,
                    request.PriceListId,
                    request.Price
                ),
                ct
            ),
            ApiResponseCodes.Common.Created
        );

    /// <summary>
    /// Modifica el importe de un precio por presentación.
    /// </summary>
    /// <remarks>
    /// Presentación y lista no cambian. Exige la <c>rowVersion</c> leída y, si el precio es de una lista, además
    /// <c>pricing.update</c>, la lista activa y el ítem asignado a ella.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="priceId">Id de el precio por presentación.</param>
    /// <param name="request">Nuevo precio y versión leída.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Precio actualizado.</response>
    /// <response code="403">Sin permiso para administrar precios de listas.</response>
    /// <response code="404">El ítem o el precio no existen o no son visibles para la empresa activa.</response>
    /// <response code="409">El precio cambió desde que se leyó.</response>
    /// <response code="422">Precio, presentación, lista o asignación no válidos.</response>
    [HttpPut("{priceId:guid}")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsEdit}")]
    [ProducesResponseType(typeof(ApiResponse<PresentationPriceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Update(
        Guid id,
        Guid priceId,
        [FromBody] UpdatePresentationPriceRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new UpdatePresentationPriceCommand(id, priceId, request.Price, request.RowVersion),
                ct
            )
        );

    /// <summary>
    /// Activa o desactiva un precio por presentación.
    /// </summary>
    /// <remarks>
    /// Desactivar conserva el registro. Reactivar exige que la presentación siga activa y, en un precio de lista,
    /// la lista activa y el ítem asignado. Los precios de listas requieren además <c>pricing.update</c> para
    /// reactivar y <c>pricing.delete</c> para desactivar, igual que las reglas de precio.
    /// </remarks>
    /// <param name="id">Id de el ítem.</param>
    /// <param name="priceId">Id de el precio por presentación.</param>
    /// <param name="request">Estado deseado y versión leída.</param>
    /// <param name="ct">Token de cancelación de la solicitud.</param>
    /// <response code="200">Estado actualizado.</response>
    /// <response code="403">Sin permiso para administrar precios de listas.</response>
    /// <response code="404">El ítem o el precio no existen o no son visibles para la empresa activa.</response>
    /// <response code="409">El precio cambió desde que se leyó.</response>
    /// <response code="422">El precio ya está en ese estado, o la presentación, la lista o la asignación no son válidas.</response>
    [HttpPatch("{priceId:guid}")]
    [Authorize(Policy = $"perm:{InventoryPermissions.ItemsEdit}")]
    [ProducesResponseType(typeof(ApiResponse<PresentationPriceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> SetActive(
        Guid id,
        Guid priceId,
        [FromBody] SetPresentationPriceActiveRequest request,
        CancellationToken ct
    ) =>
        this.ToOkOrBadRequest(
            await _mediator.Send(
                new SetPresentationPriceActiveCommand(
                    id,
                    priceId,
                    request.IsActive,
                    request.RowVersion
                ),
                ct
            )
        );
}

// ── Request body types ─────────────────────────────────────────────────────

public record CreatePresentationPriceRequest(
    Guid PackagingLevelId,
    Guid? PriceListId,
    [property: System.Text.Json.Serialization.JsonRequired] decimal Price
);

public record UpdatePresentationPriceRequest(
    [property: System.Text.Json.Serialization.JsonRequired] decimal Price,
    uint RowVersion
);

public record SetPresentationPriceActiveRequest(
    [property: System.Text.Json.Serialization.JsonRequired] bool IsActive,
    uint RowVersion
);
