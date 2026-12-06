using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Payables.Entities;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

public sealed class FinancialMonetaryIntegrityTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateOnly Date = new(2026, 12, 6);

    private static Payment Collection(decimal amount) =>
        Payment.Create(Id, Id, PaymentDirection.Collection, Id, amount, Date, null, null, Id);

    [Fact]
    public void Collection_rejects_fractional_applications_before_event()
    {
        var payment = Collection(20.01m);
        var act = () => { payment.AddApplicationLine(Id, null, 10.005m); payment.AddApplicationLine(Id, null, 10.005m); payment.Apply(Id); };
        act.Should().Throw<DomainRuleViolationException>();
        payment.Lines.Should().BeEmpty();
        payment.DomainEvents.Should().BeEmpty();
        payment.Status.Should().Be(PaymentStatus.Draft);
    }

    [Theory]
    [InlineData(20.001)]
    [InlineData(100.004)]
    public void Collection_rejects_fractional_total(decimal amount) =>
        ((Action)(() => Collection(amount))).Should().Throw<DomainRuleViolationException>();

    [Fact]
    public void Collection_accepts_trailing_zeroes_and_exact_total_and_reverse()
    {
        var payment = Collection(20.0100m);
        payment.AddApplicationLine(Id, null, 10.0000m);
        payment.AddApplicationLine(Guid.NewGuid(), null, 10.0100m);
        payment.Apply(Id);
        payment.Lines.Sum(l => l.AppliedAmount).Should().Be(20.01m);
        payment.Reverse(Id, "Corrección");
        payment.Status.Should().Be(PaymentStatus.Reversed);
    }

    private static SupplierPayment Supplier(decimal total, decimal method, decimal first, decimal second, decimal allocationFirst, decimal allocationSecond) =>
        SupplierPayment.Create(Id, Id, Id, Id, Date, total, "H1", null,
            [new(Id, Id, null, method, TransactionDate: Date)],
            [new(Id, first), new(Guid.NewGuid(), second)],
            [new(0, 0, allocationFirst), new(0, 1, allocationSecond)], Id);

    [Theory]
    [InlineData(20.01, 20.01, 10.005, 10.005, 10.005, 10.005)]
    [InlineData(20.01, 20.01, 10, 10.01, 10.005, 10.005)]
    [InlineData(20.015, 20.015, 10, 10.015, 10, 10.015)]
    public void Supplier_rejects_fractional_components(decimal total, decimal method, decimal first, decimal second, decimal a, decimal b) =>
        ((Action)(() => Supplier(total, method, first, second, a, b))).Should().Throw<DomainRuleViolationException>();

    [Fact]
    public void Supplier_accepts_exact_applications_with_trailing_zeroes()
    {
        var payment = Supplier(20.0100m, 20.0100m, 10.000m, 10.010m, 10.000m, 10.010m);
        payment.AppliedAmount.Should().Be(20.01m);
        payment.UnappliedAmount.Should().Be(0m);
    }

    [Theory]
    [InlineData(50.005)]
    [InlineData(49.995)]
    [InlineData(100.004)]
    public void Refund_rejects_fractional_allocation(decimal amount) =>
        ((Action)(() => SalesReturnRefundAllocation.Create(Id, Id, SalesReturnRefundMethod.Cash, amount)))
            .Should().Throw<DomainRuleViolationException>();

    [Theory]
    [InlineData(10.005, 0)]
    [InlineData(0, 10.005)]
    public void Journal_rejects_fractional_component_even_if_mirror_could_balance(decimal debit, decimal credit) =>
        ((Action)(() => JournalEntryLine.Create(Id, Id, Id, null, debit, credit, 0)))
            .Should().Throw<DomainRuleViolationException>();

    [Fact]
    public void Journal_and_refund_accept_trailing_zeroes()
    {
        JournalEntryLine.Create(Id, Id, Id, null, 20.0100m, 0m, 0).Debit.Should().Be(20.01m);
        SalesReturnRefundAllocation.Create(Id, Id, SalesReturnRefundMethod.Cash, 100.000m).Amount.Should().Be(100m);
    }

    [Fact]
    public void Supplier_advance_rejects_fractional_amount()
    {
        var act = () => ERP.Domain.Modules.Purchases.Entities.SupplierCredit.CreateFromSupplierPayment(
            Id, Id, Id, Id, "USD", Id, 10.005m, Id);
        act.Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Supplier_rejects_fractional_distribution_even_when_all_sums_match()
    {
        var act = () => SupplierPayment.Create(Id, Id, Id, Id, Date, 20.01m, "H1", null,
            [new(Id, Id, null, 20.01m, TransactionDate: Date)], [new(Id, 20.01m)],
            [new(0, 0, 10.005m), new(0, 0, 10.005m)], Id);
        act.Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Supplier_rejects_fractional_methods_even_when_total_matches()
    {
        var act = () => SupplierPayment.Create(Id, Id, Id, Id, Date, 20.01m, "H1", null,
            [new(Id, Id, null, 10.005m, TransactionDate: Date), new(Id, Id, null, 10.005m, TransactionDate: Date)],
            [], [], Id, allowWithoutPayable: true, unappliedAmountConfirmed: true);
        act.Should().Throw<DomainRuleViolationException>();
    }

    [Theory]
    [InlineData(50.005, 49.995)]
    [InlineData(100.004, 0)]
    [InlineData(50, 49.99)]
    public void Return_rejects_invalid_refund_without_authorizing(decimal first, decimal second)
    {
        var returned = SalesReturn.CreateDraft(Id, Id, Id, Id, "H1", "Refund", Id);
        returned.AddLine(SalesTestReturnLines.Return(returned.Id, Id, 1m, 100m), Id);
        var act = () =>
        {
            returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, Id, SalesReturnRefundMethod.Cash, first), Id);
            if (second > 0)
                returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, Id, SalesReturnRefundMethod.ReceivableCredit, second), Id);
            returned.Authorize(Id);
        };
        act.Should().Throw<DomainRuleViolationException>();
        returned.Status.Should().Be(SalesReturnStatus.Draft);
        returned.AuthorizedGrandTotal.Should().BeNull();
    }
}
