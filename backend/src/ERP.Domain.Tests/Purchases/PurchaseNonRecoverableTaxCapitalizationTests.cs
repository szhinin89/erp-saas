using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.Purchases.Events;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Purchases;

/// <summary>
/// ADR-054 — impuestos no recuperables (ICE/IRBPNR) en el costo inventariable de las líneas que entran
/// al inventario, y base imponible fiscal de la fila de IVA calculada (OV-OBS-07 / OV-OBS-08).
/// </summary>
public sealed class PurchaseNonRecoverableTaxCapitalizationTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly Guid WarehouseId = Guid.NewGuid();

    private static PurchaseInvoice Draft() =>
        PurchaseInvoice.CreateDraft(
            TenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OV-P1", "1791352688001", "01",
            "001-001-000000102", new DateOnly(2026, 12, 6), UserId, Guid.NewGuid(), "Contado", 1, 0,
            globalWarehouseId: WarehouseId);

    private static PurchaseInvoiceDetail Line(PurchaseInvoice invoice, decimal quantity, decimal unitPrice) =>
        PurchaseInvoiceDetail.Create(invoice.Id, TenantId, "OV-C-ICE-IRBPNR", quantity, unitPrice, "4", "UNIT",
            itemId: ItemId, warehouseId: WarehouseId);

    private static (PurchaseInvoice Invoice, PurchaseInvoiceDetail Line) ConfirmedC(bool inventoriable)
    {
        var invoice = Draft();
        var line = Line(invoice, 10m, 1.50m);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        invoice.ReplaceLines([line], UserId);
        invoice.Confirm(
            UserId,
            inventoriable ? new HashSet<Guid> { ItemId } : new HashSet<Guid>(),
            new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product });
        return (invoice, invoice.Lines.Single());
    }

    [Fact]
    public void Inventory_line_capitalizes_percentage_ICE_and_keeps_commercial_and_fiscal_bases()
    {
        var (invoice, line) = ConfirmedC(inventoriable: true);

        line.TaxableBase.Should().Be(15.00m, "la base comercial de la línea no cambia");
        line.IceAmount.Should().Be(1.50m);
        line.VatAmount.Should().Be(2.48m);
        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(16.50m, "base imponible fiscal del IVA = base + ICE");
        line.Taxes.Single(t => t.TaxCode == "3").TaxableBase.Should().Be(15.00m);
        line.TotalLineCost.Should().Be(16.50m);
        line.LandedUnitCost.Should().Be(1.65m);
        line.NonRecoverableTaxesCapitalized.Should().BeTrue();
        line.CapitalizedIceAmount.Should().Be(1.50m);
        line.CapitalizedIrbpnrAmount.Should().Be(0m);

        var confirmed = invoice.DomainEvents.OfType<PurchaseInvoiceConfirmedEvent>().Single();
        confirmed.CostSubtotal.Should().Be(15.00m, "CostSubtotal conserva base neta + flete/otros costos");
        confirmed.TotalIce.Should().Be(1.50m, "el importe fiscal completo se conserva");
    }

    [Fact]
    public void Non_inventory_line_keeps_acquisition_cost()
    {
        var (invoice, line) = ConfirmedC(inventoriable: false);

        line.TotalLineCost.Should().Be(15.00m);
        line.LandedUnitCost.Should().Be(1.50m);
        line.NonRecoverableTaxesCapitalized.Should().BeFalse();
        line.CapitalizedIceAmount.Should().Be(0m);
        invoice.DomainEvents.OfType<PurchaseInvoiceConfirmedEvent>().Single().CostSubtotal.Should().Be(15.00m);
    }

    [Fact]
    public void Line_frozen_before_capitalization_is_identified_without_recalculating_it()
    {
        // Compra histórica: congelada con el costo de adquisición (sin ICE) — la derivación la reconoce.
        // Se simula declarando que ninguna línea capitaliza (el congelamiento anterior a ADR-054).
        var invoice = Draft();
        var line = Line(invoice, 10m, 1.50m);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        invoice.ReplaceLines([line], UserId);
        invoice.Confirm(UserId, new HashSet<Guid>(), new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product });

        var frozen = invoice.Lines.Single();
        frozen.TotalLineCost.Should().Be(15.00m);
        frozen.NonRecoverableTaxesCapitalized.Should().BeFalse();
        frozen.CapitalizedIceAmount.Should().Be(0m);
    }

    [Fact]
    public void XML_specific_ICE_and_IRBPNR_are_capitalized_with_their_declared_amounts()
    {
        var invoice = Draft();
        var line = Line(invoice, 24m, 0.5837m);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3053", 0m, "ICE específico", SriTaxCalculationType.Specific, 1.23m);
        line.ReplaceTaxes([
            PurchaseInvoiceDetailTax.Create(line.Id, TenantId, "5", "5001", "IRBPNR", 0.02m,
                SriTaxCalculationType.Specific, line.TaxableBase, 0.48m, PurchaseTaxSource.Xml),
            PurchaseInvoiceDetailTax.Create(line.Id, TenantId, "3", "3053", "ICE específico", 0m,
                SriTaxCalculationType.Specific, line.TaxableBase, 1.23m, PurchaseTaxSource.Xml),
            PurchaseInvoiceDetailTax.Create(line.Id, TenantId, "2", "4", "IVA 15%", 15m,
                SriTaxCalculationType.Percentage, line.TaxableBase + 1.23m, 2.29m, PurchaseTaxSource.Xml),
        ]);
        invoice.ReplaceLines([line], UserId);
        invoice.Confirm(UserId, new HashSet<Guid> { ItemId },
            new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product });

        var frozen = invoice.Lines.Single();
        var acquisition = frozen.TaxableBase;
        frozen.TotalLineCost.Should().Be(acquisition + 1.23m + 0.48m);
        frozen.CapitalizedIceAmount.Should().Be(1.23m);
        frozen.CapitalizedIrbpnrAmount.Should().Be(0.48m);
        invoice.DomainEvents.OfType<PurchaseInvoiceConfirmedEvent>().Single().CostSubtotal.Should().Be(acquisition);
    }

    [Fact]
    public void Discount_and_percentage_ICE_capitalize_on_the_net_base()
    {
        var invoice = Draft();
        var line = Line(invoice, 10m, 1.50m);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        line.ApplyDiscount(10m);
        invoice.ReplaceLines([line], UserId);
        invoice.Confirm(UserId, new HashSet<Guid> { ItemId },
            new Dictionary<Guid, ItemNature> { [ItemId] = ItemNature.Product });

        var frozen = invoice.Lines.Single();
        frozen.TaxableBase.Should().Be(13.50m);
        frozen.IceAmount.Should().Be(1.35m);
        frozen.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(14.85m);
        frozen.TotalLineCost.Should().Be(14.85m);
        frozen.LandedUnitCost.Should().Be(1.485m);
    }

    [Fact]
    public void Calculation_shared_with_preview_reproduces_the_line_ICE()
    {
        PurchaseInvoiceDetail.PercentageIceOf(15.00m, 10m).Should().Be(1.50m);
        PurchaseInvoiceDetail.PercentageIceOf(13.50m, 10m).Should().Be(1.35m);
    }

    [Fact]
    public void Draft_line_without_ICE_keeps_VAT_row_base_equal_to_commercial_base()
    {
        var invoice = Draft();
        var line = Line(invoice, 25m, 2.1235m);
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);

        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(53.09m);
        line.NonRecoverableTaxesCapitalized.Should().BeFalse("una línea no congelada no capitalizó nada");
    }
}
