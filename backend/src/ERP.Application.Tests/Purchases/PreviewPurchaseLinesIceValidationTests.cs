using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Purchases.LinePreview;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using Moq;
using PurchaseTaxResolver = ERP.Application.Modules.Purchases.Services.ISriTaxResolver;

namespace ERP.Application.Tests.Purchases;

/// <summary>
/// ADR-054 (H3) — la vista previa valida el ICE manual con la regla oficial del guardado del borrador:
/// un ICE inexistente, inactivo, específico sin evidencia XML o sin tarifa rechaza la línea con el mismo
/// mensaje en lugar de mostrar un costo que omite el impuesto.
/// </summary>
public sealed class PreviewPurchaseLinesIceValidationTests
{
    private readonly Mock<PurchaseTaxResolver> _tax = new();

    private PreviewPurchaseLinesHandler Handler()
    {
        var precision = new Mock<ICompanyPrecisionPolicyProvider>();
        precision.Setup(p => p.GetEffectiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EffectivePrecisionPolicyDto(
                "StandardCommercial", 2, 4, 4, 2, 6, 6, 6, 0.01m, false, null, null, 2, 2, 2, 2, 2, 2, 2));
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(t => t.TenantId).Returns(Guid.NewGuid());
        var company = new Mock<ICurrentCompany>();
        company.SetupGet(c => c.CompanyId).Returns(Guid.NewGuid());
        return new PreviewPurchaseLinesHandler(Mock.Of<IItemRepository>(), precision.Object, tenant.Object,
            company.Object, _tax.Object, Mock.Of<IPurchaseReceptionDocumentRepository>());
    }

    private static PurchaseLinePreviewInput ManualLine(string iceCode) =>
        new("1", null, null, 10m, 1.50m, null, null, null, 0m, null, null, 0m, 0m,
            false, null, null, null, null, IceCode: iceCode);

    private async Task<PurchaseLinePreviewResultDto> PreviewAsync(string iceCode)
    {
        var result = await Handler().Handle(new PreviewPurchaseLinesQuery([ManualLine(iceCode)]), CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return result.Value!.Single();
    }

    [Fact]
    public async Task ICE_inexistente_o_inactivo_rechaza_la_linea()
    {
        _tax.Setup(t => t.GetIceCatalogEntryAsync("9999", It.IsAny<CancellationToken>()))
            .ReturnsAsync((SriTaxCatalogEntry?)null);

        var line = await PreviewAsync("9999");

        line.Line.Should().BeNull("un costo sin el impuesto no se presenta como definitivo");
        line.Error.Should().Be("Código ICE '9999' no encontrado o inactivo.");
    }

    [Fact]
    public async Task ICE_especifico_sin_evidencia_XML_rechaza_la_linea()
    {
        _tax.Setup(t => t.GetIceCatalogEntryAsync("3053", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SriTaxCatalogEntry("3053", "ICE bebidas azucaradas", null, 0.18m,
                SriTaxCalculationType.Specific));

        var line = await PreviewAsync("3053");

        line.Line.Should().BeNull();
        line.Error.Should().Contain("ICE 3053 requiere tarifa y base física verificadas");
    }

    [Fact]
    public async Task ICE_porcentual_sin_tarifa_rechaza_la_linea()
    {
        _tax.Setup(t => t.GetIceCatalogEntryAsync("3054", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SriTaxCatalogEntry("3054", "ICE", null, null, SriTaxCalculationType.Percentage));

        var line = await PreviewAsync("3054");

        line.Line.Should().BeNull();
        line.Error.Should().Contain("falta la tarifa ICE 3054");
    }

    [Fact]
    public async Task ICE_porcentual_activo_se_calcula()
    {
        _tax.Setup(t => t.GetIceCatalogEntryAsync("3054", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SriTaxCatalogEntry("3054", "ICE 10%", 10m, null, SriTaxCalculationType.Percentage));

        var line = await PreviewAsync("3054");

        line.Error.Should().BeNull();
        line.Line!.BaseUnitCost.Value.Should().Be(1.50m);
    }
}
