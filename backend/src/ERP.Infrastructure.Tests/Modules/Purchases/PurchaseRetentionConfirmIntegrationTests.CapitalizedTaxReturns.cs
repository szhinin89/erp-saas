using ERP.Application.Modules.Purchases.UseCases;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Inventory;
using ERP.Infrastructure.Persistence.Repositories.Payables;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using ERP.Infrastructure.Persistence.Repositories.Retentions;
using ERP.Infrastructure.Persistence.Services;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Modules.Purchases;

/// <summary>
/// ADR-054 (H4) — flujo integral con los casos de uso oficiales sobre PostgreSQL y la regla contable
/// oficial: compra con ICE e IRBPNR capitalizados (confirmación real), devolución parcial y devolución del
/// remanente (borrador + autorización reales), con la salida real del Kardex y su asiento. El crédito a
/// Inventario de cada devolución es exactamente el costo retirado del Kardex (sin ICE/IRBPNR duplicados), la
/// devolución se reparte entre CxP y SupplierCredit según el saldo pendiente y cada asiento queda Posted y
/// cuadrado.
/// </summary>
public sealed partial class PurchaseRetentionConfirmIntegrationTests
{
    // 10 × 1.50 = 15.00; ICE 10 % 1.50; IRBPNR del XML 0.20; IVA 2.48 (sobre 16.50) → costo 16.70 (1.67 c/u).
    private async Task<Guid> SeedIceIrbpnrProductDraftAsync()
    {
        await using var db = CreateContext();
        var invoice = PurchaseInvoice.CreateDraft(_tenantId, _companyId, _branchId, _supplierId,
            "Proveedor Retenido", "1791352688001", "01", $"001-001-{++_invoiceSeq:000000000}", IssueDate,
            _userId, _paymentTermId, "Contado", 1, 0);
        var line = PurchaseInvoiceDetail.Create(invoice.Id, _tenantId, "Bebida retornable con ICE", 10m, 1.50m, "4",
            "UNIT", itemId: _itemId, warehouseId: _warehouseId, iceCode: "3054");
        line.ApplyTaxes("4", 15m, "IVA 15%", "3054", 10m, "ICE 10%");
        line.ReplaceTaxes([
            .. line.Taxes.Select(t => PurchaseInvoiceDetailTax.Create(line.Id, _tenantId, t.TaxCode, t.TaxRateCode,
                t.TaxName, t.Rate, t.CalculationType, t.TaxableBase, t.TaxAmount, t.Source)),
            PurchaseInvoiceDetailTax.Create(line.Id, _tenantId, "5", "5001", "IRBPNR", 0.02m,
                SriTaxCalculationType.Specific, 10m, 0.20m, PurchaseTaxSource.Xml),
        ]);
        invoice.ReplaceLines([line], _userId);
        db.PurchaseInvoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    /// <summary>Pago previo de la CxP (dato de partida) para que la segunda devolución genere SupplierCredit.</summary>
    private async Task RegisterPayablePaymentAsync(Guid invoiceId, decimal amount)
    {
        await using var db = CreateContext();
        var payable = await db.Set<AccountsPayable>().Include(p => p.Installments)
            .SingleAsync(p => p.OriginId == invoiceId);
        payable.RegisterPayment(amount, _userId);
        await db.SaveChangesAsync();
    }

    private async Task<PurchaseReturn> ReturnAsync(Guid invoiceId, decimal quantity)
    {
        var company = new FixedCurrentCompany(_companyId);
        Guid draftId;
        await using (var db = CreateContext())
        {
            var invoiceRepo = new PurchaseInvoiceRepository(db, company);
            var lineId = (await invoiceRepo.GetByIdAsync(_tenantId, invoiceId))!.Lines.Single().Id;
            var draft = await new CreatePurchaseReturnDraftHandler(new PurchaseReturnRepository(db, company),
                    invoiceRepo, new PostgresDatabaseExceptionTranslator(), new FixedCurrentTenant(_tenantId), company,
                    new FixedCurrentBranch(_branchId), new FixedCurrentUser(_userId))
                .Handle(new CreatePurchaseReturnDraftCommand(Guid.NewGuid(), invoiceId, "Envases defectuosos",
                    [new PurchaseReturnDraftLineInput(lineId, quantity)]), CancellationToken.None);
            draft.IsSuccess.Should().BeTrue(draft.Error);
            draftId = draft.Value!.Id;
        }

        await using (var db = CreateWiredContext())
        {
            var authorized = await new AuthorizePurchaseReturnHandler(new PurchaseReturnRepository(db, company),
                    new PurchaseInvoiceRepository(db, company), new AccountsPayableRepository(db),
                    new RetentionDocumentRepository(db, company), new PurchaseReturnSequenceRepository(db),
                    new StockRepository(db, company, new PostgresDatabaseExceptionTranslator(),
                        StandardPrecisionPolicyProvider.Instance),
                    new SupplierCreditRepository(db, company), new UnitOfWork(db),
                    new PostgresDatabaseExceptionTranslator(), new FixedCurrentTenant(_tenantId),
                    new FixedCurrentBranch(_branchId), new FixedCurrentUser(_userId), new CompanyClock(db),
                    StandardPrecisionPolicyProvider.Instance)
                .Handle(new AuthorizePurchaseReturnCommand(draftId, Guid.NewGuid()), CancellationToken.None)
                .ThenDispatchAsync(db);
            authorized.IsSuccess.Should().BeTrue(authorized.Error);
        }

        await using var verify = CreateContext();
        return await verify.PurchaseReturns.AsNoTracking().Include(r => r.Lines).SingleAsync(r => r.Id == draftId);
    }

    private async Task<(decimal KardexExit, decimal InventoryCredit, decimal Debit, decimal Credit, JournalEntryStatus Status)>
        ReturnPostingAsync(Guid returnId)
    {
        await using var db = CreateContext();
        var kardexExit = await db.Set<StockMovement>().AsNoTracking()
            .Where(m => m.SourceDocId == returnId && m.MovementType == StockMovementType.PurchaseReturn)
            .SumAsync(m => m.TotalCost ?? 0m);
        var entry = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .SingleAsync(e => e.SourceModule == "Purchases" && e.SourceEventId == returnId);
        var inventoryId = (await db.Accounts.AsNoTracking().Where(a => a.CompanyId == _companyId).ToListAsync())
            .Single(a => a.Code.Value == "1.1.04.001").Id;
        return (kardexExit, entry.Lines.Where(l => l.AccountId == inventoryId).Sum(l => l.Credit),
            entry.Lines.Sum(l => l.Debit), entry.Lines.Sum(l => l.Credit), entry.Status);
    }

    [Fact]
    public async Task Devolucion_parcial_y_del_remanente_de_compra_con_ICE_IRBPNR_capitalizados_concilia_Kardex_y_asientos()
    {
        var invoiceId = await SeedIceIrbpnrProductDraftAsync();
        await ConfirmIvaZeroAsync(invoiceId);

        var (line, kardexEntry, inventoryDebit, _, payableCredit) = await IceAmountsAsync(invoiceId);
        line.TotalLineCost.Should().Be(16.70m);
        line.NonRecoverableTaxesCapitalized.Should().BeTrue();
        kardexEntry.Should().Be(16.70m);
        inventoryDebit.Should().Be(16.70m, "Subtotal + ICE + IRBPNR de la regla oficial = Kardex, sin duplicar");

        // Saldo pendiente de la CxP menor que la segunda devolución: esa parte va a SupplierCredit.
        const decimal paid = 15.00m;
        await RegisterPayablePaymentAsync(invoiceId, paid);

        var partial = await ReturnAsync(invoiceId, 4m);
        var remainder = await ReturnAsync(invoiceId, 6m);

        foreach (var (ret, quantity) in new[] { (partial, 4m), (remainder, 6m) })
        {
            var (kardexExit, inventoryCredit, debit, credit, status) = await ReturnPostingAsync(ret.Id);
            kardexExit.Should().Be(quantity * 1.67m, "salida real del Kardex al costo promedio capitalizado");
            ret.HistoricalCostTotal.Should().Be(kardexExit);
            ret.AuthorizedIceTotal.Should().Be(quantity * 0.15m, "importe fiscal completo del ICE devuelto");
            ret.CostVarianceTotal.Should().Be(0m, "costo retirado = subtotal + ICE + IRBPNR capitalizados devueltos");
            inventoryCredit.Should().Be(kardexExit, "Inventario se acredita una sola vez por el costo retirado");
            status.Should().Be(JournalEntryStatus.Posted);
            debit.Should().Be(credit);
            (ret.AppliedToPayableAmount!.Value + ret.SupplierCreditAmount!.Value).Should().Be(ret.AuthorizedGrandTotal);
        }

        var outstandingBeforeReturns = payableCredit - paid;
        partial.AppliedToPayableAmount.Should().Be(Math.Min(partial.AuthorizedGrandTotal!.Value, outstandingBeforeReturns));
        remainder.SupplierCreditAmount.Should().BeGreaterThan(0m, "la CxP ya no cubre la devolución del remanente");
        (partial.AppliedToPayableAmount!.Value + remainder.AppliedToPayableAmount!.Value)
            .Should().Be(outstandingBeforeReturns);

        await using var db = CreateContext();
        var stock = await db.Set<CurrentStock>().AsNoTracking()
            .SingleAsync(s => s.ProductId == _itemId && s.WarehouseId == _warehouseId);
        stock.TotalStockValue.Should().Be(0m, "las devoluciones retiran exactamente el costo capitalizado");
    }
}
