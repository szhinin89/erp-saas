using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>
/// ADR-053 §20 — <see cref="SalesInvoice.Authorize"/> exige el cuadre exacto cobros aplicados +
/// crédito = total declarado. Una diferencia admitida por tolerancia dejaba CxC contable sin cuenta
/// por cobrar (pago menor) o un asiento descuadrado (pago mayor); no existe tolerancia financiera.
/// </summary>
public sealed class SalesInvoiceSettlementToleranceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static SalesInvoice CreateDraftWithTotal(decimal unitPrice, decimal paymentAmount)
    {
        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0);

        var inv = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            customer,
            invoiceNumber: "DRAFT-TOLERANCE",
            issueDate: new DateOnly(2026, 7, 25),
            createdBy: UserId,
            paymentTerm: paymentTerm,
            cashSessionId: Guid.NewGuid(),
            emissionType: EmissionType.Physical
        );

        var line = SalesInvoiceDetail.Create(
            inv.Id,
            TenantId,
            "Producto Test",
            quantity: 1,
            unitPrice: unitPrice,
            vatCode: "0",
            uomCode: "UNIT"
        );
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, UserId);

        var payment = SalesInvoicePayment.Create(
            inv.Id,
            TenantId,
            Guid.NewGuid(),
            "01",
            "Efectivo",
            paymentAmount
        );
        inv.ReplacePayments(new[] { payment }, UserId);

        return inv;
    }

    [Fact]
    public void Authorize_con_cobros_exactos_al_total_se_autoriza_y_persiste_el_pago_real()
    {
        var inv = CreateDraftWithTotal(unitPrice: 4.00m, paymentAmount: 4.00m);

        inv.Authorize(UserId, cashApplied: 4.00m);

        inv.Status.Should().Be(Domain.Modules.Sales.Enums.SalesInvoiceStatus.Authorized);
        inv.Payments.Single().Amount.Should().Be(4.00m);
    }

    [Theory]
    [InlineData("3.99")] // falta 0.01
    [InlineData("3.98")] // falta 0.02
    [InlineData("4.01")] // excede 0.01
    [InlineData("4.02")] // excede 0.02
    public void Authorize_con_cualquier_diferencia_de_cuadre_lanza_y_no_autoriza(string paid)
    {
        var amount = decimal.Parse(paid, System.Globalization.CultureInfo.InvariantCulture);
        var inv = CreateDraftWithTotal(unitPrice: 4.00m, paymentAmount: amount);

        var act = () => inv.Authorize(UserId, cashApplied: amount);

        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no coincide con el total*");
        inv.Status.Should().Be(Domain.Modules.Sales.Enums.SalesInvoiceStatus.Draft);
        inv.AuthorizedGrandTotal.Should().BeNull();
    }
}
