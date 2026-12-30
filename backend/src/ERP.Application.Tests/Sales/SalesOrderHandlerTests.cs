using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Services;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Enums;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Purchases;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using MediatR;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// PEDIDOS-VENTA-V1 F1 — decisiones de los handlers: cancelación (códigos, versión y alcance),
/// reducción de la búsqueda de ítems y validación de entrada.
/// </summary>
public sealed class SalesOrderHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();

    private static SalesOrder Order() =>
        SalesOrder.CreateDraft(
            TenantId,
            Guid.NewGuid(),
            BranchId,
            "PED-00000001",
            new SalesOrderHeader(
                new DateOnly(2026, 11, 27),
                Guid.NewGuid(),
                "Cliente",
                "1710034065",
                PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
                null
            ),
            [
                new SalesOrderLineData(
                    null, Guid.NewGuid(), null, null, "Producto", null, null, null,
                    "UNIT", "UNIT", 1m, 1m, 10m, 0m, "4",
                    new SalesOrderLineAmounts(
                        0m, 10m, 11.5m,
                        [new("2", "4", "IVA 15%", 15m, SriTaxCalculationType.Percentage, 10m, 1.5m)],
                        1m
                    ),
                    null, null, null, null
                ),
            ],
            new ClientRequestKey(Guid.NewGuid(), new string('A', 64)),
            Guid.NewGuid()
        );

    private static (CancelSalesOrderHandler Handler, Mock<ISalesOrderRepository> Repo) Cancel(
        SalesOrder? order
    )
    {
        var repo = new Mock<ISalesOrderRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, BranchId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        var tenant = Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId);
        var branch = Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId);
        var user = Mock.Of<ICurrentUser>(u => u.UserId == Guid.NewGuid());
        var links = new Mock<ISalesOrderInvoiceLinkRepository>();
        links
            .Setup(r => r.GetByOrdersAsync(
                TenantId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        return (new CancelSalesOrderHandler(repo.Object, links.Object, tenant, branch, user), repo);
    }

    private static void VerifyNotSaved(Mock<ISalesOrderRepository> repo) =>
        repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task Cancelar_sin_motivo_responde_su_codigo_sin_leer_el_pedido()
    {
        var (handler, repo) = Cancel(Order());

        var result = await handler.Handle(new(Guid.NewGuid(), 0, " "), default);

        result.Code.Should().Be(ApiResponseCodes.SalesOrders.ReasonRequired);
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Cancelar_un_pedido_fuera_de_alcance_responde_no_encontrado()
    {
        var (handler, repo) = Cancel(null);

        var result = await handler.Handle(new(Guid.NewGuid(), 0, "motivo"), default);

        result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
        VerifyNotSaved(repo);
    }

    [Fact]
    public async Task Cancelar_con_version_vencida_responde_conflicto_sin_cambios()
    {
        var order = Order();
        var (handler, repo) = Cancel(order);

        var result = await handler.Handle(new(order.Id, 99, "motivo"), default);

        result.Code.Should().Be(ApiResponseCodes.Common.ConcurrencyConflict);
        order.CancelledAt.Should().BeNull();
        VerifyNotSaved(repo);
    }

    [Fact]
    public async Task Cancelar_dos_veces_responde_estado_invalido()
    {
        var order = Order();
        var (handler, repo) = Cancel(order);

        (await handler.Handle(new(order.Id, 0, "motivo"), default)).IsSuccess.Should().BeTrue();
        var second = await handler.Handle(new(order.Id, 0, "motivo"), default);

        second.Code.Should().Be(ApiResponseCodes.SalesOrders.InvalidState);
        repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task La_busqueda_del_pedido_usa_la_de_ventas_y_descarta_el_costo()
    {
        var itemId = Guid.NewGuid();
        var found = new InvoiceItemSearchResultDto(
            itemId, "SKU", "Producto", null, "UN", true, "Principal", 5m, 7.77m, 10m, 11.5m,
            "IVA 15%", "—", "4", null, "UNIT", [], null, null, null, null, null
        );
        var sender = new Mock<ISender>();
        SearchItemsForInvoiceQuery? sent = null;
        sender
            .Setup(s => s.Send(It.IsAny<SearchItemsForInvoiceQuery>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<Result<IReadOnlyList<InvoiceItemSearchResultDto>>> r, CancellationToken _) =>
                sent = (SearchItemsForInvoiceQuery)r)
            .ReturnsAsync(Result<IReadOnlyList<InvoiceItemSearchResultDto>>.Success([found]));
        var customer = Guid.NewGuid();
        var warehouse = Guid.NewGuid();

        var result = await new SearchSalesOrderItemsHandler(sender.Object).Handle(
            new("prod", warehouse, 5, customer),
            default
        );

        sent.Should().Be(new SearchItemsForInvoiceQuery("prod", warehouse, 5, customer));
        var item = result.Value!.Should().ContainSingle().Subject;
        item.Id.Should().Be(itemId);
        item.AvailableStock!.Value.Value.Should().Be(5m);
        item.SalePriceWithoutTax.Should().Be(10m);
        typeof(SalesOrderItemSearchResultDto)
            .GetProperties()
            .Select(p => p.Name)
            .Should()
            .NotContain(n => n.Contains("Cost", StringComparison.Ordinal));
    }

    [Fact]
    public void El_alta_exige_idempotencia_cliente_y_lineas_validas()
    {
        var validator = new CreateSalesOrderValidator();

        var result = validator.Validate(
            new CreateSalesOrderCommand(
                default,
                Guid.Empty,
                [new SalesOrderLineInput(null, Guid.Empty, 0m, -1m, 101m)]
            )
        );

        result.Errors.Select(e => e.PropertyName)
            .Should()
            .Contain(
                [
                    "ClientRequestId", "CustomerId", "OrderDate", "Lines[0].ItemId",
                    "Lines[0].Quantity", "Lines[0].UnitPrice", "Lines[0].DiscountPct",
                ]
            );
    }

    [Theory]
    [InlineData(typeof(CreateSalesOrderCommand))]
    [InlineData(typeof(UpdateSalesOrderCommand))]
    [InlineData(typeof(CancelSalesOrderCommand))]
    [InlineData(typeof(GetSalesOrderListQuery))]
    [InlineData(typeof(GetSalesOrderByIdQuery))]
    [InlineData(typeof(GetSalesOrderHistoryQuery))]
    [InlineData(typeof(SearchSalesOrderItemsQuery))]
    [InlineData(typeof(CalculateSalesOrderQuery))]
    public void Toda_operacion_exige_sucursal_y_no_recibe_alcance_del_cliente(Type request)
    {
        request.Should().BeAssignableTo<IBranchScopedRequest>();
        request.GetProperties()
            .Select(p => p.Name)
            .Should()
            .NotContain(["TenantId", "CompanyId", "BranchId", "UserId", "OrderNumber"]);
    }

    // ── Consultas fallidas de precio e impuestos ─────────────────────────

    [Fact]
    public async Task Si_la_consulta_de_precios_falla_el_pedido_se_rechaza()
    {
        var builder = new BuilderFixture();
        builder
            .Pricing.Setup(p =>
                p.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                batch.Presentations.ToDictionary(
                    key => key,
                    key => key.PackagingLevelId is null
                        ? Result<PresentationPricingResult>.Success(PresentationPricingTestDouble.Of(key, UnitPrice(key.ItemId)))
                        : Result<PresentationPricingResult>.ValidationFailure("Sin precios.")
                )
            );

        var built = await builder.BuildAsync(builder.Box);

        built.Failure!.Error.Should().Be("Sin precios.");
        built.Lines.Should().BeNull();
    }

    [Fact]
    public async Task Los_precios_se_resuelven_en_un_solo_lote_por_presentacion()
    {
        var builder = new BuilderFixture(companyResponsible: false);

        var built = await builder.BuildAsync(null, builder.Box, builder.Box, null);

        built.Failure.Should().BeNull();
        builder.Pricing.Verify(p => p.ResolveManyPresentationsAsync(
            It.Is<PresentationPricingBatchContext>(b => b.Presentations.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
        builder.Pricing.VerifyNoOtherCalls();
    }

    private static PricingResult UnitPrice(Guid itemId) =>
        new(itemId, null, "Precio base", "Precio base", "USD", 1m, null, 1m);

    [Fact]
    public async Task Si_el_impuesto_especial_no_esta_en_el_catalogo_no_hay_resultado()
    {
        var builder = new BuilderFixture();

        var built = await builder.BuildAsync();

        built.Failure!.Error.Should().Be("Código ICE '3021' no encontrado o inactivo.");
        built.Lines.Should().BeNull();
    }

    [Fact]
    public async Task Sin_responsabilidad_de_la_empresa_no_se_aplica_el_ICE_del_item()
    {
        var builder = new BuilderFixture(companyResponsible: false);

        var built = await builder.BuildAsync();

        built.Failure.Should().BeNull();
        var amounts = built.Lines!.Single().Amounts;
        amounts.Taxes.Select(t => t.TaxCode).Should().Equal("2");
        amounts.TaxInclusiveTotal.Should().Be(11.5m);
    }

    /// <summary>Un servicio con ICE configurado y todo lo demás válido.</summary>
    private sealed class BuilderFixture
    {
        private readonly Guid _companyId = Guid.NewGuid();
        private readonly Guid _userId = Guid.NewGuid();
        private readonly BusinessPartner _customer;
        private readonly Item _item;

        private readonly bool _companyResponsible;

        public Mock<IPricingResolver> Pricing { get; } = new();
        public Guid Box { get; }

        public BuilderFixture(bool companyResponsible = true)
        {
            _companyResponsible = companyResponsible;
            _customer = BusinessPartner.Create(
                TenantId, "05", "1710034065", null, "Cliente", _userId
            );
            _item = Item.Create(
                TenantId, "SRV", "Servicio", "Servicio", Guid.NewGuid(), "UNIT",
                ItemTaxConfig.Create("4", "4"), ItemSaleConfig.Create(isForSale: true),
                ItemStockConfig.Create(), _userId, companyId: _companyId, nature: ItemNature.Service
            );
            _item.ReplaceSpecialTaxConfigurations([(SriTaxCategoryCodes.Ice, "3021")], _userId);
            _item.ReplacePackagingLevels(
                [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true), ("CAJA", 2, 6m, "CAJA", null, null, false, false, false)], _userId);
            Box = _item.PackagingLevels.Single(l => l.Level == 2).Id;
            Pricing
                .Setup(p =>
                    p.ResolveManyPresentationsAsync(
                        It.IsAny<PresentationPricingBatchContext>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(
                    new Dictionary<PresentationPriceKey, Result<PresentationPricingResult>>()
                );
        }

        public Task<SalesOrderBuildResult> BuildAsync(params Guid?[] levels)
        {
            var partners = new Mock<IBusinessPartnerRepository>();
            partners
                .Setup(r => r.GetByIdAsync(_customer.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(_customer);
            var roles = new Mock<IBusinessPartnerRoleRepository>();
            roles
                .Setup(r =>
                    r.HasActiveRoleAsync(_customer.Id, RoleType.Customer, It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(true);
            var terms = new Mock<IPaymentTermDefaultResolver>();
            terms
                .Setup(r =>
                    r.ResolveForSaleAsync(_customer.Id, null, It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(
                    Result<PaymentTerm>.Success(
                        PaymentTerm.Create(TenantId, "CON", "Contado", 1, 0, _userId)
                    )
                );
            var items = new Mock<IItemRepository>();
            items
                .Setup(r => r.GetByIdAsync(_item.Id, TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(_item);
            var taxes = new Mock<ISriTaxResolver>();
            taxes
                .Setup(r => r.GetVatRateWithNameAsync("4", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TaxRateResult(15m, "IVA 15%"));
            var preferences = new Mock<IOperationalPreferencesResolver>();
            preferences
                .Setup(r => r.ResolveAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                    new OperationalPreferences(
                        new SalesPosPreferences(true, true, true, 100m, null, false, false, null, null),
                        null!, null!, null!, null!, null!, null!
                    )
                );
            var precision = new Mock<ICompanyPrecisionPolicyProvider>();
            precision
                .Setup(r => r.GetEffectiveAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                    new EffectivePrecisionPolicyDto(
                        "Standard", 4, 4, 2, 2, 6, 6, 6, 0.01m,
                        false, null, null, 2, 2, 2, 2, 2, 2
                    )
                );

            var companyTaxes = new Mock<ICompanySpecialTaxResponsibilityRepository>();
            companyTaxes
                .Setup(r =>
                    r.GetResponsibleSriTaxCategoryCodesAsync(
                        _companyId,
                        TenantId,
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(_companyResponsible ? [SriTaxCategoryCodes.Ice] : []);

            var sut = new SalesOrderLineBuilder(
                partners.Object,
                roles.Object,
                terms.Object,
                items.Object,
                Mock.Of<IWarehouseRepository>(),
                Pricing.Object,
                taxes.Object,
                preferences.Object,
                precision.Object,
                companyTaxes.Object,
                Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
                Mock.Of<ICurrentCompany>(c => c.CompanyId == _companyId),
                Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId)
            );
            return sut.BuildAsync(
                new SalesOrderContent(
                    new DateOnly(2026, 11, 27),
                    _customer.Id,
                    null,
                    null,
                    levels.DefaultIfEmpty()
                        .Select(level => new SalesOrderLineInput(null, _item.Id, 1m, 10m, PackagingLevelId: level))
                        .ToList()
                ),
                default
            );
        }
    }
}
