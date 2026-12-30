using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.UseCases.PreviewSalesRepricing;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// SALES-CUSTOMER-REPRICING-PREVIEW-06C1: PreviewSalesRepricingQueryHandler es SOLO lectura —
/// compone dos resoluciones ya hechas por IPricingResolver.ResolveManyPresentationsAsync (una por cliente,
/// nunca por ítem) y compara. No reimplementa ninguna regla de pricing, no toca
/// SalesLineBuilder/Draft/Authorization ni PricingCalculation.
/// </summary>
public sealed class PreviewSalesRepricingQueryHandlerTests
{
    private static readonly Guid OldCustomerId = Guid.NewGuid();
    private static readonly Guid NewCustomerId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();

    private static readonly Guid TenantId = Guid.NewGuid();

    /// <summary>Ítem con presentación CAJA x12 (ADR-053 §21: el precio de la presentación lo calcula el servidor).</summary>
    private static Item ItemWithBox()
    {
        var item = Item.Create(TenantId, "SKU-R", "Item", "Item", Guid.NewGuid(), "UNIT",
            ItemTaxConfig.Create("10", "10"), ItemSaleConfig.Create(), ItemStockConfig.Create(), Guid.NewGuid(),
            companyId: Guid.NewGuid());
        item.ReplacePackagingLevels(
            [
                ("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true),
                ("CAJA", 2, 12m, "CAJA", null, null, false, false, false),
            ],
            Guid.NewGuid()
        );
        return item;
    }

    private sealed class Fixture
    {
        public Mock<IPricingResolver> Pricing { get; } = new();
        public Item Item { get; } = ItemWithBox();

        public PreviewSalesRepricingQueryHandler BuildHandler() => new(Pricing.Object);

        public void SetupOld(Guid? customerId, IReadOnlyDictionary<Guid, PricingResult> dict) =>
            Pricing
                .Setup(p =>
                    p.ResolveManyPresentationsAsync(
                        It.Is<PresentationPricingBatchContext>(c => c.CustomerId == customerId),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                    PresentationPricingTestDouble.Proportional(
                        batch,
                        dict,
                        12m
                    ));
    }

    private static PricingResult Result_(
        Guid itemId,
        Guid? priceListId,
        string priceListName,
        decimal unitPrice,
        decimal basePrice,
        string? ruleApplied = null,
        string? ruleDescription = null,
        PriceListSelectionSource? source = null
    ) =>
        new(
            itemId,
            priceListId,
            priceListId.HasValue ? "COD" : "PVP",
            priceListName,
            "USD",
            basePrice,
            ruleApplied,
            unitPrice,
            ruleDescription,
            source
        );

    private static PreviewSalesRepricingQuery Query(Guid? oldCustomer, Guid? newCustomer) =>
        new([new SalesRepricingLineInput(ItemId)], oldCustomer, newCustomer);

    [Fact]
    public async Task Mismo_precio_marca_Changed_false()
    {
        var f = new Fixture();
        var priceListId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, priceListId, "Lista", 50m, 50m),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, priceListId, "Lista", 50m, 50m),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeFalse();
        item.OldResolvedPrice.Should().Be(50m);
        item.NewResolvedPrice.Should().Be(50m);
    }

