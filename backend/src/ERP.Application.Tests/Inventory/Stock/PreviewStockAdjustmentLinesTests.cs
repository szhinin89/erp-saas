using ERP.Application.Common;
using ERP.Application.Modules.Inventory.Stock.UseCases.CreateStockAdjustment;
using ERP.Application.Modules.Inventory.Stock.UseCases.PreviewStockAdjustmentLines;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Inventory.Stock;

/// <summary>
/// ADR-053 §21 — vista previa de líneas de ajuste: misma resolución que el guardado (presentación,
/// factor y cantidad base exacta), sin persistir nada.
/// </summary>
public sealed class PreviewStockAdjustmentLinesTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static Item ItemWithThird()
    {
        var item = Item.Create(
            TenantId,
            "SKU-ADJ",
            "Item",
            "Item de prueba",
            Guid.NewGuid(),
            "KG",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(),
            ItemStockConfig.Create(),
            UserId,
            companyId: CompanyId
        );
        item.ReplacePackagingLevels(
            [
                ("KG", 1, 1m, "KG", null, null, true, true, true),
                ("TERCIO", 2, 0.333333m, "TER", null, null, false, false, false),
            ],
            UserId
        );
        return item;
    }

    private static PreviewStockAdjustmentLinesHandler Handler(Item item)
    {
        var items = new Mock<IItemRepository>();
        items.Setup(r => r.GetByIdAsync(item.Id, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(item);
        return new(
            items.Object,
            PrecisionPolicyTestDouble.Mock(),
            Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
            Mock.Of<ICurrentCompany>(c => c.CompanyId == CompanyId)
        );
    }

    [Fact]
    public async Task Devuelve_la_cantidad_base_exacta_y_el_costo_de_cada_linea()
    {
        var item = ItemWithThird();
        var third = item.PackagingLevels.Single(p => p.UomCode == "TER").Id;

        var result = await Handler(item).Handle(
            new PreviewStockAdjustmentLinesQuery(
                [new CreateStockAdjustmentLineInput(item.Id, "Item", third, 1.5m, 2m, null)]
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.Error);
        var line = result.Value!.Single();
        line.QuantityInBaseUom.Value.Should().Be(0.4999995m);
        line.ConversionFactor.Should().Be(0.333333m);
        line.TotalCost.Should().Be(0.999999m);
    }

    [Fact]
    public async Task Una_linea_invalida_responde_el_mismo_error_que_el_guardado()
    {
        var item = ItemWithThird();

        var result = await Handler(item).Handle(
            new PreviewStockAdjustmentLinesQuery(
                [new CreateStockAdjustmentLineInput(item.Id, "Item", Guid.NewGuid(), 1m, null, null)]
            ),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("presentación seleccionada");
    }
}
