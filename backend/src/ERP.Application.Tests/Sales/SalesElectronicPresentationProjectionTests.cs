using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using FluentAssertions;

namespace ERP.Application.Tests.Sales;

public sealed class SalesElectronicPresentationProjectionTests
{
    [Theory]
    [InlineData("UNIT", "UNIT", 1, 1, "UNIT")]
    [InlineData("CAJA", "UNIT", 6, 2, "CAJA × 6 UNIT")]
    [InlineData("CAJA", "UNIT", 12, 1, "CAJA × 12 UNIT")]
    [InlineData("KG", "KG", 1, 0.125, "KG")]
    public void Projection_uses_persisted_codes_and_exact_factor_without_altering_commercial_values(
        string uom, string baseUom, decimal factor, decimal quantity, string expected)
    {
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var invoice = SalesInvoice.CreateDraft(tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            CustomerSnapshot.Create("Prueba", "1710034065", "05"), "001-001-000000001", new(2026, 12, 1), user,
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0), Guid.NewGuid(),
            ERP.Domain.Modules.Company.Enums.EmissionType.Electronic, sriPaymentMethodCode: "01");
        var line = SalesInvoiceDetail.Create(invoice.Id, tenant, "Descripción personalizada", quantity, 10m, "0", uom,
            snapshotSku: "MISMO-PRODUCTO", conversionFactor: factor, baseUomCode: baseUom);
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        invoice.ReplaceLines([line], SalesTestFiscalScale.Maximum, user);
        var result = SalesElectronicDocumentProjection.Project([
            new(line.SnapshotSku!, line.Description, line.Quantity, line.UnitPrice, invoice.FiscalLineNumber(line),
                line.UomCode, line.BaseUomCode, line.ConversionFactor)], invoice.FiscalDocument(),
            invoice.TotalWithoutTaxes, invoice.TotalDiscount, invoice.GrandTotal, invoice.CurrencyCode);
        var detail = result.Details.Single();
        detail.AdditionalDetails.Should().ContainSingle().Which.Value.Should().Be(expected);
        detail.Description.Should().Be(line.Description);
        detail.Quantity.Should().Be(quantity);
        detail.UnitPrice.Should().Be(10m);
        result.Totals.GrandTotal.Should().Be(invoice.GrandTotal);
    }
}
