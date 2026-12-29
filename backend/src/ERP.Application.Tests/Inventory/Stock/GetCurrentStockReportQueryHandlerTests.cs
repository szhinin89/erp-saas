using ERP.Application.Common;
using ERP.Application.Modules.Inventory.Stock.UseCases.GetCurrentStockReport;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Inventory.Stock;

/// <summary>
/// INVENTORY-AVAILABILITY-SSOT-06 — el reporte de stock expone física, reservada y disponible
/// tal como las guarda <see cref="CurrentStock"/>, sin lector adicional ni recálculo, y conserva
/// estado físico, costo promedio y valoración.
/// </summary>
public sealed class GetCurrentStockReportQueryHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static Warehouse CreateWarehouse(string name) =>
        Warehouse.Create(TenantId, Guid.NewGuid(), name, "W" + name[..1], null, null, null, null,
            null, null, null, null, null, UserId, CompanyId);

    private static Item CreateItem(string sku, decimal? minStock = null) =>
        Item.Create(TenantId, sku, "Producto " + sku, "Producto " + sku, Guid.NewGuid(), "UNIT",
            ItemTaxConfig.Create("10", "10"), ItemSaleConfig.Create(),
            ItemStockConfig.Create(minStockQty: minStock), UserId, companyId: CompanyId);

    private static CurrentStock Stock(Item item, Warehouse wh, decimal qty, decimal unitCost, decimal reserve = 0m, decimal exitAfterReserve = 0m)
    {
        var s = CurrentStock.Create(TenantId, item.Id, wh.Id, UserId, CompanyId);
        if (qty > 0) s.ApplyMovement(qty, UserId, unitCost);
        if (reserve > 0) s.Reserve(reserve, UserId);
        if (exitAfterReserve > 0) s.ApplyMovement(-exitAfterReserve, UserId, unitCost);
        return s;
    }

    private static async Task<IReadOnlyList<StockReportRowDto>> Run(
        IReadOnlyList<CurrentStock> stocks, IReadOnlyList<Item> items, IReadOnlyList<Warehouse> warehouses)
    {
        var stockRepo = new Mock<IStockRepository>(MockBehavior.Strict);
        stockRepo.Setup(r => r.GetForReportAsync(TenantId, null, It.IsAny<CancellationToken>())).ReturnsAsync(stocks);
        var whRepo = new Mock<IWarehouseRepository>();
        whRepo.Setup(r => r.GetAsync(TenantId, null, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(warehouses);
        var itemRepo = new Mock<IItemRepository>();
        itemRepo.Setup(r => r.GetByIdsLightAsync(It.IsAny<IReadOnlyCollection<Guid>>(), TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(items);
        var tenant = new Mock<ICurrentTenant>();
        tenant.Setup(t => t.TenantId).Returns(TenantId);

        var result = await new GetCurrentStockReportQueryHandler(stockRepo.Object, whRepo.Object, itemRepo.Object, tenant.Object)
            .Handle(new GetCurrentStockReportQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        stockRepo.Verify(r => r.GetForReportAsync(TenantId, null, It.IsAny<CancellationToken>()), Times.Once);
        return result.Value!;
    }

    [Fact]
    public async Task Expone_fisica_reservada_y_disponible_de_CurrentStock_conservando_estado_costo_y_valor()
    {
        var wh = CreateWarehouse("Matriz");
        var reserved = CreateItem("A-RES");
        var zeroAvailable = CreateItem("B-ZERO", minStock: 2m);
        var negative = CreateItem("C-NEG");
        var empty = CreateItem("D-EMPTY");
        var stocks = new[]
        {
            Stock(reserved, wh, 10.125m, 2m, reserve: 3.5m),
            Stock(zeroAvailable, wh, 5m, 4m, reserve: 5m),
            Stock(negative, wh, 5m, 1m, reserve: 5m, exitAfterReserve: 3m),
            Stock(empty, wh, 0m, 0m),
        };

        var rows = (await Run(stocks, [reserved, zeroAvailable, negative, empty], [wh]))
            .ToDictionary(r => r.Sku);

        rows["A-RES"].Quantity.Value.Should().Be(10.125m);
        rows["A-RES"].ReservedQuantity.Value.Should().Be(3.5m);
        rows["A-RES"].AvailableQuantity.Value.Should().Be(6.625m);
        rows["A-RES"].AverageCost.Should().Be(2m);
        rows["A-RES"].StockValue.Should().Be(20.25m);
        rows["A-RES"].Status.Should().Be(StockReportStatus.Disponible);

        // Existencia física positiva con disponible cero: el estado físico no se altera por la reserva.
        rows["B-ZERO"].Quantity.Value.Should().Be(5m);
        rows["B-ZERO"].ReservedQuantity.Value.Should().Be(5m);
        rows["B-ZERO"].AvailableQuantity.Value.Should().Be(0m);
        rows["B-ZERO"].StockValue.Should().Be(20m);
        rows["B-ZERO"].Status.Should().Be(StockReportStatus.Disponible);

        rows["C-NEG"].Quantity.Value.Should().Be(2m);
        rows["C-NEG"].ReservedQuantity.Value.Should().Be(5m);
        rows["C-NEG"].AvailableQuantity.Value.Should().Be(-3m);
        rows["C-NEG"].Status.Should().Be(StockReportStatus.Disponible);

        rows["D-EMPTY"].Quantity.Value.Should().Be(0m);
        rows["D-EMPTY"].ReservedQuantity.Value.Should().Be(0m);
        rows["D-EMPTY"].AvailableQuantity.Value.Should().Be(0m);
        rows["D-EMPTY"].Status.Should().Be(StockReportStatus.SinStock);
    }

    [Fact]
    public async Task Solo_devuelve_pares_producto_bodega_existentes_sin_generar_combinaciones()
    {
        var whA = CreateWarehouse("Alfa");
        var whB = CreateWarehouse("Beta");
        var p1 = CreateItem("P1");
        var p2 = CreateItem("P2");
        var stocks = new[] { Stock(p1, whA, 1m, 1m), Stock(p1, whB, 2m, 1m), Stock(p2, whB, 3m, 1m) };

        var rows = await Run(stocks, [p1, p2], [whA, whB]);

        rows.Select(r => (r.Sku, r.WarehouseName)).Should().Equal(
            ("P1", "Alfa"), ("P1", "Beta"), ("P2", "Beta"));
    }
}
