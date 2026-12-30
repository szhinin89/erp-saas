using ERP.Application.Common;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// SALES-CONTEXTUAL-PRICING-READ-06A — SearchItemsForInvoiceHandler ya NO resuelve PriceList
/// default, PriceListItem ni PricingRule por su cuenta (eso vivía aquí desde SALES-ITEM-SEARCH-
/// PRICELIST-ASSIGNMENT-AUDIT-03 / PRICING-LIST-ASSIGNMENT-ENFORCEMENT-02): delega TODO a una
/// única llamada batch a IPricingResolver.ResolveManyPresentationsAsync (PRICING-PRESENTATIONS-01 F4-C)
/// y solo enriquece el DTO con el precio ya resuelto. Esta suite reemplaza a SalesItemSearchPriceListAssignmentTests.cs
/// (obsoleta: mockeaba repos que el handler ya no tiene) e InvoiceItemSearchCompanyClockTests.cs
/// (obsoleta: la vigencia de listas ahora es responsabilidad exclusiva de Pricing, ya probada en
/// PriceListSelectionResolverTests).
/// </summary>
public sealed class SearchItemsForInvoiceContextualPricingTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private sealed class Fixture
    {
        public Mock<IInvoiceItemSearchRepository> Repo { get; } = new();
        public Mock<ISriCatalogResolver> Sri { get; } = new();
        public Mock<IPricingResolver> PricingResolver { get; } = new();
        public Mock<ICurrentTenant> Tenant { get; } = new();
        public Mock<ICurrentCompany> Company { get; } = new();
        public Mock<ICurrentBranch> Branch { get; } = new();
        public Mock<ERP.Domain.Modules.Inventory.Interfaces.IWarehouseRepository> Warehouses { get; } = new();
        public Mock<ERP.Domain.Modules.Items.Interfaces.IItemRepository> Items { get; } = new();
        public Mock<ERP.Application.Common.Services.ISriTaxResolver> Taxes { get; } = new();
        public Mock<ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository> CompanyTaxes { get; } = new();

        public Fixture(decimal basePrice = 100m, string? vatCode = "10", decimal vatPercent = 15m, Guid? matchedLevelId = null)
        {
            Tenant.Setup(t => t.TenantId).Returns(TenantId);
            Company.Setup(c => c.CompanyId).Returns(CompanyId);
            Branch.Setup(b => b.BranchId).Returns(BranchId);

            Warehouses
                .Setup(r => r.GetByIdForCompanyAsync(
                    TenantId,
                    CompanyId,
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid tenant, Guid company, Guid id, CancellationToken _) =>
                {
                    var warehouse = ERP.Domain.Modules.Inventory.Entities.Warehouse.Create(
                        tenant,
                        BranchId,
                        "Warehouse",
                        "W",
                        null, null, null, null, null, null, null, null, null,
                        UserId,
                        company);

                    typeof(ERP.Domain.Modules.Inventory.Entities.Warehouse)
                        .GetProperty("Id")!
                        .SetValue(warehouse, id);

                    return warehouse;
                });

            var match = new InvoiceItemMatch(
                ItemId,
                "SKU-001",
                "Item de prueba",
                null,
                "UNI",
                true,
                "Bodega Principal",
                10m,
                5m,
                basePrice,
                vatCode,
                null,
                "UNI",
                Array.Empty<InvoiceItemPackagingLevelDto>(),
                matchedLevelId
            );
            Repo.Setup(r =>
                    r.SearchAsync(
                        TenantId,
                        CompanyId,
                        It.IsAny<string>(),
                        It.IsAny<Guid?>(),
                        It.IsAny<int>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(new[] { match });

            Sri.Setup(s =>
                    s.ResolveVatRatesAsync(
                        It.IsAny<IEnumerable<string>>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(
                    vatCode is null
                        ? new Dictionary<string, SriVatInfo>()
                        : new Dictionary<string, SriVatInfo> { [vatCode] = new("IVA", vatPercent) }
                );
            Sri.Setup(s =>
                    s.ResolveIceRatesAsync(
                        It.IsAny<IEnumerable<string>>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(new Dictionary<string, SriIceInfo>());

            // ADR-053 etapa 7 — el precio final de una unidad lo calcula el cotizador oficial con la
            // configuración tributaria del ítem (IVA del catálogo; sin ICE/IRBPNR).
            var item = ERP.Domain.Modules.Items.Entities.Item.Create(
                TenantId, "SKU-001", "Item de prueba", "Item de prueba", Guid.NewGuid(), "19",
                ERP.Domain.Modules.Items.ValueObjects.ItemTaxConfig.Create(vatCode, vatCode),
                ERP.Domain.Modules.Items.ValueObjects.ItemSaleConfig.Create(true, null, false, true, false, false, false),
                ERP.Domain.Modules.Items.ValueObjects.ItemStockConfig.Create(true, false, false, false, false, null, null),
                UserId, companyId: CompanyId);
            typeof(ERP.Domain.Modules.Items.Entities.Item).GetProperty("Id")!.SetValue(item, ItemId);
            Items
                .Setup(r => r.GetByIdsWithSpecialTaxConfigurationsAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(), TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { item });
            if (vatCode is not null)
                Taxes
                    .Setup(t => t.GetVatRateWithNameAsync(vatCode, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new ERP.Application.Common.Services.TaxRateResult(vatPercent, "IVA"));
            CompanyTaxes
                .Setup(r => r.GetResponsibleSriTaxCategoryCodesAsync(CompanyId, TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<string>());
        }

        public SearchItemsForInvoiceHandler Build() =>
            new(
                Repo.Object,
                Sri.Object,
                PricingResolver.Object,
                Tenant.Object,
                Company.Object,
                Preferences(),
                Branch.Object,
                Warehouses.Object,
                Items.Object,
                Taxes.Object,
                CompanyTaxes.Object,
                ERP.Application.Tests.TestSupport.PrecisionPolicyTestDouble.Mock());

        public void SetPricing(
            Guid? customerId,
            PricingResult result,
            Func<PresentationPricingResult, PresentationPricingResult>? presentation = null
        ) =>
            PricingResolver
                .Setup(p =>
                    p.ResolveManyPresentationsAsync(
                        It.Is<PresentationPricingBatchContext>(c => c.CustomerId == customerId),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                    batch.Presentations.ToDictionary(
                        key => key,
                        key =>
                        {
                            var price = PresentationPricingTestDouble.Of(key, result, key.PackagingLevelId is null ? 1m : 6m);
                            return Result<PresentationPricingResult>.Success(
                                key.PackagingLevelId is null || presentation is null ? price : presentation(price)
                            );
                        }
                    )
                );
    }

    private static PricingResult CustomerResult(
        decimal unitPrice,
        string ruleApplied = "PercentDiscount:10"
    ) =>
        new(
            ItemId,
            Guid.NewGuid(),
            "VIP",
            "Lista VIP",
            "USD",
            100m,
            ruleApplied,
            unitPrice,
            "Descuento 10% (regla general)",
            PriceListSelectionSource.Customer
        );

    private static PricingResult DefaultResult(
        decimal unitPrice,
        string ruleApplied = "PercentMarkup:20"
    ) =>
        new(
            ItemId,
            Guid.NewGuid(),
            "GEN",
            "Lista General",
            "USD",
            100m,
            ruleApplied,
            unitPrice,
            "Recargo 20% (regla general)",
            PriceListSelectionSource.CompanyDefault
        );

    private static PricingResult PvpResult(decimal basePrice = 100m) =>
        new(ItemId, null, "PVP", "Precio base", "USD", basePrice, null, basePrice, null, null);

    [Fact]
    public async Task Cliente_con_lista_y_item_asignado_muestra_promo_de_la_lista_del_cliente()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, CustomerResult(90m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        var row = result.Value!.Single();
        row.PriceListName.Should().Be("Lista VIP");
        row.DiscountDescription.Should().Be("Descuento 10% (regla general)");
        row.DiscountedSalePriceWithoutTax.Should().Be(90m);
        row.DiscountedFinalSalePrice.Should().Be(103.5m);
    }

    [Fact]
    public async Task Item_no_asignado_en_lista_del_cliente_pero_si_en_default_muestra_promo_default()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, DefaultResult(120m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        var row = result.Value!.Single();
        row.PriceListName.Should().Be("Lista General");
        row.DiscountedSalePriceWithoutTax.Should().Be(120m);
    }

    [Fact]
    public async Task Item_no_asignado_en_ninguna_lista_no_muestra_promo_precio_final_es_PVP()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, PvpResult(100m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        var row = result.Value!.Single();
        row.PriceListName.Should().BeNull();
        row.DiscountDescription.Should().BeNull();
        row.DiscountedSalePriceWithoutTax.Should().BeNull();
        row.DiscountedFinalSalePrice.Should().BeNull();
        row.SalePriceWithoutTax.Should().Be(100m);
        row.FinalSalePrice.Should().Be(115m);
    }

    [Fact]
    public async Task Excepcion_del_cliente_se_refleja_como_promo()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, CustomerResult(80m, "PercentDiscount:20 (ítem)"));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Single().DiscountedSalePriceWithoutTax.Should().Be(80m);
    }

    [Fact]
    public async Task Cliente_sin_lista_propia_usa_default()
    {
        var f = new Fixture(basePrice: 100m);
        // El resolver ya decide "sin lista de cliente → default" — el handler solo consume el
        // resultado, cualquiera sea el origen.
        f.SetPricing(CustomerId, DefaultResult(110m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Single().PriceListName.Should().Be("Lista General");
    }

    [Fact]
    public async Task CustomerId_null_usa_default()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(null, DefaultResult(105m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: null),
                CancellationToken.None
            );

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Single().PriceListName.Should().Be("Lista General");
        f.PricingResolver.Verify(
            p =>
                p.ResolveManyPresentationsAsync(
                    It.Is<PresentationPricingBatchContext>(c => c.CustomerId == null),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Cambiar_customerId_entre_busquedas_devuelve_precios_distintos()
    {
        var f = new Fixture(basePrice: 100m);
        var otherCustomerId = Guid.NewGuid();
        f.SetPricing(CustomerId, CustomerResult(90m));
        f.SetPricing(otherCustomerId, PvpResult(100m));

        var first = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );
        var second = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: otherCustomerId),
                CancellationToken.None
            );

        first.Value!.Single().DiscountedSalePriceWithoutTax.Should().Be(90m);
        second.Value!.Single().DiscountedSalePriceWithoutTax.Should().BeNull();
        second.Value!.Single().SalePriceWithoutTax.Should().Be(100m);
    }

    [Fact]
    public async Task Resuelve_precios_en_una_sola_llamada_agrupada_nunca_por_item()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, CustomerResult(90m));

        await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        f.PricingResolver.Verify(
            p => p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        f.PricingResolver.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Solo_cotiza_la_unidad_base_y_la_presentacion_identificada_por_su_codigo()
    {
        var box = Guid.NewGuid();
        var f = new Fixture(basePrice: 1m, matchedLevelId: box);
        PresentationPricingBatchContext? asked = null;
        f.SetPricing(CustomerId, PvpResult(1m));
        f.PricingResolver
            .Setup(p => p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()))
            .Callback((PresentationPricingBatchContext c, CancellationToken _) => asked = c)
            .ReturnsAsync(new Dictionary<PresentationPriceKey, Result<PresentationPricingResult>>());

        var result = await f.Build().Handle(new("786", null, CustomerId: CustomerId), CancellationToken.None);

        asked!.Presentations.Should().BeEquivalentTo([new PresentationPriceKey(ItemId), new PresentationPriceKey(ItemId, box)]);
        // Sin precio resoluble el resultado sigue apareciendo, sin precio de presentación.
        result.Value!.Single().PresentationPrice.Should().BeNull();
    }

    [Theory]
    [InlineData(PresentationPriceOrigin.GeneralPresentationPrice, 5, 5.75, null)]
    [InlineData(PresentationPriceOrigin.ListPresentationPrice, 4.70, 5.41, "Lista VIP")]
    [InlineData(PresentationPriceOrigin.ListPresentationPrice, 0, 0, "Lista VIP")]
    public async Task Un_precio_propio_no_se_multiplica_por_el_factor_ni_se_presenta_como_promocion(
        PresentationPriceOrigin origin, decimal price, decimal final, string? listName)
    {
        var box = Guid.NewGuid();
        var f = new Fixture(basePrice: 1m, matchedLevelId: box);
        f.SetPricing(CustomerId, CustomerResult(0.90m) with { BasePrice = 1m }, p => p with
        {
            NetPresentationPrice = price, Origin = origin, RuleApplied = null, RuleDescription = null,
            GeneralPresentationPrice = origin == PresentationPriceOrigin.GeneralPresentationPrice ? price : null,
        });

        var row = (await f.Build().Handle(new("786", null, CustomerId: CustomerId), CancellationToken.None)).Value!.Single();

        row.PresentationPrice.Should().Be(new InvoiceItemPresentationPriceDto(box, price, price, final, listName, null));
        // Los campos anteriores siguen siendo por unidad base.
        (row.SalePriceWithoutTax, row.FinalSalePrice, row.DiscountedSalePriceWithoutTax, row.DiscountedFinalSalePrice)
            .Should().Be((1m, 1.15m, 0.90m, 1.04m));
    }

    [Fact]
    public async Task La_regla_sobre_la_presentacion_informa_su_precio_de_lista_y_su_lista()
    {
        var box = Guid.NewGuid();
        var f = new Fixture(basePrice: 1m, matchedLevelId: box);
        // Proporcional: 0.90 × 6. Con precio general propio 5.00 la regla se aplica sobre él: 4.50.
        f.SetPricing(CustomerId, CustomerResult(0.90m) with { BasePrice = 1m });
        var proportional = (await f.Build().Handle(new("786", null, CustomerId: CustomerId), CancellationToken.None)).Value!.Single();
        f.SetPricing(CustomerId, CustomerResult(0.90m) with { BasePrice = 1m },
            p => p with { NetPresentationPrice = 4.50m, GeneralPresentationPrice = 5m });
        var overGeneral = (await f.Build().Handle(new("786", null, CustomerId: CustomerId), CancellationToken.None)).Value!.Single();

        const string rule = "Descuento 10% (regla general)";
        proportional.PresentationPrice.Should().Be(new InvoiceItemPresentationPriceDto(box, 6m, 5.40m, 6.21m, "Lista VIP", rule));
        overGeneral.PresentationPrice.Should().Be(new InvoiceItemPresentationPriceDto(box, 5m, 4.50m, 5.18m, "Lista VIP", rule));
    }

    [Fact]
    public async Task El_IVA_se_sigue_calculando_correctamente_con_y_sin_promo()
    {
        var f = new Fixture(basePrice: 100m, vatCode: "10", vatPercent: 15m);
        f.SetPricing(CustomerId, CustomerResult(90m));

        var result = await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        var row = result.Value!.Single();
        row.FinalSalePrice.Should().Be(115m);
        row.DiscountedFinalSalePrice.Should().Be(103.5m);
        row.VatDisplay.Should().Be("IVA 15%");
    }

    [Fact]
    public async Task Usa_el_TenantId_y_CompanyId_ambientales_fail_closed()
    {
        var f = new Fixture(basePrice: 100m);
        f.SetPricing(CustomerId, CustomerResult(90m));

        await f.Build()
            .Handle(
                new SearchItemsForInvoiceQuery("prue", null, CustomerId: CustomerId),
                CancellationToken.None
            );

        f.Repo.Verify(
            r =>
                r.SearchAsync(
                    TenantId,
                    CompanyId,
                    It.IsAny<string>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }
    private static ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver Preferences()
    {
        var mock = new Mock<ERP.Domain.Configuration.Interfaces.IOperationalPreferencesResolver>();
        mock.Setup(r => r.ResolveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            new ERP.Domain.Configuration.Interfaces.OperationalPreferences(
                new(true, false, true, 0, null, false, false, null, null), null!, null!, new(false, true, false, 0), null!, null!, null!));
        return mock.Object;
    }

}
