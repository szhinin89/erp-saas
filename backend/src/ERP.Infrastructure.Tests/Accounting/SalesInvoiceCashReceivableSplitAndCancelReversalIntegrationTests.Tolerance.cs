using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Accounting;

/// <summary>
/// ADR-053 §20 — integridad del cuadre sobre PostgreSQL real. Antes, una diferencia admitida por la
/// tolerancia dejaba 0.01 de CxC contable sin cuenta por cobrar (pago menor) o una venta autorizada
/// sin asiento por descuadre (pago mayor). Ahora cobros aplicados + crédito deben igualar el total
/// declarado: ninguna diferencia se autoriza y toda venta autorizada tiene su asiento balanceado.
/// </summary>
public sealed partial class SalesInvoiceCashReceivableSplitAndCancelReversalIntegrationTests
{
    [Theory]
    [InlineData("001-001-000000201", "99.99")] // falta 0.01
    [InlineData("001-001-000000202", "99.98")] // falta 0.02
    [InlineData("001-001-000000203", "100.01")] // excede 0.01
    [InlineData("001-001-000000204", "100.02")] // excede 0.02
    public async Task Diferencia_de_cuadre_no_autoriza_ni_deja_asiento_ni_movimientos(string number, string paid)
    {
        var issueDate = new DateOnly(2026, 9, 14);
        var (db, _) = BuildWiredContext();
        await SeedPeriodAsync(db, issueDate);
        var amount = decimal.Parse(paid, System.Globalization.CultureInfo.InvariantCulture);
        var inv = BuildAuthorizableInvoice(issueDate, number, 100m, cashPortion: 100m);
        inv.ReplacePayments(
            [SalesInvoicePayment.Create(inv.Id, _tenantId, Guid.NewGuid(), "01", "Efectivo", amount)],
            _createdBy
        );
        db.SalesInvoices.Add(inv);
        await db.SaveChangesAsync();
        await AccountingContinuityTestWiring.DispatchPendingAsync(db);

        var act = () => inv.Authorize(_createdBy, cashApplied: amount);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no coincide con el total*");
        await db.SaveChangesAsync();
        await AccountingContinuityTestWiring.DispatchPendingAsync(db);
        await using var verifyDb = CreateContext();
        (await verifyDb.SalesInvoices.SingleAsync(i => i.Id == inv.Id)).Status
            .Should().Be(Domain.Modules.Sales.Enums.SalesInvoiceStatus.Draft);
        (await verifyDb.JournalEntries.CountAsync(x => x.SourceEventId == inv.Id)).Should().Be(0);
        (await verifyDb.AccountingPostings.CountAsync(p => p.SourceEventId == inv.Id)).Should().Be(0);
        (await verifyDb.SalesReceivables.CountAsync(r => r.InvoiceId == inv.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Cobro_exacto_con_efectivo_y_credito_deja_asiento_balanceado_Caja_mas_CxC()
    {
        var issueDate = new DateOnly(2026, 9, 14);
        var (db, _) = BuildWiredContext();
        await SeedPeriodAsync(db, issueDate);
        var inv = BuildAuthorizableInvoice(issueDate, "001-001-000000205", 100m, cashPortion: 99.99m);
        db.SalesInvoices.Add(inv);
        await db.SaveChangesAsync();
        await AccountingContinuityTestWiring.DispatchPendingAsync(db);

        inv.Authorize(_createdBy, cashApplied: 99.99m);
        await db.SaveChangesAsync();
        await AccountingContinuityTestWiring.DispatchPendingAsync(db);

        await using var verifyDb = CreateContext();
        var entry = await verifyDb
            .JournalEntries.Include(x => x.Lines)
            .SingleAsync(x => x.SourceEventId == inv.Id && x.SourceEventType == "InvoiceIssued");
        var codes = await verifyDb
            .Accounts.Where(a => a.CompanyId == _companyId)
            .ToDictionaryAsync(a => a.Id, a => a.Code.Value);
        entry.Status.Should().Be(JournalEntryStatus.Posted);
        entry.Lines.Where(l => l.Debit > 0).Select(l => (codes[l.AccountId], l.Debit))
            .Should().BeEquivalentTo(new[] { ("1.1.01.001", 99.99m), ("1.1.03.001", 0.01m) },
                "el centavo pendiente es una CxC real del método Crédito, no una diferencia tolerada");
        entry.Lines.Sum(l => l.Debit).Should().Be(entry.Lines.Sum(l => l.Credit)).And.Be(100m);
    }
}
