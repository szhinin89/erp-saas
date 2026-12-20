using FluentAssertions;

namespace ERP.Infrastructure.Tests.Modules.Purchases.PurchaseReception;

public sealed partial class ResolvePurchaseReceptionLinesIntegrationTests
{
    /// <summary>
    /// OV-OBS-03 — unicidad por producto + unidad + factor: la caja x12 puede usar la misma unidad que la
    /// unidad base (factor 1) y el índice <c>uq_item_packaging_uom_base_quantity</c> la acepta.
    /// </summary>
    [Fact]
    public async Task Box_presentation_with_the_base_unit_uom_is_created_as_a_distinct_presentation()
    {
        var document = await LoadAsync(await ReceiveInvoiceAsync());
        var batch = BuildBatch(document, "SUOM-");
        batch = batch with
        {
            Lines = batch.Lines
                .Select(l => l.PresentationFactor == 12m ? l with { PresentationUomCode = UnitUom } : l)
                .ToList(),
        };

        var outcome = await ResolveAsync(batch);

        outcome.Applied.Should().BeTrue(string.Join(" | ", outcome.Errors.Select(e => e.Message)));
        var item = await LoadCreatedAsync("SUOM-000");
        item.PackagingLevels.OrderBy(p => p.Level)
            .Select(p => (p.UomCode, p.BaseQuantity, p.IsBaseUnit))
            .Should().Equal((UnitUom, 1m, true), (UnitUom, 12m, false));
    }
}
