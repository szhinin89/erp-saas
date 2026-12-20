using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Modules.Purchases;

/// <summary>
/// ADR-054 (OV-OBS-07/08) — compra manual con ICE confirmada por el caso de uso real sobre PostgreSQL con
/// la regla contable oficial: el costo inventariable incluye el ICE, el Kardex iguala al Debe de
/// Inventario del asiento (sin ICE duplicado), la fila de IVA guarda su base fiscal y la anulación —de
/// una compra nueva o de una anterior a la corrección— revierte el Kardex original y el asiento espejo.
/// </summary>
public sealed partial class PurchaseRetentionConfirmIntegrationTests
{
    private async Task<Guid> SeedIceProductDraftAsync()
    {
        await using var db = CreateContext();
        var invoice = PurchaseInvoice.CreateDraft(_tenantId, _companyId, _branchId, _supplierId,
            "Proveedor Retenido", "1791352688001", "01", $"001-001-{++_invoiceSeq:000000000}", IssueDate,
            _userId, _paymentTermId, "Contado", 1, 0);
        var line = PurchaseInvoiceDetail.Create(invoice.Id, _tenantId, "Bebida con ICE", 10m, 1.50m, "4", "UNIT",
            itemId: _itemId, warehouseId: _warehouseId, iceCode: "3054");
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        invoice.ReplaceLines([line], _userId);
        db.PurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    private async Task<(PurchaseInvoiceDetail Line, decimal Kardex, decimal InventoryDebit, decimal VatDebit, decimal PayableCredit)>
        IceAmountsAsync(Guid invoiceId)
    {
        await using var db = CreateContext();
        var line = (await new PurchaseInvoiceRepository(db, new FixedCurrentCompany(_companyId))
            .GetByIdAsync(_tenantId, invoiceId))!.Lines.Single();
        var kardex = await db.Set<StockMovement>().AsNoTracking()
            .Where(m => m.SourceDocId == invoiceId && m.MovementType == StockMovementType.PurchaseEntry)
            .SumAsync(m => m.TotalCost ?? 0m);
        var journal = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .SingleAsync(e => e.SourceModule == "Purchases" && e.SourceEventType == "InvoiceReceived"
                && e.SourceEventId == invoiceId);
        var accounts = (await db.Accounts.AsNoTracking().Where(a => a.CompanyId == _companyId).ToListAsync())
            .ToDictionary(a => a.Code.Value, a => a.Id);
        decimal Debit(string code) => journal.Lines.Where(l => l.AccountId == accounts[code]).Sum(l => l.Debit);
        return (line, kardex, Debit("1.1.04.001"), Debit("1.1.05.001"),
            journal.Lines.Where(l => l.AccountId == accounts["2.1.01.001"]).Sum(l => l.Credit));
    }

    [Fact]
    public async Task Compra_con_ICE_capitaliza_el_costo_y_concilia_Kardex_con_el_asiento_sin_duplicar_ICE()
    {
        var invoiceId = await SeedIceProductDraftAsync();
        await ConfirmIvaZeroAsync(invoiceId);

        var (line, kardex, inventoryDebit, vatDebit, payableCredit) = await IceAmountsAsync(invoiceId);

        line.TaxableBase.Should().Be(15.00m);
        line.IceAmount.Should().Be(1.50m);
        line.VatAmount.Should().Be(2.48m);
        line.Taxes.Single(t => t.TaxCode == "2").TaxableBase.Should().Be(16.50m);
        line.TotalLineCost.Should().Be(16.50m);
        line.LandedUnitCost.Should().Be(1.65m);
        kardex.Should().Be(16.50m);
        inventoryDebit.Should().Be(16.50m, "Subtotal 15.00 + ICE 1.50 (regla oficial) = Kardex, sin duplicar");
        vatDebit.Should().Be(2.48m);
        payableCredit.Should().Be(18.98m);
    }

    [Fact]
    public async Task Anular_compra_con_ICE_capitalizado_revierte_Kardex_y_asiento_espejo()
    {
        var invoiceId = await SeedIceProductDraftAsync();
        await ConfirmIvaZeroAsync(invoiceId);

        (await CancelPurchaseAsync(invoiceId)).IsSuccess.Should().BeTrue();

        await AssertCancelledAsync(invoiceId, expectedEntry: 16.50m);
    }

    [Fact]
    public async Task Anular_compra_anterior_a_la_capitalizacion_usa_su_costo_y_su_asiento_historicos()
    {
        var invoiceId = await SeedIceProductDraftAsync();
        await ConfirmIvaZeroAsync(invoiceId);
        // Compra histórica: congelada y valorada sin ICE (antes de ADR-054); su asiento ya publicado se conserva.
        await using (var db = CreateContext())
        {
            await db.PurchaseInvoiceDetails.Where(d => d.InvoiceId == invoiceId)
                .ExecuteUpdateAsync(u => u.SetProperty(d => d.TotalLineCost, 15.00m)
                    .SetProperty(d => d.LandedUnitCost, 1.50m));
            await db.Set<StockMovement>().Where(m => m.SourceDocId == invoiceId)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.TotalCost, 15.00m).SetProperty(m => m.UnitCost, 1.50m)
                    .SetProperty(m => m.RunningStockValue, 15.00m).SetProperty(m => m.RunningAverageCost, 1.50m)
                    .SetProperty(m => m.CostBasis, 1.50m));
            await db.Set<CurrentStock>().Where(s => s.ProductId == _itemId && s.WarehouseId == _warehouseId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.TotalStockValue, 15.00m));
        }
        var (line, _, _, _, _) = await IceAmountsAsync(invoiceId);
        line.NonRecoverableTaxesCapitalized.Should().BeFalse("la derivación reconoce el costo histórico sin ICE");

        (await CancelPurchaseAsync(invoiceId)).IsSuccess.Should().BeTrue();

        await AssertCancelledAsync(invoiceId, expectedEntry: 15.00m);
    }

    private async Task AssertCancelledAsync(Guid invoiceId, decimal expectedEntry)
    {
        await using var db = CreateContext();
        var movements = await db.Set<StockMovement>().AsNoTracking()
            .Where(m => m.SourceDocId == invoiceId).OrderBy(m => m.SequenceNumber).ToListAsync();
        movements.Select(m => m.MovementType).Should().Equal(
            StockMovementType.PurchaseEntry, StockMovementType.PurchaseCancelled);
        movements[1].TotalCost.Should().Be(expectedEntry, "la anulación revierte la entrada original");
        movements[1].RunningStockValue.Should().Be(0m);

        var original = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .SingleAsync(e => e.SourceModule == "Purchases" && e.SourceEventType == "InvoiceReceived"
                && e.SourceEventId == invoiceId);
        original.Status.Should().Be(ERP.Domain.Modules.Accounting.Enums.JournalEntryStatus.Posted,
            "el asiento publicado no se edita");
        var reversal = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .SingleAsync(e => e.SourceEventType == "Reversal" && e.SourceEventId == original.Id);
        var entries = new[] { original, reversal };
        var inventoryId = (await db.Accounts.AsNoTracking().Where(a => a.CompanyId == _companyId).ToListAsync())
            .Single(a => a.Code.Value == "1.1.04.001").Id;
        var inventoryLines = entries.SelectMany(e => e.Lines).Where(l => l.AccountId == inventoryId).ToList();
        inventoryLines.Sum(l => l.Debit - l.Credit).Should().Be(0m, "el espejo revierte exactamente lo publicado");
        foreach (var entry in entries)
            entry.Lines.Sum(l => l.Debit).Should().Be(entry.Lines.Sum(l => l.Credit));
    }
}
