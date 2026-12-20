using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Tests.Common;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Accounting;

/// <summary>
/// ADR-054 — devolución de una compra cuyo costo inventariable capitalizó ICE e IRBPNR, con la regla
/// que acredita esos impuestos a Inventario (como la oficial): la salida del Kardex ya los incluye, así
/// que el asiento acredita Inventario solo por el costo histórico — sin duplicarlos — y cuadra.
/// </summary>
public sealed partial class PurchaseReturnAuthorizedPostingIntegrationTests
{
    // Línea original: 10 u × 1.50 = 15.00; ICE 10 % 1.50; IRBPNR 0.20; IVA 2.48 (sobre 16.50).
    // Costo inventariable 16.70 (1.67 c/u) si capitaliza; 15.00 (1.50 c/u) si es anterior a ADR-054.
    private async Task<PurchaseInvoice> SeedConfirmedIceInvoiceAsync(ErpDbContext db, bool capitalized)
    {
        var inv = PurchaseInvoice.CreateDraft(_tenantId, _companyId, _branchId, _supplierId, "Proveedor Test",
            "1791352688001", "01", "001-001-000000054", new DateOnly(2026, 7, 25), _createdBy, _paymentTermId,
            "Contado", 1, 0, globalWarehouseId: _warehouseId);
        var line = PurchaseInvoiceDetail.Create(inv.Id, _tenantId, "Bebida con ICE", 10m, 1.50m, "4", "UNIT",
            itemId: _itemId, warehouseId: _warehouseId);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        // ReplaceTaxes reemplaza todas las filas: se conservan IVA e ICE y se agrega el IRBPNR.
        line.ReplaceTaxes([
            .. line.Taxes.Select(t => PurchaseInvoiceDetailTax.Create(line.Id, _tenantId, t.TaxCode, t.TaxRateCode,
                t.TaxName, t.Rate, t.CalculationType, t.TaxableBase, t.TaxAmount, t.Source)),
            PurchaseInvoiceDetailTax.Create(line.Id, _tenantId, "5", "5001", "IRBPNR", 0.02m,
                SriTaxCalculationType.Specific, 10m, 0.20m, PurchaseTaxSource.Xml),
        ]);
        inv.ReplaceLines([line], _createdBy);
        // Sin capitalizar se simula una compra congelada antes de ADR-054.
        inv.Confirm(_createdBy, capitalized ? new HashSet<Guid> { _itemId } : new HashSet<Guid>(),
            new Dictionary<Guid, ItemNature> { [_itemId] = ItemNature.Product });
        inv.ClearDomainEvents();
        db.PurchaseInvoices.Add(inv);
        await db.SaveChangesAsync();
        return inv;
    }

    private PurchaseReturn BuildIceReturn(PurchaseInvoice inv, decimal quantity, decimal kardexUnitCost)
    {
        var original = inv.Lines[0];
        var payable = ERP.Domain.Modules.Payables.Entities.AccountsPayable.CreateFromOrigin(_tenantId, _companyId,
            _branchId, _supplierId, ERP.Domain.Modules.Payables.Enums.AccountsPayableOriginType.PurchaseInvoice,
            inv.Id, "01", inv.InvoiceNumber, inv.IssueDate, inv.IssueDate, _createdBy);
        payable.AddInstallment(1, inv.IssueDate.AddDays(30), inv.GrandTotal);
        var ret = PurchaseReturn.CreateDraft(_tenantId, _companyId, _branchId, inv.Id, _supplierId, "Defectuoso",
            [new PurchaseReturn.DraftLineInput(original.Id, _itemId, quantity, _warehouseId)],
            _createdBy, Guid.NewGuid(), "hash-draft");
        ret.Authorize("00000001",
            new Dictionary<Guid, PurchaseReturn.OriginalLineSnapshot>
            {
                [original.Id] = new(original.Quantity, original.LineSubtotal, original.DiscountAmount,
                    original.VatAmount, original.IceAmount, original.VatCode, original.VatRate, original.IceCode,
                    original.IceRate,
                    original.Taxes.Select(t => new PurchaseReturn.OriginalLineTaxSnapshot(t.TaxCode, t.TaxRateCode,
                        t.TaxName, t.Rate, t.CalculationType, t.TaxableBase, t.TaxAmount)).ToList(),
                    original.NonRecoverableTaxesCapitalized),
            },
            payable.OutstandingAmount, inv.CurrencyCode, hasIssuedRetention: false, _createdBy, Guid.NewGuid(),
            "hash-authorize",
            ret.Lines.ToDictionary(l => l.Id,
                l => new PurchaseReturn.InventoryExitValuation(kardexUnitCost, l.Quantity * kardexUnitCost)));
        return ret;
    }

