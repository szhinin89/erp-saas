using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Inventory.Stock.Availability;
using ERP.Application.Modules.Sales.Behaviors;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using MediatR;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// PEDIDOS-VENTA-V1 F1-B — decisiones sin base de datos: situación de facturación, controles
/// previos a los comandos de Facturación y existencia informativa.
/// </summary>
public sealed class SalesOrderInvoicingHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly ICurrentTenant Tenant =
        Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId);
    private static readonly ICurrentCompany Company =
        Mock.Of<ICurrentCompany>(c => c.CompanyId == CompanyId);
    private static readonly ICurrentBranch Branch =
        Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId);

    // ── Situación de facturación ─────────────────────────────────────────

    [Theory]
    [InlineData(SalesInvoiceStatus.Draft, "Draft", false, false)]
    [InlineData(SalesInvoiceStatus.Authorized, "Invoiced", false, false)]
    [InlineData(SalesInvoiceStatus.Cancelled, "Annulled", true, false)]
    public void El_estado_deriva_de_la_factura_y_un_borrador_no_es_facturado(
        SalesInvoiceStatus status,
        string state,
        bool canEdit,
        bool canCancel
    )
    {
        var order = Order();
        var billing = SalesOrderBillingDto.From(order.Status, [Linked(order, status)]);

        billing.State.Should().Be(state);
        billing.CanEdit.Should().Be(canEdit);
        billing.CanCancel.Should().Be(canCancel);
    }

    [Fact]
    public void Un_vinculo_liberado_deja_el_pedido_libre_y_conserva_la_historia_anulada()
    {
        var order = Order();
        var released = Linked(order, SalesInvoiceStatus.Draft);
        released.Link.Release("No procede", Guid.NewGuid());
        var annulled = Linked(order, SalesInvoiceStatus.Cancelled);
        annulled.Link.CloseAsInvoiceCancelled(Guid.NewGuid());

        var free = SalesOrderBillingDto.From(order.Status, [released]);
        var withHistory = SalesOrderBillingDto.From(order.Status, [released, annulled]);

        free.Should().Be(new SalesOrderBillingDto("None", null, null, true, true, "NotInvoiced"));
        withHistory.CanCancel.Should().BeFalse("tuvo una factura autorizada");
        withHistory.CanEdit.Should().BeTrue();
    }

    [Theory]
    [InlineData(SalesInvoiceStatus.Draft, "SALES_ORDER_HAS_ACTIVE_INVOICE")]
    [InlineData(SalesInvoiceStatus.Authorized, "SALES_ORDER_HAS_INVOICE_HISTORY")]
    [InlineData(SalesInvoiceStatus.Cancelled, "SALES_ORDER_HAS_INVOICE_HISTORY")]
    public async Task No_se_cancela_un_pedido_con_factura(SalesInvoiceStatus status, string code)
    {
        var order = Order();
        var orders = new Mock<ISalesOrderRepository>();
        orders
            .Setup(r => r.GetByIdAsync(TenantId, BranchId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        var links = new Mock<ISalesOrderInvoiceLinkRepository>();
        links
            .Setup(r => r.GetByOrdersAsync(
                TenantId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Linked(order, status)]);
        var handler = new CancelSalesOrderHandler(
            orders.Object, links.Object, Tenant, Branch,
            Mock.Of<ICurrentUser>(u => u.UserId == Guid.NewGuid()));

        var result = await handler.Handle(new(order.Id, 0, "motivo"), default);

        result.Code.Should().Be(code);
        order.Status.Should().Be(SalesOrderStatus.Draft);
        orders.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Controles previos a Facturación ──────────────────────────────────

    [Fact]
    public async Task Una_venta_directa_pasa_sin_bloqueos_ni_comparaciones()
    {
        var guard = new GuardFixture(linked: false);

        var update = await guard.UpdateAsync(guard.Command(quantity: 99m));
        var discount = await guard.DiscountAsync();
        var authorize = await guard.AuthorizeAsync();

        new[] { update, discount, authorize }.Should().OnlyContain(r => r.IsSuccess);
        guard.Passed.Should().Be(3);
        guard.Links.Verify(
            r => r.LockInvoiceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        guard.Links.Verify(
            r => r.GetCommercialDataAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Con_origen_en_pedido_se_admite_completar_cobro_y_fecha()
    {
        var guard = new GuardFixture();

        var result = await guard.UpdateAsync(
            guard.Command() with
            {
                IssueDate = new DateOnly(2026, 11, 20),
                DueDate = new DateOnly(2026, 12, 20),
                Payments = [new SalesPaymentInput(Guid.NewGuid(), 1m)],
            }
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        guard.Released.Should().Be(1, "la exclusión se libera al terminar la operación");
    }

    public static TheoryData<string> CommercialChanges =>
        ["customer", "term", "quantity", "price", "discount", "warehouse", "packaging", "item",
            "description", "vat", "added"];

    [Theory]
    [MemberData(nameof(CommercialChanges))]
    public async Task Cualquier_cambio_comercial_se_rechaza(string change)
    {
        var guard = new GuardFixture();
        var command = guard.Command();
        var line = command.Lines[0];
        command = change switch
        {
            "customer" => command with { CustomerId = Guid.NewGuid() },
            "term" => command with { PaymentTermId = Guid.NewGuid() },
            "quantity" => command with { Lines = [line with { Quantity = 3m }] },
            "price" => command with { Lines = [line with { UnitPrice = 9.99m }] },
            "discount" => command with { Lines = [line with { DiscountPct = 1m }] },
            "warehouse" => command with { Lines = [line with { WarehouseId = Guid.NewGuid() }] },
            "packaging" => command with { Lines = [line with { PackagingLevelId = Guid.NewGuid() }] },
            "item" => command with { Lines = [line with { ItemId = Guid.NewGuid() }] },
            "description" => command with { Lines = [line with { Description = "Otro" }] },
            "vat" => command with { Lines = [line with { VatCode = "0" }] },
            _ => command with { Lines = [line, line] },
        };

        var result = await guard.UpdateAsync(command);

        result.Code.Should().Be(ApiResponseCodes.SalesOrders.CommercialDataLocked);
        guard.Passed.Should().Be(0);
    }

    /// <summary>
    /// SALES-OPERATIONAL-PRECISION-01: en una factura con origen en pedido, una cantidad o un
    /// porcentaje fuera de la escala de la empresa sigue respondiendo con el bloqueo comercial del
    /// pedido (el guard corre antes del handler): la nueva validación de escala no lo sustituye.
    /// </summary>
    [Fact]
    public async Task Con_origen_en_pedido_valores_fuera_de_escala_conservan_el_bloqueo_comercial()
    {
        var guard = new GuardFixture();
        var command = guard.Command();

        var update = await guard.UpdateAsync(
            command with { Lines = [command.Lines[0] with { Quantity = 2.00001m }] }
        );
        var discount = await guard.DiscountAsync(5.001m);

        update.Code.Should().Be(ApiResponseCodes.SalesOrders.CommercialDataLocked);
        discount.Code.Should().Be(ApiResponseCodes.SalesOrders.CommercialDataLocked);
        guard.Passed.Should().Be(0);
    }

    [Fact]
    public async Task El_descuento_global_se_rechaza_y_la_autorizacion_vigente_continua()
    {
        var guard = new GuardFixture();

        var discount = await guard.DiscountAsync();
        var authorize = await guard.AuthorizeAsync();

        discount.Code.Should().Be(ApiResponseCodes.SalesOrders.CommercialDataLocked);
        authorize.IsSuccess.Should().BeTrue();
        guard.Passed.Should().Be(1);
    }

    [Fact]
    public async Task Un_borrador_liberado_no_se_modifica_ni_se_autoriza()
    {
        var guard = new GuardFixture();
        guard.Link.Release("Motivo", Guid.NewGuid());

        var results = new[]
        {
            await guard.UpdateAsync(guard.Command()),
            await guard.DiscountAsync(),
            await guard.AuthorizeAsync(),
        };

        results.Should().OnlyContain(r => r.Code == ApiResponseCodes.SalesOrders.InvoiceReleased);
        guard.Passed.Should().Be(0);
    }

    // ── Existencia informativa ───────────────────────────────────────────

    // INVENTORY-AVAILABILITY-SSOT-02 — la existencia sale del lector único de disponibilidad.

    [Fact]
    public async Task La_existencia_usa_la_presentacion_y_no_confunde_error_con_cero()
    {
        var stock = new StockFixture();

        var result = await stock.Handle(
            new(stock.Product.Id, stock.Warehouse.Id),
            new(stock.Service.Id, null),
            new(Guid.NewGuid(), stock.Warehouse.Id),
            new(stock.Product.Id, stock.Warehouse.Id, Guid.NewGuid()),
            new(stock.Product.Id, null));
        var foreign = await stock.Handler().Handle(
            new([new(stock.Product.Id, Guid.NewGuid())]), default);

        result.Value!.Select(l => l.Status)
            .Should()
            .Equal("Available", "NotTracked", "Unavailable", "Unavailable", "Unavailable");
        result.Value![0].Quantity.Should().Be(0m, "sin registro de existencias el saldo es cero");
        result.Value![0].BaseQuantity.Should().Be(new ExactDecimal(0m));
        result.Value!.Skip(1).Should().OnlyContain(l => l.Quantity == null && l.BaseQuantity == null);
        foreign.IsSuccess.Should().BeFalse("la bodega está fuera del alcance de la sucursal");
        stock.Reads.Should().ContainSingle()
            .Which.Should().Equal(new InventoryAvailabilityKey(stock.Product.Id, stock.Warehouse.Id));
    }

    [Fact]
    public async Task Una_sola_lectura_agrupada_resuelve_repetidas_y_presentaciones_en_orden()
    {
        var stock = new StockFixture();
        stock.Set(stock.Product, stock.Warehouse, physical: 30m, reserved: 5m);
        stock.Set(stock.Second, stock.Warehouse, physical: 7m, reserved: 0m);
        var box = stock.Product.PackagingLevels.Single(p => p.UomCode == "CJ").Id;

        var result = await stock.Handle(
            new(stock.Second.Id, stock.Warehouse.Id),
            new(stock.Product.Id, stock.Warehouse.Id, box),
            new(stock.Product.Id, stock.Warehouse.Id),
            new(stock.Second.Id, stock.Warehouse.Id),
            new(stock.Product.Id, stock.Warehouse.Id, box));

        result.Value!.Select(l => (l.Quantity, l.UomCode, l.BaseQuantity!.Value.Value, l.BaseUomCode))
            .Should()
            .Equal(
                (7m, "UNIT", 7m, "UNIT"),
                (2.08m, "CJ", 25m, "UNIT"),
                (25m, "UNIT", 25m, "UNIT"),
                (7m, "UNIT", 7m, "UNIT"),
                (2.08m, "CJ", 25m, "UNIT"));
        stock.Items.Verify(
            r => r.GetByIdsWithCommercialIdentityAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), TenantId,
                It.IsAny<CancellationToken>()),
            Times.Once);
        stock.Items.VerifyNoOtherCalls();
        stock.Reads.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new[]
            {
                new InventoryAvailabilityKey(stock.Second.Id, stock.Warehouse.Id),
                new InventoryAvailabilityKey(stock.Product.Id, stock.Warehouse.Id),
            });
    }

    [Fact]
    public async Task El_saldo_negativo_y_las_reservas_conservan_la_base_real_sin_sumar_el_pedido()
    {
        var stock = new StockFixture();
        stock.Set(stock.Product, stock.Warehouse, physical: 4m, reserved: 9m);
        var box = stock.Product.PackagingLevels.Single(p => p.UomCode == "CJ").Id;

        var result = await stock.Handle(
            new(stock.Product.Id, stock.Warehouse.Id),
            new(stock.Product.Id, stock.Warehouse.Id, box));

        result.Value!.Should().OnlyContain(l => l.Status == "Available");
        result.Value![0].BaseQuantity.Should().Be(new ExactDecimal(-5m));
        result.Value![0].Quantity.Should().Be(-5m);
        result.Value![1].BaseQuantity.Should().Be(new ExactDecimal(-5m));
        result.Value![1].Quantity.Should().Be(
            BaseUnitQuantity.CompletePresentations(-5m, 12m, 2),
            "la conversión vigente redondea hacia abajo con la precisión de cantidades");
    }

    [Fact]
    public async Task Productos_ajenos_servicios_y_pares_no_determinables_no_son_cero_ni_consultan()
    {
        var stock = new StockFixture();
        var foreign = Product("AJN", Guid.NewGuid());
        stock.Load(foreign);

        var result = await stock.Handle(
            new(foreign.Id, stock.Warehouse.Id),
            new(stock.Service.Id, stock.Warehouse.Id));
        var readsWithoutPairs = stock.Reads.Count;
        // El lector omite un par válido para Ventas pero no determinable: nunca cero ficticio.
        stock.Omit = true;
        var notDetermined = await stock.Handle(new SalesOrderStockLineInput(stock.Product.Id, stock.Warehouse.Id));

        result.Value!.Select(l => l.Status).Should().Equal("Unavailable", "NotTracked");
        readsWithoutPairs.Should().Be(0, "sin pares válidos no se consultan existencias");
        stock.Reads.Should().ContainSingle();
        notDetermined.Value![0].Should().Be(SalesOrderStockLineDto.Without("Unavailable"));
    }

    [Fact]
    public async Task Doscientas_lineas_se_responden_completas_con_una_sola_lectura()
    {
        var stock = new StockFixture();
        stock.Set(stock.Product, stock.Warehouse, physical: 10m, reserved: 0m);
        var lines = Enumerable.Range(0, GetSalesOrderStockValidator.MaxLines)
            .Select(i => new SalesOrderStockLineInput(
                i % 2 == 0 ? stock.Product.Id : stock.Service.Id, stock.Warehouse.Id))
            .ToArray();

        var result = await stock.Handle(lines);

        result.Value!.Should().HaveCount(GetSalesOrderStockValidator.MaxLines);
        result.Value!.Where((_, i) => i % 2 == 0).Should().OnlyContain(l => l.Quantity == 10m);
        result.Value!.Where((_, i) => i % 2 == 1).Should().OnlyContain(l => l.Status == "NotTracked");
        stock.Reads.Should().ContainSingle().Which.Should().ContainSingle();
    }

    private static Item Product(string code, Guid companyId, ItemNature nature = ItemNature.Product)
    {
        var item = Item.Create(
            TenantId, code, code, code, Guid.NewGuid(), "UNIT",
            ItemTaxConfig.Create("4", "4"), ItemSaleConfig.Create(isForSale: true),
            ItemStockConfig.Create(), Guid.NewGuid(), companyId: companyId,
            nature: nature
        );
        if (nature == ItemNature.Product)
            item.ReplacePackagingLevels(
                [
                    ("Unidad", 1, 1m, "UNIT", null, null, true, true, true),
                    ("Caja", 2, 12m, "CJ", null, null, false, false, false),
                ],
                Guid.NewGuid()
            );
        return item;
    }

    private sealed class StockFixture
    {
        private readonly List<Item> _loaded = [];
        private readonly Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot> _stock = [];
        private readonly Mock<IWarehouseRepository> _warehouses = new();
        private readonly Mock<IInventoryAvailabilityReader> _availability = new();

        public StockFixture()
        {
            Product = SalesOrderInvoicingHandlerTests.Product("PRD", CompanyId);
            Second = SalesOrderInvoicingHandlerTests.Product("PRD2", CompanyId);
            Service = SalesOrderInvoicingHandlerTests.Product("SRV", CompanyId, ItemNature.Service);
            Warehouse = ERP.Domain.Modules.Inventory.Entities.Warehouse.Create(
                TenantId, BranchId, "Principal", "B1", null, null, null, null, null, null, null, null,
                null, Guid.NewGuid(), CompanyId);
            _loaded.AddRange([Product, Second, Service]);
            Items
                .Setup(r => r.GetByIdsWithCommercialIdentityAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(), TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<Guid> ids, Guid _, CancellationToken _) =>
                    _loaded.Where(i => ids.Contains(i.Id)).ToList());
            _warehouses
                .Setup(r => r.GetByIdForCompanyAsync(
                    TenantId, CompanyId, Warehouse.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Warehouse);
            _availability
                .Setup(r => r.ReadManyAsync(
                    TenantId, CompanyId, It.IsAny<IReadOnlyCollection<InventoryAvailabilityKey>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, Guid _, IReadOnlyCollection<InventoryAvailabilityKey> keys,
                    CancellationToken _) =>
                {
                    Reads.Add(keys.ToList());
                    // Contrato del lector: par válido sin registro → cero; par no determinable → omitido.
                    return Omit
                        ? new Dictionary<InventoryAvailabilityKey, InventoryAvailabilitySnapshot>()
                        : keys.ToDictionary(k => k, k => _stock.GetValueOrDefault(k)
                            ?? new InventoryAvailabilitySnapshot(k, 0m, 0m, false));
                });
        }

        public Item Product { get; }
        public Item Second { get; }
        public Item Service { get; }
        public Warehouse Warehouse { get; }
        public Mock<IItemRepository> Items { get; } = new();
        public List<List<InventoryAvailabilityKey>> Reads { get; } = [];
        public bool Omit { get; set; }

        public void Load(Item item) => _loaded.Add(item);

        public void Set(Item item, Warehouse warehouse, decimal physical, decimal reserved)
        {
            var key = new InventoryAvailabilityKey(item.Id, warehouse.Id);
            _stock[key] = new InventoryAvailabilitySnapshot(key, physical, reserved, true);
        }

        public GetSalesOrderStockHandler Handler() =>
            new(_availability.Object, Items.Object, _warehouses.Object, Precision(), Tenant, Company,
                Branch);

        public Task<Result<IReadOnlyList<SalesOrderStockLineDto>>> Handle(
            params SalesOrderStockLineInput[] lines
        ) => Handler().Handle(new(lines), default);
    }

    [Theory]
    [InlineData(typeof(GetSalesOrderStockQuery))]
    [InlineData(typeof(GetSalesOrderInvoicesQuery))]
    [InlineData(typeof(GetSalesInvoiceOrderOriginQuery))]
    [InlineData(typeof(PreviewSalesOrderInvoiceQuery))]
    [InlineData(typeof(CreateSalesOrderInvoiceCommand))]
    [InlineData(typeof(ReleaseSalesOrderInvoiceCommand))]
    public void Toda_operacion_exige_sucursal_y_no_recibe_alcance_del_cliente(Type request)
    {
        request.Should().BeAssignableTo<IBranchScopedRequest>();
        request.GetProperties()
            .Select(p => p.Name)
            .Should()
            .NotContain(["TenantId", "CompanyId", "BranchId", "UserId"]);
    }

    // ── Utilidades ───────────────────────────────────────────────────────

    private static ICompanyPrecisionPolicyProvider Precision()
    {
        var precision = new Mock<ICompanyPrecisionPolicyProvider>();
        precision
            .Setup(r => r.GetEffectiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new EffectivePrecisionPolicyDto(
                    "Standard", 4, 4, 2, 2, 6, 6, 6, 0.01m,
                    false, null, null, 2, 2, 2, 2, 2, 2));
        return precision.Object;
    }

    private static SalesOrder Order() =>
        SalesOrder.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            "PED-00000001",
            new SalesOrderHeader(
                new DateOnly(2026, 11, 28),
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

    private static SalesOrderLinkedInvoice Linked(SalesOrder order, SalesInvoiceStatus status) =>
        new(
            SalesOrderInvoiceLink.Create(order, Guid.NewGuid(), Guid.NewGuid()),
            "DRAFT-1",
            new DateOnly(2026, 11, 28),
            status
        );

    private sealed class GuardFixture
    {
        private readonly Guid _invoiceId;
        private readonly SalesInvoiceCommercialData _data = new(
            BranchId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            [
                new SalesInvoiceCommercialLine(
                    Guid.NewGuid(), "Producto", Guid.NewGuid(), null, 2m, 10m, 0m, "4"),
            ]
        );

        public Mock<ISalesOrderInvoiceLinkRepository> Links { get; } = new();
        public SalesOrderInvoiceLink Link { get; }
        public int Passed { get; private set; }
        public int Released { get; private set; }

        public GuardFixture(bool linked = true)
        {
            Link = SalesOrderInvoiceLink.Create(Order(), Guid.NewGuid(), Guid.NewGuid());
            _invoiceId = Link.InvoiceId;
            Links
                .Setup(r => r.GetByInvoiceAsync(TenantId, _invoiceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(linked ? new SalesInvoiceOrderOrigin(Link, "PED-00000001") : null);
            Links
                .Setup(r => r.LockInvoiceAsync(_invoiceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new Exclusion(() => Released++));
            Links
                .Setup(r => r.GetCommercialDataAsync(
                    TenantId, _invoiceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(_data);
        }

        public UpdateSalesDraftCommand Command(decimal quantity = 2m)
        {
            var line = _data.Lines[0];
            return new(
                _invoiceId,
                _data.CustomerId,
                new DateOnly(2026, 11, 28),
                [
                    new SalesLineInput(
                        line.ItemId, line.Description, quantity, line.UnitPrice, line.VatCode,
                        WarehouseId: line.WarehouseId),
                ],
                PaymentTermId: _data.PaymentTermId
            );
        }

        public Task<Result<SalesInvoiceDto>> UpdateAsync(UpdateSalesDraftCommand command) =>
            new SalesOrderInvoiceUpdateGuardBehavior(Links.Object, Precision(), Tenant, Branch)
                .Handle(command, Next, default);

        public Task<Result<SalesInvoiceDto>> DiscountAsync(decimal pct = 5m) =>
            new SalesOrderInvoiceDiscountGuardBehavior(Links.Object, Tenant, Branch)
                .Handle(new(_invoiceId, pct), Next, default);

        public Task<Result<SalesInvoiceDto>> AuthorizeAsync() =>
            new SalesOrderInvoiceAuthorizationGuardBehavior(Links.Object, Tenant, Branch)
                .Handle(new(_invoiceId), Next, default);

        private Task<Result<SalesInvoiceDto>> Next(CancellationToken ct = default)
        {
            Passed++;
            return Task.FromResult(Result<SalesInvoiceDto>.Success(null!));
        }

        private sealed class Exclusion(Action release) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                release();
                return ValueTask.CompletedTask;
            }
        }
    }
}
