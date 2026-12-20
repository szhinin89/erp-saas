using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Purchases;
using ERP.Application.Modules.Purchases.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.Purchases.Interfaces;
using ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Purchases;

public sealed class PurchaseHistoricalPurchaseCostDtoTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();

    private static PurchaseInvoice Draft(decimal quantity = 10m, decimal price = 1.5m,
        decimal factor = 1m, decimal discount = 0m, int originalDecimals = 6)
    {
        var invoice = PurchaseInvoice.CreateDraft(TenantId, Guid.NewGuid(), BranchId,
            Guid.NewGuid(), "OV-C", "1791352688001", "01", "001-001-000000101",
            new DateOnly(2026, 12, 6), UserId, Guid.NewGuid(), "Contado", 1, 0,
            globalWarehouseId: Guid.NewGuid());
        var line = PurchaseInvoiceDetail.Create(invoice.Id, TenantId, "C", quantity, price,
            "4", "UNIT", itemId: ItemId, conversionFactor: factor, discountPct: discount,
            unitCostDecimals: originalDecimals);
        line.ApplyTaxes("4", 15m, "IVA", "3054", 10m, "ICE");
        invoice.ReplaceLines([line], UserId);
        return invoice;
    }

    private static void Confirm(PurchaseInvoice invoice, bool capitalized) =>
        invoice.Confirm(UserId, capitalized ? new HashSet<Guid> { ItemId } : new HashSet<Guid>(),
            new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product });

    [Theory]
    [InlineData(false, false, 1.5, 15)]
    [InlineData(false, true, 1.5, 15)]
    [InlineData(true, false, 1.65, 16.5)]
    [InlineData(true, true, 1.65, 16.5)]
    public void Historical_detail_separates_purchase_and_frozen_inventory_costs(
        bool capitalized, bool cancelled, double inventoryCost, double total)
    {
        var invoice = Draft();
        Confirm(invoice, capitalized); // false reproduces the pre-ADR-054 acquisition-cost snapshot.
        if (cancelled) invoice.Cancel("Prueba", UserId);
        var dto = PurchaseMapper.ToDto(invoice, unitCostDecimals: 6).Lines.Single();
        dto.PurchaseUnitCost.Should().Be(1.5m);
        dto.LandedUnitCost.Should().Be((decimal)inventoryCost);
        dto.TotalLineCost.Should().Be((decimal)total);
        invoice.Lines.Single().LandedUnitCost.Should().Be((decimal)inventoryCost);
    }

    [Fact]
    public void Presentation_discount_and_distributed_cost_use_existing_acquisition_authority()
    {
        var invoice = Draft(quantity: 2, price: 9, factor: 6, discount: 10);
        invoice.ReplaceCostDistribution(new PurchaseCostDistributionChange(Guid.NewGuid(), 0,
            PurchaseCostType.Freight, 1.8m, [invoice.Lines.Single().Id], null),
            new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product }, UserId);
        Confirm(invoice, true);
        var dto = PurchaseMapper.ToDto(invoice, unitCostDecimals: 6).Lines.Single();
        dto.PurchaseUnitCost.Should().Be(1.5m); // (16.20 net + 1.80 freight) / 12 base units.
        dto.LandedUnitCost.Should().Be(1.635m);
        dto.TotalLineCost.Should().Be(19.62m);
        dto.DiscountAmount.Should().Be(1.8m);
        dto.IceAmount.Should().Be(1.62m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Zero_cost_remains_zero_in_confirmed_and_cancelled_detail(bool cancelled)
    {
        var invoice = Draft(price: 0);
        Confirm(invoice, true);
        if (cancelled) invoice.Cancel("Prueba", UserId);
        var dto = PurchaseMapper.ToDto(invoice, unitCostDecimals: 6).Lines.Single();
        dto.PurchaseUnitCost.Should().Be(0m);
        dto.LandedUnitCost.Should().Be(0m);
        dto.TotalLineCost.Should().Be(0m);
    }

    [Fact]
    public async Task Detail_uses_effective_presentation_precision_without_mutating_frozen_costs_or_taxes()
    {
        var invoice = Draft(quantity: 3, price: 1.2345m, originalDecimals: 4);
        Confirm(invoice, false);
        var before = invoice.Lines.Single();
        var taxes = before.Taxes.Select(t => (t.TaxableBase, t.TaxAmount)).ToArray();
        var repo = new Mock<IPurchaseInvoiceRepository>();
        repo.Setup(r => r.GetByIdAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
        var precision = new Mock<ICompanyPrecisionPolicyProvider>();
        precision.Setup(p => p.GetEffectiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(PrecisionPolicyTestDouble.DefaultDto() with { UnitCostDecimals = 8 });
        var handler = new GetPurchaseByIdHandler(repo.Object, Mock.Of<IPurchaseReceptionDocumentRepository>(),
            Mock.Of<IItemRepository>(), Mock.Of<ICurrentTenant>(t => t.TenantId == TenantId),
            Mock.Of<ICurrentBranch>(b => b.BranchId == BranchId), precision.Object);
        var result = await handler.Handle(new GetPurchaseByIdQuery(invoice.Id), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(result.Error);
        var dto = result.Value!.Lines.Single();
        dto.PurchaseUnitCost.Should().Be(1.23333333m);
        dto.LandedUnitCost.Should().Be(1.2333m);
        before.TotalLineCost.Should().Be(3.7m);
        before.Taxes.Select(t => (t.TaxableBase, t.TaxAmount)).Should().Equal(taxes);
        precision.Verify(p => p.GetEffectiveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Draft_preserves_existing_costs_and_unresolved_precision_is_not_invented()
    {
        var invoice = Draft();
        var dto = PurchaseMapper.ToDto(invoice, unitCostDecimals: 6).Lines.Single();
        dto.PurchaseUnitCost.Should().Be(1.5m);
        dto.LandedUnitCost.Should().Be(1.5m);
        invoice.Status.Should().Be(PurchaseStatus.Draft);
        PurchaseMapper.ToDto(invoice).Lines.Single().PurchaseUnitCost.Should().BeNull();
    }
}
