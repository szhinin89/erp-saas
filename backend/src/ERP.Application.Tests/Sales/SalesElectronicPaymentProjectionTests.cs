using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;

namespace ERP.Application.Tests.Sales;

public sealed class SalesElectronicPaymentProjectionTests
{
    private static (SalesInvoice Invoice, Dictionary<Guid, PaymentMethod> Methods, Dictionary<Guid, string> Codes)
        Build(bool credit, bool mixed = false, bool splitCode = false)
    {
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var invoice = SalesInvoice.CreateDraft(tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            CustomerSnapshot.Create("Cliente de prueba", "1710034065", "05"), "001-001-000000001",
            new DateOnly(2026, 12, 1), user, PaymentTermSnapshot.Create(Guid.NewGuid(), "Plazo", 1, credit ? 30 : 0),
            cashSessionId: Guid.NewGuid(), emissionType: ERP.Domain.Modules.Company.Enums.EmissionType.Electronic,
            sriPaymentMethodCode: "20");
        var line = SalesInvoiceDetail.Create(invoice.Id, tenant, "Producto", 1m, 100m, "0", "UNIT", snapshotSku: "TEST");
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        invoice.ReplaceLines([line], SalesTestFiscalScale.Maximum, user);
        var methods = new Dictionary<Guid, PaymentMethod>();
        var codes = new Dictionary<Guid, string>();
        var payments = new List<SalesInvoicePayment>();
        void Add(bool financed, decimal amount, string sri)
        {
            var method = PaymentMethod.Create(tenant, Guid.NewGuid().ToString("N")[..10], "Método", false, financed, 1, user);
            methods.Add(method.Id, method);
            var payment = SalesInvoicePayment.Create(invoice.Id, tenant, method.Id, method.Code, method.Name, amount);
            payments.Add(payment);
            codes.Add(payment.Id, sri);
        }
        if (mixed) Add(false, 40m, "01");
        var balance = mixed ? 60m : 100m;
        if (splitCode) { Add(true, balance / 2, "19"); Add(true, balance / 2, "20"); }
        else Add(credit, balance, "20");
        invoice.ReplacePayments(payments, user);
        if (credit) invoice.ReplacePaymentSchedule([(1, invoice.IssueDate.AddDays(10), balance / 2, null),
            (2, invoice.IssueDate.AddDays(45), balance / 2, "Manual")], balance);
        return (invoice, methods, codes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Credit_uses_original_manual_due_dates_and_only_financed_balance(bool mixed)
    {
        var (invoice, methods, codes) = Build(true, mixed);
        var before = invoice.GrandTotal;
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Sum(p => p.Amount).Should().Be(before);
        result.Value!.Where(p => p.Term.HasValue).Select(p => p.Term).Should().Equal(10, 45);
        result.Value!.Where(p => p.Term.HasValue).Should().OnlyContain(p => p.TimeUnit == "dias");
        result.Value!.Count.Should().Be(mixed ? 3 : 2);
        invoice.GrandTotal.Should().Be(before);
        invoice.PaymentSchedules.Should().HaveCount(2);
    }

    [Fact]
    public void A_schedule_due_on_issue_date_keeps_zero_days_without_changing_the_schedule()
    {
        var (invoice, methods, codes) = Build(true);
        invoice.ReplacePaymentSchedule([(1, invoice.IssueDate, 50m, null), (2, invoice.IssueDate.AddDays(30), 50m, null)]);
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Select(p => p.Term).Should().Equal(0, 30);
        invoice.PaymentSchedules.Select(s => s.DueDate).Should().Equal(invoice.IssueDate, invoice.IssueDate.AddDays(30));
    }

    [Fact]
    public void A_due_date_before_issue_is_rejected()
    {
        var (invoice, methods, codes) = Build(true);
        var replace = () => invoice.ReplacePaymentSchedule([(1, invoice.IssueDate.AddDays(-1), 100m, null)]);
        replace.Should().Throw<ArgumentException>();
        typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.DueDate))!
            .SetValue(invoice.PaymentSchedules.First(), invoice.IssueDate.AddDays(-1));
        SalesElectronicPaymentProjection.Project(invoice, methods, codes).IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void Cash_has_no_fictitious_terms()
    {
        var (invoice, methods, codes) = Build(false);
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().OnlyContain(p => p.Term == null && p.TimeUnit == null);
    }

    [Fact]
    public void Multiple_credit_codes_keep_original_payments_without_assigning_installments()
    {
        var (invoice, methods, codes) = Build(true, splitCode: true);
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Select(p => p.PaymentMethodCode).Should().Equal(invoice.Payments.Select(p => codes[p.Id]));
        result.Value!.Select(p => p.Amount).Should().Equal(invoice.Payments.Select(p => p.Amount));
        result.Value!.Should().OnlyContain(p => p.Term == null && p.TimeUnit == null);
    }

    [Fact]
    public void Multiple_credit_methods_with_same_sri_code_do_not_duplicate_installments()
    {
        var (invoice, methods, codes) = Build(true, splitCode: true);
        foreach (var key in codes.Keys.ToArray()) codes[key] = "20";
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().HaveCount(2);
        result.Value.Sum(p => p.Amount).Should().Be(100m);
    }

    [Fact]
    public void Missing_method_with_credit_schedule_is_not_guessed()
    {
        var (invoice, methods, codes) = Build(true);
        methods.Clear();
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().ContainSingle(p => p.Amount == 100m && p.PaymentMethodCode == "20" && p.Term == null);
    }

    [Fact]
    public void Inconsistent_original_schedule_keeps_original_payments_without_compensation()
    {
        var (invoice, methods, codes) = Build(true);
        typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.Amount))!
            .SetValue(invoice.PaymentSchedules.First(), 49.99m);
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().ContainSingle(p => p.Amount == 100m && p.Term == null);
        invoice.PaymentSchedules.First().Amount.Should().Be(49.99m);
    }

    [Fact]
    public void Missing_original_schedule_does_not_rebuild_from_payment_term()
    {
        var (invoice, methods, codes) = Build(false);
        invoice.UpdatePaymentTerm(PaymentTermSnapshot.Create(Guid.NewGuid(), "Crédito", 2, 15));
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Should().OnlyContain(p => p.Term == null);
    }

    [Theory]
    [InlineData("duplicate-number")]
    [InlineData("non-monetary-scale")]
    public void Non_usable_schedule_keeps_original_payment_rows_unchanged(string problem)
    {
        var (invoice, methods, codes) = Build(true);
        if (problem == "duplicate-number")
            typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.InstallmentNumber))!
                .SetValue(invoice.PaymentSchedules.First(), invoice.PaymentSchedules.Last().InstallmentNumber);
        else
        {
            typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.Amount))!
                .SetValue(invoice.PaymentSchedules.First(), 50.001m);
            typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.Amount))!
                .SetValue(invoice.PaymentSchedules.Last(), 49.999m);
        }
        var result = SalesElectronicPaymentProjection.Project(invoice, methods, codes);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Select(p => p.Amount).Should().Equal(invoice.Payments.Select(p => p.Amount));
        result.Value!.Select(p => p.PaymentMethodCode).Should().Equal(invoice.Payments.Select(p => codes[p.Id]));
        result.Value!.Should().OnlyContain(p => p.Term == null && p.TimeUnit == null);
    }

    [Fact]
    public void Payment_total_must_match_exactly()
    {
        var (invoice, methods, codes) = Build(false);
        typeof(SalesInvoicePayment).GetProperty(nameof(SalesInvoicePayment.Amount))!.SetValue(invoice.Payments.First(), 99.99m);
        var authorize = () => invoice.Authorize(Guid.NewGuid());
        authorize.Should().Throw<ERP.Domain.Exceptions.DomainRuleViolationException>();
        SalesElectronicPaymentProjection.Project(invoice, methods, codes).IsSuccess.Should().BeFalse();
    }
}
