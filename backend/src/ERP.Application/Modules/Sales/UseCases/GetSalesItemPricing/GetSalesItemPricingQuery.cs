using ERP.Application.Common;
using ERP.Application.Modules.Sales.DTOs;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases.GetSalesItemPricing;

/// <summary>
/// Resuelve el precio e impuestos oficiales de un ítem en el momento en que se
/// selecciona para agregarlo como línea de venta (evento de selección puntual,
/// no el buscador batch de item-search). Delega a IPricingResolver (Pricing
/// Engine v2) — nunca calcula el precio localmente.
///
/// SALES-CONTEXTUAL-PRICING-READ-06A: <see cref="CustomerId"/> es opcional — Sales nunca decide
/// qué PriceList corresponde ni consulta PriceListCustomer/PriceListItem directamente, solo
/// informa el cliente actual y deja que IPricingResolver resuelva Customer → CompanyDefault →
/// PVP. Sin cliente (o cliente sin lista propia), el comportamiento es idéntico al de antes.
/// </summary>
/// ADR-053 §21: <see cref="PackagingLevelId"/> (opcional) es la presentación de la línea; la respuesta
/// incluye su precio (<see cref="SalesItemPricingDto.PresentationUnitPrice"/>), calculado aquí y nunca
/// en el cliente. Con <see cref="SourcePriceIsAutomatic"/> el precio de origen fue propuesto por el servidor y no
/// editado: solo decide la propuesta; el guardado valida el precio igual en todos los casos.
public sealed record GetSalesItemPricingQuery(
    Guid ItemId,
    Guid? CustomerId = null,
    Guid? PackagingLevelId = null,
    decimal? SourceUnitPrice = null,
    Guid? SourcePackagingLevelId = null,
    bool SourcePriceIsAutomatic = false
)
    : IRequest<Result<SalesItemPricingDto>>,
        ICompanyScopedRequest;
