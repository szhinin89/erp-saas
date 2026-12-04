using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases;
using ERP.Infrastructure.Tests.TestData;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Domain.Modules.Company.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Accounting;

/// <summary>
/// ADR-053 etapa 6B — los asientos de venta y devolución, con las reglas oficiales de
/// <c>AccountingBootstrapStep</c> sobre PostgreSQL real, registran exactamente los importes
/// oficiales del documento (los mismos que declara el XML, <see cref="SriTaxCalculator.Summarize"/>
/// sobre la proyección <c>FiscalDocument</c>): Caja/CxC = total; Descuento; Ventas = subtotal bruto; IVA, ICE e
/// IRBPNR consolidados; Debe = Haber. Las devoluciones espejan sus importes asignados y, acumuladas,
/// nunca exceden ni dejan residuo frente a la factura.
/// </summary>
public sealed partial class SalesInvoiceCashReceivableSplitAndCancelReversalIntegrationTests
{
    private const string CashAccount = "1.1.01.001";
    private const string ReceivableAccount = "1.1.03.001";
    private const string DiscountAccount = "4.1.02.001";
    private const string SalesAccount = "4.1.01.001";
    private const string ReturnsAccount = "4.1.03.001";
    private const string VatAccount = "2.1.02.001";
    private const string IceAccount = "2.1.03.001";
    private const string IrbpnrAccount = "2.1.03.002";

    private static readonly DateOnly Adr053IssueDate = new(2026, 12, 1);
    private static int _adr053Sequence = 500;

    private sealed record Adr053Line(
        decimal Quantity,
        decimal UnitPrice,
        decimal VatRate = 15m,
        decimal DiscountPct = 0m,
        Action<SalesInvoiceDetail>? Special = null,
        decimal ConversionFactor = 1m
    );

    /// <summary>Factura calculada por el motor del documento, autorizada con <paramref name="cashPortion"/> de contado y el resto a crédito.</summary>
    private async Task<SalesInvoice> AuthorizeAdr053InvoiceAsync(
        decimal? cashPortion,
        decimal? globalDiscountPct,
        params Adr053Line[] specs
    )
    {
        var (db, _) = BuildWiredContext();
        await using (db)
        {
            await SeedPeriodAsync(db, Adr053IssueDate);
            var invoice = SalesInvoice.CreateDraft(
                _tenantId,
                _companyId,
                _branchId,
                _customerId,
                CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
                invoiceNumber: $"001-001-{Interlocked.Increment(ref _adr053Sequence):D9}",
                issueDate: Adr053IssueDate,
                createdBy: _createdBy,
                paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
                cashSessionId: _cashSessionId,
                emissionPointId: null,
                emissionType: EmissionType.Physical
            );
            var lines = specs
                .Select(
                    (s, i) =>
                    {
                        var line = SalesInvoiceDetail.Create(
                            invoice.Id,
                            _tenantId,
                            $"Producto {i + 1}",
                            s.Quantity,
                            s.UnitPrice,
                            "4",
                            s.ConversionFactor == 1m ? "UNIT" : "CAJA",
                            discountPct: s.DiscountPct,
                            conversionFactor: s.ConversionFactor,
                            baseUomCode: "UNIT"
                        );
                        line.ApplyTaxes(s.VatRate == 15m ? "4" : s.VatRate == 5m ? "5" : "0", s.VatRate, "IVA", null, 0m, null);
                        s.Special?.Invoke(line);
                        return line;
                    }
                )
                .ToList();
            invoice.ReplaceLines(lines, SalesTestFiscalScale.Maximum, _createdBy);
            if (globalDiscountPct is { } pct)
                invoice.ApplyGlobalDiscount(pct, SalesTestFiscalScale.Maximum, _createdBy);

            var cash = cashPortion ?? invoice.GrandTotal;
            var payments = new List<SalesInvoicePayment>();
            if (cash > 0m)
                payments.Add(SalesInvoicePayment.Create(invoice.Id, _tenantId, Guid.NewGuid(), "01", "Efectivo", cash));
            if (invoice.GrandTotal - cash > 0m)
                payments.Add(
                    SalesInvoicePayment.Create(invoice.Id, _tenantId, Guid.NewGuid(), "20", "Crédito", invoice.GrandTotal - cash)
                );
            invoice.ReplacePayments(payments, _createdBy);

            db.SalesInvoices.Add(invoice);
            await db.SaveChangesAsync();
            await AccountingContinuityTestWiring.DispatchPendingAsync(db);
            invoice.Authorize(_createdBy, cashApplied: cash);
            await db.SaveChangesAsync();
            await AccountingContinuityTestWiring.DispatchPendingAsync(db);
            return invoice;
        }
    }