    [Fact]
    public async Task Customer_a_Customer_con_precio_distinto_marca_Changed_true()
    {
        var f = new Fixture();
        var listA = Guid.NewGuid();
        var listB = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listA,
                    "Lista A",
                    90m,
                    100m,
                    source: PriceListSelectionSource.Customer
                ),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listB,
                    "Lista B",
                    70m,
                    100m,
                    source: PriceListSelectionSource.Customer
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeTrue();
        item.OldResolvedPrice.Should().Be(90m);
        item.NewResolvedPrice.Should().Be(70m);
        item.OldPriceListId.Should().Be(listA);
        item.NewPriceListId.Should().Be(listB);
        item.OldSelectionSource.Should().Be(PriceListSelectionSource.Customer);
        item.NewSelectionSource.Should().Be(PriceListSelectionSource.Customer);
        // SALES-CUSTOMER-REPRICE-METADATA-06C2A: NewBasePrice = PricingResult.BasePrice del
        // cliente nuevo tal cual, sin recalcular.
        item.NewBasePrice.Should().Be(100m);
    }

    [Fact]
    public async Task Customer_a_Default_refleja_el_cambio_de_lista_y_origen()
    {
        var f = new Fixture();
        var customerListId = Guid.NewGuid();
        var defaultListId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    customerListId,
                    "Lista Mayorista",
                    90m,
                    100m,
                    source: PriceListSelectionSource.Customer
                ),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    defaultListId,
                    "Lista General",
                    100m,
                    100m,
                    source: PriceListSelectionSource.CompanyDefault
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeTrue();
        item.OldSelectionSource.Should().Be(PriceListSelectionSource.Customer);
        item.NewSelectionSource.Should().Be(PriceListSelectionSource.CompanyDefault);
    }

    [Fact]
    public async Task Default_a_Customer_refleja_el_cambio_de_lista_y_origen()
    {
        var f = new Fixture();
        var defaultListId = Guid.NewGuid();
        var customerListId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    defaultListId,
                    "Lista General",
                    100m,
                    100m,
                    source: PriceListSelectionSource.CompanyDefault
                ),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    customerListId,
                    "Lista Mayorista",
                    85m,
                    100m,
                    source: PriceListSelectionSource.Customer
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeTrue();
        item.OldSelectionSource.Should().Be(PriceListSelectionSource.CompanyDefault);
        item.NewSelectionSource.Should().Be(PriceListSelectionSource.Customer);
    }

    [Fact]
    public async Task Item_asignado_solo_en_la_segunda_lista_pasa_de_PVP_a_lista_especifica()
    {
        var f = new Fixture();
        var newListId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, null, "Precio de venta al público", 40m, 40m),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    newListId,
                    "Lista Mayorista",
                    36m,
                    40m,
                    ruleApplied: "PriceListItem (lista)",
                    source: PriceListSelectionSource.Customer
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.OldPriceListId.Should().BeNull();
        item.NewPriceListId.Should().Be(newListId);
        item.Changed.Should().BeTrue();
    }

    [Fact]
    public async Task PVP_a_lista_marca_Changed_cuando_el_precio_cambia()
    {
        var f = new Fixture();
        var listId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, null, "Precio de venta al público", 25m, 25m),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listId,
                    "Lista Mayorista",
                    20m,
                    25m,
                    ruleApplied: "PercentDiscount:20"
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.OldPriceListId.Should().BeNull();
        item.NewPriceListId.Should().Be(listId);
        item.Changed.Should().BeTrue();
        // Regla general con descuento real (20/25=0.8): NewBasePrice=25 se conserva íntegro,
        // independiente de que NewResolvedPrice (20) ya venga descontado.
        item.NewBasePrice.Should().Be(25m);
    }

    [Fact]
    public async Task Lista_a_PVP_marca_Changed_cuando_el_precio_cambia()
    {
        var f = new Fixture();
        var listId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listId,
                    "Lista Mayorista",
                    20m,
                    25m,
                    ruleApplied: "PercentDiscount:20"
                ),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, null, "Precio de venta al público", 25m, 25m),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.OldPriceListId.Should().Be(listId);
        item.NewPriceListId.Should().BeNull();
        item.Changed.Should().BeTrue();
        // Sin descuento (PVP): NewResolvedPrice == NewBasePrice, ambos 25.
        item.NewBasePrice.Should().Be(25m);
        item.NewResolvedPrice.Should().Be(item.NewBasePrice);
    }

    [Fact]
    public async Task Excepcion_de_cliente_se_refleja_en_NewDiscountDescription()
    {
        var f = new Fixture();
        var listId = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listId,
                    "Lista Mayorista",
                    90m,
                    100m,
                    ruleApplied: "PriceListItem (lista)"
                ),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(
                    ItemId,
                    listId,
                    "Lista Mayorista",
                    70m,
                    100m,
                    ruleApplied: "PriceListItemException (excepción cliente)",
                    ruleDescription: "Precio de excepción para este cliente"
                ),
            }
        );

        var result = await f.BuildHandler()
            .Handle(Query(OldCustomerId, NewCustomerId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeTrue();
        item.NewDiscountDescription.Should().Be("Precio de excepción para este cliente");
        // La excepción de cliente sigue siendo una regla sobre la misma lista/BasePrice — el
        // BasePrice de 100 se conserva igual que en la regla general.
        item.NewBasePrice.Should().Be(100m);
    }

    [Fact]
    public async Task Varios_items_ejecutan_exactamente_2_llamadas_batch()
    {
        var f = new Fixture();
        var itemA = Guid.NewGuid();
        var itemB = Guid.NewGuid();
        var itemC = Guid.NewGuid();
        f.SetupOld(
            OldCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [itemA] = Result_(itemA, null, "PVP", 10m, 10m),
                [itemB] = Result_(itemB, null, "PVP", 20m, 20m),
                [itemC] = Result_(itemC, null, "PVP", 30m, 30m),
            }
        );
        f.SetupOld(
            NewCustomerId,
            new Dictionary<Guid, PricingResult>
            {
                [itemA] = Result_(itemA, null, "PVP", 10m, 10m),
                [itemB] = Result_(itemB, null, "PVP", 18m, 20m),
                [itemC] = Result_(itemC, null, "PVP", 30m, 30m),
            }
        );

        var query = new PreviewSalesRepricingQuery(
            [new(itemA), new(itemB), new(itemC)],
            OldCustomerId,
            NewCustomerId
        );
        var result = await f.BuildHandler().Handle(query, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().HaveCount(3);
        result.Value!.Single(i => i.ItemId == itemB).Changed.Should().BeTrue();
        result.Value!.Where(i => i.ItemId != itemB).Should().OnlyContain(i => !i.Changed);

        f.Pricing.Verify(
            p => p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2)
        );
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c =>
                        c.Presentations.Count == 3
                        && c.Presentations.Contains(new PresentationPriceKey(itemA, null))
                        && c.Presentations.Contains(new PresentationPriceKey(itemB, null))
                        && c.Presentations.Contains(new PresentationPriceKey(itemC, null))
                        && c.CustomerId == OldCustomerId
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c =>
                        c.Presentations.Count == 3 && c.CustomerId == NewCustomerId
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task CustomerId_null_en_ambos_lados_resuelve_contra_Default_sin_error()
    {
        // "Cliente inválido" según las reglas actuales de IPricingResolver no es un CustomerId
        // que no exista (eso lo decide PricingResolver, no este handler) sino la ausencia de
        // cliente — PresentationPricingBatchContext ya soporta CustomerId null (solo candidato
        // CompanyDefault), comportamiento idéntico al de Sales antes de tener cliente.
        var f = new Fixture();
        f.SetupOld(
            null,
            new Dictionary<Guid, PricingResult>
            {
                [ItemId] = Result_(ItemId, null, "PVP", 15m, 15m),
            }
        );

        var result = await f.BuildHandler().Handle(Query(null, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        var item = result.Value!.Single();
        item.Changed.Should().BeFalse();
        f.Pricing.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.CustomerId == null),
                    It.IsAny<CancellationToken>()
                ),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task Un_item_sin_precio_se_omite_y_una_presentacion_invalida_rechaza_la_consulta()
    {
        // El fail-closed de empresa vive en IPricingResolver: un ítem ajeno llega como no encontrado.
        var f = new Fixture();
        var foreignLevel = Guid.NewGuid();
        f.Pricing.Setup(p => p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                batch.Presentations.ToDictionary(k => k, k =>
                    k.ItemId != ItemId ? Result<PresentationPricingResult>.NotFound("Ítem no encontrado.")
                    : k.PackagingLevelId == foreignLevel ? Result<PresentationPricingResult>.ValidationFailure("Presentación ajena.")
                    : Result<PresentationPricingResult>.Success(PresentationPricingTestDouble.Of(k, Result_(ItemId, null, "PVP", 1m, 1m)))));

        var omitted = await f.BuildHandler().Handle(
            new PreviewSalesRepricingQuery([new(ItemId), new(Guid.NewGuid(), Guid.NewGuid())], OldCustomerId, NewCustomerId), CancellationToken.None);
        var invalid = await f.BuildHandler().Handle(
            new PreviewSalesRepricingQuery([new(ItemId), new(ItemId, foreignLevel)], OldCustomerId, NewCustomerId), CancellationToken.None);

        omitted.Value!.Should().ContainSingle().Which.ItemId.Should().Be(ItemId);
        (invalid.IsSuccess, invalid.Error).Should().Be((false, "Presentación ajena."));
    }

    [Fact]
    public async Task Sin_items_devuelve_lista_vacia_sin_llamar_al_resolver()
    {
        var f = new Fixture();

        var result = await f.BuildHandler()
            .Handle(
                new PreviewSalesRepricingQuery([], OldCustomerId, NewCustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value.Should().BeEmpty();
        f.Pricing.Verify(
            p => p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }
    [Fact]
    public async Task El_precio_de_la_presentacion_de_la_linea_lo_calcula_el_servidor()
    {
        // ADR-053 §21 — 1.2345 se resuelve a 1.23 (salesUnitPriceDecimals 2) × caja de 12 = 14.76.
        var f = new Fixture();
        var box = f.Item.PackagingLevels.Single(p => p.UomCode == "CAJA").Id;
        f.SetupOld(OldCustomerId, new Dictionary<Guid, PricingResult> { [ItemId] = Result_(ItemId, null, "PVP", 1.5m, 1.5m) });
        f.SetupOld(NewCustomerId, new Dictionary<Guid, PricingResult> { [ItemId] = Result_(ItemId, null, "PVP", 1.2345m, 1.5m) });

        var result = await f.BuildHandler().Handle(
            new PreviewSalesRepricingQuery([new(ItemId), new(ItemId, box)], OldCustomerId, NewCustomerId),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Select(i => (i.PackagingLevelId, i.NewPresentationUnitPrice))
            .Should().Equal(((Guid?)null, 1.23m), ((Guid?)box, 14.76m));
    }
}