    private async Task<(decimal InventoryCredit, decimal TotalDebit, decimal TotalCredit)> PostReturnAsync(
        ErpDbContext db, PurchaseReturn ret)
    {
        db.PurchaseReturns.Add(ret);
        await db.SaveChangesAsync();
        await AccountingContinuityTestWiring.DispatchPendingAsync(db);
        await using var verify = CreateContext();
        var entry = await verify.JournalEntries.Include(e => e.Lines).SingleAsync(e => e.SourceEventId == ret.Id);
        entry.Status.Should().Be(JournalEntryStatus.Posted);
        var inventoryId = (await verify.Accounts.AsNoTracking().SingleAsync(a => a.Name == "Inventario")).Id;
        return (entry.Lines.Where(l => l.AccountId == inventoryId).Sum(l => l.Credit),
            entry.Lines.Sum(l => l.Debit), entry.Lines.Sum(l => l.Credit));
    }

    [Theory]
    [InlineData(10, 1.67, 16.70, 0)]      // total al costo capitalizado: diferencia cero
    [InlineData(3, 1.67, 5.01, 0)]        // parcial al costo vigente igual
    [InlineData(3, 1.70, 5.10, 0.09)]     // costo vigente mayor: diferencia positiva
    [InlineData(3, 1.60, 4.80, -0.21)]    // costo vigente menor: diferencia negativa
    public async Task Devolucion_de_compra_con_ICE_IRBPNR_capitalizados_acredita_Inventario_una_sola_vez(
        decimal quantity, decimal kardexUnitCost, decimal historicalCost, decimal variance)
    {
        var (db, _) = BuildWiredContext(_tenantId, _companyId, _postgres);
        await SeedRuleAndPeriodAsync(db, AccountingDateBoundary.CompanyToday, nonRecoverableTaxLines: true);
        var inv = await SeedConfirmedIceInvoiceAsync(db, capitalized: true);
        inv.Lines[0].TotalLineCost.Should().Be(16.70m);
        inv.Lines[0].NonRecoverableTaxesCapitalized.Should().BeTrue();
        await GrantStockAsync(db, 10, inv.Id, unitCost: 1.67m);

        var ret = BuildIceReturn(inv, quantity, kardexUnitCost);
        var (inventoryCredit, debit, credit) = await PostReturnAsync(db, ret);

        ret.HistoricalCostTotal.Should().Be(historicalCost);
        ret.CostVarianceTotal.Should().Be(variance);
        ret.AuthorizedIceTotal.Should().Be(Math.Round(1.50m * quantity / 10m, 2), "importe fiscal completo");
        inventoryCredit.Should().Be(historicalCost, "el ICE/IRBPNR capitalizado sale con el costo histórico, no otra vez");
        debit.Should().Be(credit);
        debit.Should().Be(ret.AppliedToPayableAmount!.Value + ret.SupplierCreditAmount!.Value + Math.Max(variance, 0m));
    }

    [Fact]
    public async Task Devolucion_de_compra_anterior_a_la_capitalizacion_acredita_ICE_IRBPNR_como_antes()
    {
        var (db, _) = BuildWiredContext(_tenantId, _companyId, _postgres);
        await SeedRuleAndPeriodAsync(db, AccountingDateBoundary.CompanyToday, nonRecoverableTaxLines: true);
        var inv = await SeedConfirmedIceInvoiceAsync(db, capitalized: false);
        inv.Lines[0].TotalLineCost.Should().Be(15.00m);
        inv.Lines[0].NonRecoverableTaxesCapitalized.Should().BeFalse();
        await GrantStockAsync(db, 10, inv.Id, unitCost: 1.50m);

        var ret = BuildIceReturn(inv, 3m, 1.50m);
        var (inventoryCredit, debit, credit) = await PostReturnAsync(db, ret);

        ret.HistoricalCostTotal.Should().Be(4.50m);
        ret.CostVarianceTotal.Should().Be(0m);
        inventoryCredit.Should().Be(4.50m + 0.45m + 0.06m, "sin capitalización: costo + ICE + IRBPNR como en su compra");
        debit.Should().Be(credit);
    }
}
