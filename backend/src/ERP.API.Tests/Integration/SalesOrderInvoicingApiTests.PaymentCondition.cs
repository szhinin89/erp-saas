using System.Net;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Accounting.ValueObjects;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.API.Tests.Integration;

public sealed partial class SalesOrderInvoicingApiTests
{
    [Fact]
    public async Task PaymentCondition01_CreditOrder_FullImmediatePaymentPreservesLockedTermAndRejection()
    {
        await SignInAndOpenCashAsync();
        var payload = System.Text.Json.JsonSerializer.SerializeToNode(
            OrderPayload(Line(_f.ItemId, 1m, 20m, _f.WarehouseId)))!.AsObject();
        payload["paymentTermId"] = _f.CreditPaymentTermId;
        var created = await PostAsync(Orders, payload);
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var id = await InvoiceAsync(Id(Data(created.Body)));
        await PayAsync(id);
        var before = await EffectsAsync();
        var rejected = await PostAsync($"{Invoices}/{id}/authorize", new { });
        rejected.Status.Should().Be(HttpStatusCode.UnprocessableEntity, rejected.Body);
        (await EffectsAsync()).Should().Be(before);
        var invoice = await DataAsync(GetAsync($"{Invoices}/{id}"));
        invoice.GetProperty("paymentTermId").GetGuid().Should().Be(_f.CreditPaymentTermId);
        invoice.GetProperty("status").GetString().Should().Be("Draft");
    }