    /// <summary>Devolución autorizada contra el saldo persistido (devoluciones previas autorizadas).</summary>
    private async Task<SalesReturn> AuthorizeAdr053ReturnAsync(
        SalesInvoice invoice,
        SalesReturnRefundMethod method,
        params (int LineIndex, decimal Quantity)[] specs
    )
    {
        var (db, _) = BuildWiredContext();
        await using (db)
        {
            var repo = new ERP.Infrastructure.Persistence.Repositories.Sales.SalesReturnRepository(
                db,
                new FixedCurrentCompany(_companyId)
            );
            var salesReturn = SalesReturn.CreateDraft(
                _tenantId,
                _companyId,
                invoice.Id,
                _customerId,
                $"DEV-{Guid.NewGuid():N}"[..14],
                "Devolución ADR-053",
                _createdBy
            );
            foreach (var (index, quantity) in specs)
            {
                var original = await db
                    .SalesInvoiceDetails.AsNoTracking()
                    .Include(d => d.Taxes)
                    .SingleAsync(d => d.Id == invoice.Lines[index].Id);
                var returned = (await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, original.Id)).Plus(
                    salesReturn
                        .Lines.Where(l => l.OriginalInvoiceDetailId == original.Id)
                        .Aggregate(FiscalLineBalance.None, (sum, l) => sum.Plus(l.FiscalBalance))
                );
                salesReturn.AddLine(
                    SalesReturnDetail.Create(
                        salesReturn.Id,
                        _tenantId,
                        original,
                        invoice.DeclaredBalance(invoice.Lines[index]),
                        returned,
                        quantity,
                        SalesTestFiscalScale.Maximum.QuantityDecimals
                    ),
                    _createdBy
                );
            }
            salesReturn.AddRefundAllocation(
                SalesReturnRefundAllocation.Create(salesReturn.Id, _tenantId, method, salesReturn.GrandTotal),
                _createdBy
            );
            salesReturn.Authorize(_createdBy);
            await repo.AddAsync(salesReturn);
            await repo.SaveChangesAsync();
            await AccountingContinuityTestWiring.DispatchPendingAsync(db);
            return salesReturn;
        }
    }

    /// <summary>Importe por cuenta (Debe − Haber) del asiento persistido en numeric(18,2).</summary>
    private async Task<IReadOnlyDictionary<string, (decimal Debit, decimal Credit)>> Adr053EntryAsync(
        Guid sourceId,
        string sourceType
    )
    {
        await using var db = CreateContext();
        var entry = await db
            .JournalEntries.Include(x => x.Lines)
            .SingleAsync(x => x.SourceEventId == sourceId && x.SourceEventType == sourceType);
        entry.Status.Should().Be(JournalEntryStatus.Posted);
        entry.Lines.Sum(l => l.Debit).Should().Be(entry.Lines.Sum(l => l.Credit), "Debe = Haber");
        var codes = await db
            .Accounts.Where(a => a.CompanyId == _companyId)
            .ToDictionaryAsync(a => a.Id, a => a.Code.Value);
        return entry
            .Lines.GroupBy(l => codes[l.AccountId])
            .ToDictionary(g => g.Key, g => (g.Sum(l => l.Debit), g.Sum(l => l.Credit)));
    }

    private static decimal Debit(IReadOnlyDictionary<string, (decimal Debit, decimal Credit)> entry, string code) =>
        entry.TryGetValue(code, out var v) ? v.Debit : 0m;

    private static decimal Credit(IReadOnlyDictionary<string, (decimal Debit, decimal Credit)> entry, string code) =>
        entry.TryGetValue(code, out var v) ? v.Credit : 0m;

    /// <summary>Impuestos oficiales declarados (los del XML) por código SRI.</summary>
    private static decimal DeclaredTax(IEnumerable<FiscalLineResult> lines, string taxCode) =>
        SriTaxCalculator.Summarize(lines).Where(g => g.TaxCode == taxCode).Sum(g => g.Amount);

    private async Task AssertInvoiceEntryAsync(SalesInvoice invoice, decimal cash)
    {
        var declared = invoice.FiscalDocument().Lines;
        var entry = await Adr053EntryAsync(invoice.Id, "InvoiceIssued");

        Debit(entry, CashAccount).Should().Be(cash);
        Debit(entry, ReceivableAccount).Should().Be(invoice.GrandTotal - cash);
        Debit(entry, DiscountAccount).Should().Be(invoice.TotalDiscount);
        Credit(entry, SalesAccount).Should().Be(invoice.Subtotal);
        (Credit(entry, SalesAccount) - Debit(entry, DiscountAccount))
            .Should()
            .Be(declared.Sum(l => l.TaxableBase), "ingreso neto = Σ precio total sin impuestos declarado");
        Credit(entry, VatAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Vat));
        Credit(entry, IceAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Ice));
        Credit(entry, IrbpnrAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Irbpnr));
        (Debit(entry, CashAccount) + Debit(entry, ReceivableAccount)).Should().Be(invoice.GrandTotal);
    }

    private async Task AssertReturnEntryAsync(SalesReturn salesReturn, SalesReturnRefundMethod method)
    {
        var declared = salesReturn.FiscalDocument().Lines;
        var entry = await Adr053EntryAsync(salesReturn.Id, "SalesReturn");

        Debit(entry, ReturnsAccount).Should().Be(salesReturn.Subtotal, "RC-08: base + descuento asignados");
        Credit(entry, DiscountAccount).Should().Be(salesReturn.TotalDiscount);
        (Debit(entry, ReturnsAccount) - Credit(entry, DiscountAccount)).Should().Be(declared.Sum(l => l.TaxableBase));
        Debit(entry, VatAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Vat));
        Debit(entry, IceAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Ice));
        Debit(entry, IrbpnrAccount).Should().Be(DeclaredTax(declared, SriTaxCategoryCodes.Irbpnr));
        var refundAccount = method == SalesReturnRefundMethod.Cash ? CashAccount : ReceivableAccount;
        Credit(entry, refundAccount).Should().Be(salesReturn.GrandTotal);
    }

    // ── Escenarios ─────────────────────────────────────────────────────

    [Fact]
    public async Task ADR053_contado_2_4348_registra_base_2_43_IVA_0_37_total_2_80_y_la_devolucion_total_lo_revierte()
    {
        var invoice = await AuthorizeAdr053InvoiceAsync(null, null, new Adr053Line(1m, 2.4348m));
        invoice.GrandTotal.Should().Be(2.80m);
        await AssertInvoiceEntryAsync(invoice, 2.80m);

        var salesReturn = await AuthorizeAdr053ReturnAsync(invoice, SalesReturnRefundMethod.Cash, (0, 1m));

        await AssertReturnEntryAsync(salesReturn, SalesReturnRefundMethod.Cash);
        var sale = await Adr053EntryAsync(invoice.Id, "InvoiceIssued");
        var refund = await Adr053EntryAsync(salesReturn.Id, "SalesReturn");
        Debit(refund, ReturnsAccount).Should().Be(Credit(sale, SalesAccount));
        Debit(refund, VatAccount).Should().Be(Credit(sale, VatAccount));
        Credit(refund, CashAccount).Should().Be(Debit(sale, CashAccount), "la devolución total revierte el cobro");
    }

    [Fact]
    public async Task ADR053_credito_dos_lineas_de_0_10_registra_IVA_consolidado_0_03_en_CxC()
    {
        var invoice = await AuthorizeAdr053InvoiceAsync(0m, null, new Adr053Line(1m, 0.10m), new Adr053Line(1m, 0.10m));

        invoice.GrandTotal.Should().Be(0.23m);
        await AssertInvoiceEntryAsync(invoice, 0m);
        var entry = await Adr053EntryAsync(invoice.Id, "InvoiceIssued");
        (Debit(entry, ReceivableAccount), Credit(entry, SalesAccount), Credit(entry, VatAccount))
            .Should()
            .Be((0.23m, 0.20m, 0.03m));

        var salesReturn = await AuthorizeAdr053ReturnAsync(invoice, SalesReturnRefundMethod.ReceivableCredit, (0, 1m), (1, 1m));
        await AssertReturnEntryAsync(salesReturn, SalesReturnRefundMethod.ReceivableCredit);
        salesReturn.TotalVat.Should().Be(0.03m);
    }

    [Fact]
    public async Task ADR053_mixta_con_descuento_de_linea_y_global_ICE_e_IRBPNR_cuadra_por_cuenta()
    {
        var invoice = await AuthorizeAdr053InvoiceAsync(
            20m,
            5m,
            new Adr053Line(3m, 10m),
            new Adr053Line(1m, 10m, Special: l => l.ApplyTaxes("4", 15m, "IVA", "3031", 75m, "ICE")),
            new Adr053Line(
                2m,
                6m,
                ConversionFactor: 6m,
                Special: l => l.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m)
            ),
            new Adr053Line(2.5m, 1.99m, VatRate: 5m),
            new Adr053Line(
                3m,
                5m,
                VatRate: 0m,
                Special: l => l.ApplyTaxes("0", 0m, "IVA 0%", "3053", 0m, "ICE", SriTaxCalculationType.Specific, 0.16m)
            )
        );

        invoice.TotalDiscount.Should().BeGreaterThan(0m);
        invoice.TotalIce.Should().BeGreaterThan(0m);
        invoice.TotalIrbpnr.Should().Be(0.24m);
        await AssertInvoiceEntryAsync(invoice, 20m);

        // Debe: Caja 20.00 + CxC 64.95 + Descuento 3.60 = 88.55
        // Haber: Ventas 71.98 + IVA 8.72 (15 %: 8.48; 5 %: 0.24) + ICE 7.61 (7.13 + 0.48) + IRBPNR 0.24 = 88.55
        var entry = await Adr053EntryAsync(invoice.Id, "InvoiceIssued");
        (Debit(entry, CashAccount), Debit(entry, ReceivableAccount), Debit(entry, DiscountAccount))
            .Should()
            .Be((20.00m, 64.95m, 3.60m));
        (Credit(entry, SalesAccount), Credit(entry, VatAccount), Credit(entry, IceAccount), Credit(entry, IrbpnrAccount))
            .Should()
            .Be((71.98m, 8.72m, 7.61m, 0.24m));
        invoice.GrandTotal.Should().Be(84.95m);
    }

    [Theory]
    [InlineData("0.333333")]
    [InlineData("0.335")]
    public async Task ADR053_devoluciones_parciales_sucesivas_liquidan_exactamente_lo_facturado(string unitPrice)
    {
        var invoice = await AuthorizeAdr053InvoiceAsync(
            null,
            null,
            new Adr053Line(3m, decimal.Parse(unitPrice, System.Globalization.CultureInfo.InvariantCulture))
        );
        await AssertInvoiceEntryAsync(invoice, invoice.GrandTotal);

        var returns = new List<SalesReturn>();
        for (var i = 0; i < 3; i++)
        {
            var salesReturn = await AuthorizeAdr053ReturnAsync(invoice, SalesReturnRefundMethod.Cash, (0, 1m));
            await AssertReturnEntryAsync(salesReturn, SalesReturnRefundMethod.Cash);
            returns.Add(salesReturn);
        }

        var sale = await Adr053EntryAsync(invoice.Id, "InvoiceIssued");
        returns.Sum(r => r.Subtotal - r.TotalDiscount).Should().Be(Credit(sale, SalesAccount) - Debit(sale, DiscountAccount));
        returns.Sum(r => r.TotalVat).Should().Be(Credit(sale, VatAccount));
        returns.Sum(r => r.GrandTotal).Should().Be(Debit(sale, CashAccount), "Σ reembolsos = cobro, sin residuo");
    }
}
