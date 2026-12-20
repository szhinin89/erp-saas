using ERP.Application.Modules.Finance.DTOs;
using ERP.Application.Modules.Finance.UseCases.Payments;
using ERP.Application.Modules.Payables.UseCases;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Modules.Accounting.UseCases.JournalEntries;
using ERP.Domain.Modules.Accounting.Entities;
using FluentAssertions;

namespace ERP.Application.Tests.Finance;

public sealed class FinancialMonetaryIntegrityTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Theory]
    [InlineData(10.005, false)]
    [InlineData(100.004, false)]
    [InlineData(10.0100, true)]
    public void Financial_boundaries_validate_each_component(decimal amount, bool valid)
    {
        new PaymentApplicationLineInputValidator().Validate(new PaymentApplicationLineInput(Id, null, amount)).IsValid.Should().Be(valid);
        new RegisterCollectionCommandValidator().Validate(new RegisterCollectionCommand(Id, amount, new(2026, 12, 6), null, null,
            [new PaymentApplicationLineInput(Id, null, amount)], ClientRequestId: Id)).IsValid.Should().Be(valid);
        new SupplierPaymentMethodLineRequestValidator().Validate(new SupplierPaymentMethodLineRequest(Id, null, Id, amount)).IsValid.Should().Be(valid);
        new SupplierPaymentApplicationLineRequestValidator().Validate(new SupplierPaymentApplicationLineRequest(Id, amount)).IsValid.Should().Be(valid);
        new SupplierPaymentAllocationLineRequestValidator().Validate(new SupplierPaymentAllocationLineRequest(0, 0, amount)).IsValid.Should().Be(valid);
        new RegisterSupplierPaymentCommandValidator().Validate(new RegisterSupplierPaymentCommand(Id, new(2026, 12, 6), amount, null,
            [new(Id, null, Id, amount)], [new(Id, amount)], [new(0, 0, amount)])).IsValid.Should().Be(valid);
        new AuthorizeSalesReturnCommandValidator().Validate(new AuthorizeSalesReturnCommand(Id, [new("Cash", amount)])).IsValid.Should().Be(valid);
        ManualJournalLine[] lines = [new(Id, null, amount, 0m), new(Id, null, 0m, amount)];
        new CreateManualJournalValidator().Validate(new CreateManualJournalCommand(new(2026, 12, 6), "H1", null, lines, Id)).IsValid.Should().Be(valid);
        new EditManualJournalValidator().Validate(new EditManualJournalCommand(Id, 1, new(2026, 12, 6), "H1", null, lines)).IsValid.Should().Be(valid);
    }
}