    [Theory]
    [InlineData(0)] // Cash
    [InlineData(1)] // Transfer
    [InlineData(2)] // Combined immediate payments
    [InlineData(3)] // Cash and credit
    [InlineData(4)] // Credit
    public async Task PaymentCondition01_CreditCustomer_EffectiveTermAndFinancialIntegrity(int scenario)
    {
        var user = await SignInAndOpenCashAsync();
        Guid customerId, transferId, bankId;
        await using (var seed = Db(out var scope))
        using (scope)
        {
            var customer = BusinessPartner.Create(_f.TenantId, "08", Guid.NewGuid().ToString("N")[..16],
                1, "Payment condition customer", user);
            customerId = customer.Id;
            seed.BusinessPartners.Add(customer);
            await seed.SaveChangesAsync();
            seed.BusinessPartnerRoles.Add(BusinessPartnerRole.Create(_f.TenantId, customer.Id, RoleType.Customer, user));
            seed.CompanyBpSalesSettings.Add(CompanyBpSalesSettings.Create(_f.TenantId, _f.CompanyId,
                customer.Id, _f.CreditPaymentTermId, user));
            var account = Account.Create(_f.TenantId, _f.CompanyId,
                AccountCode.Create($"1.9.{Random.Shared.Next(1, 999999)}"), "Test bank", null,
                AccountType.Asset, AccountNature.Debit, true, user);
            var bank = Bank.Create(_f.TenantId, $"PC{Guid.NewGuid():N}"[..12], "Test bank", "Test", user);
            seed.Accounts.Add(account);
            seed.Banks.Add(bank);
            await seed.SaveChangesAsync();
            var destination = CompanyBankAccount.Create(_f.TenantId, _f.CompanyId, bank.Id,
                BankAccountType.Checking, Guid.NewGuid().ToString("N")[..12], "Test destination", account.Id, user);
            seed.CompanyBankAccounts.Add(destination);
            bankId = destination.Id;
            var transfer = PaymentMethod.Create(_f.TenantId, $"PC{Guid.NewGuid():N}"[..12], "Transfer",
                true, false, 3, user, PaymentMethodDetailType.Transfer);
            seed.PaymentMethods.Add(transfer);
            transferId = transfer.Id;
            await seed.SaveChangesAsync();
        }
        var lines = new[] { new { itemId = _f.ItemId, description = "Payment condition",
            quantity = 1m, unitPrice = 20m, vatCode = _f.VatCode, warehouseId = _f.WarehouseId } };
        // No payments yet: the customer's usual Credit 30 term is retained.
        var created = await PostAsync(Invoices, new { customerId, issueDate = Today(), lines });
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var draft = Data(created.Body);
        draft.GetProperty("paymentTermId").GetGuid().Should().Be(_f.CreditPaymentTermId);
        var id = draft.GetProperty("id").GetGuid();
        var total = draft.GetProperty("grandTotal").GetDecimal();
        var cash = scenario == 0 ? total : scenario is 2 or 3 ? 4m : 0m;
        var pending = scenario == 3 ? total - cash : scenario == 4 ? total : 0m;
        var payments = new List<object>();
        if (cash > 0) payments.Add(new { paymentMethodId = _f.PaymentMethodId, amount = cash });
        if (scenario is 1 or 2) payments.Add(new { paymentMethodId = transferId, amount = total - cash,
            reference = "PC-TRANSFER", transferDetail = new { companyBankAccountId = bankId,
                receiptNumber = "PC-TRANSFER", transferDate = Today() } });
        if (pending > 0) payments.Add(new { paymentMethodId = _f.CreditPaymentMethodId, amount = pending });
        var updated = await PutAsync($"{Invoices}/{id}", new { id, customerId, issueDate = Today(), lines,
            paymentTermId = _f.CreditPaymentTermId, payments });
        updated.Status.Should().Be(HttpStatusCode.OK, updated.Body);
        var paid = Data(updated.Body);
        paid.GetProperty("paymentTermId").GetGuid().Should().Be(pending == 0
            ? _f.CashPaymentTermId : _f.CreditPaymentTermId);
        paid.GetProperty("grandTotal").GetDecimal().Should().Be(total);
        if (pending == 0)
        {
            // A stale cash draft may predate this fix; authorization must also remove its debt schedule.
            await using var stale = Db(out var staleScope);
            using var staleOwner = staleScope;
            var staleInvoice = await stale.SalesInvoices.SingleAsync(i => i.Id == id);
            staleInvoice.GeneratePaymentSchedule(total);
            stale.AddRange(staleInvoice.PaymentSchedules);
            await stale.SaveChangesAsync();
        }
        var authorized = await PostAsync($"{Invoices}/{id}/authorize", new { });
        authorized.Status.Should().Be(HttpStatusCode.OK, authorized.Body);
        // Repeating authorization must not repeat any financial effect.
        (await PostAsync($"{Invoices}/{id}/authorize", new { })).Status.Should().Be(HttpStatusCode.OK);
        await using var verify = Db(out var verifyScope);
        using var _ = verifyScope;
        var invoice = await verify.SalesInvoices.Include(i => i.PaymentSchedules).SingleAsync(i => i.Id == id);
        invoice.GrandTotal.Should().Be(total);
        invoice.CreditTermDays.Should().Be(pending == 0 ? 0 : 30);
        invoice.PaymentSchedules.Sum(s => s.Amount).Should().Be(pending);
        if (pending == 0) invoice.DueDate.Should().BeNull();
        var receivables = await verify.SalesReceivables.Include(r => r.Installments).Where(r => r.InvoiceId == id).ToListAsync();
        receivables.Should().HaveCount(pending == 0 ? 0 : 1);
        receivables.Sum(r => r.OriginalAmount).Should().Be(pending);
        receivables.SelectMany(r => r.Installments).Sum(i => i.Amount).Should().Be(pending);
        var movements = await verify.CashMovements.Where(m => m.ReferenceId == id).ToListAsync();
        movements.Should().HaveCount(cash > 0 ? 1 : 0);
        movements.Sum(m => m.Amount).Should().Be(cash);
        var entry = await verify.JournalEntries.Include(e => e.Lines)
            .SingleAsync(e => e.SourceEventId == id && e.SourceEventType == "InvoiceIssued");
        entry.Status.Should().Be(JournalEntryStatus.Posted);
        entry.Lines.Sum(l => l.Debit).Should().Be(total);
        entry.Lines.Sum(l => l.Credit).Should().Be(total);
        var receivableAccount = await verify.Accounts.SingleAsync(a => a.CompanyId == _f.CompanyId
            && a.Code == AccountCode.Create("1.1.03.001"));
        entry.Lines.Where(l => l.AccountId == receivableAccount.Id).Sum(l => l.Debit).Should().Be(pending);
        (await verify.CompanyBpSalesSettings.SingleAsync(s => s.BusinessPartnerId == customerId))
            .PaymentTermId.Should().Be(_f.CreditPaymentTermId);
    }
}
