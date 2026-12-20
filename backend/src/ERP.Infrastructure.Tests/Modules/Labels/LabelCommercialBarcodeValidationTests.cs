using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Items.Commercial;
using ERP.Application.Modules.Labels;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Domain.Modules.Labels.ValueObjects;
using ERP.Infrastructure.Labels;
using FluentAssertions;
using Moq;

namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>
/// LABELS-L3-C.1 — el proveedor comercial rechaza barcodes incompatibles con Labels V1 usando la misma
/// autoridad de simbología y contenido que la composición (<see cref="ZXingLabelBarcodeEncoder"/>).
/// </summary>
public sealed class LabelCommercialBarcodeValidationTests
{
    private const string Barcode = """{"schemaVersion":1,"widthMm":60,"heightMm":40,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Barcode","xMm":0,"yMm":0,"widthMm":60,"heightMm":40,"field":"barcode.value","showText":false}]}""";
    private const string Rectangle = """{"schemaVersion":1,"widthMm":60,"heightMm":40,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Rectangle","xMm":0,"yMm":0,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""";

    private static async Task<Result<LabelCommercialData>> Resolve(string value, string type, string definition = Barcode)
    {
        var context = new Mock<IOperationalContext>();
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.TenantId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.CompanyId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.Role).Returns("User");
        var authorizer = new Mock<IRuntimePermissionAuthorizer>();
        authorizer.Setup(x => x.IsAuthorizedAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var fonts = new Mock<ILabelFontCatalog>();
        fonts.SetupGet(x => x.Families).Returns(["Arial"]);
        var items = new Mock<IItemCommercialIdentityReader>();
        items.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<ItemSelectionReference>>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ItemSelectionReference> refs, bool _, CancellationToken _) => refs.Select(r =>
                new ItemCommercialIdentityResult(new(r.ItemId, Guid.NewGuid(), null, "Nombre", "SKU", null, "Unidad", 1m,
                    new(value, type), null), null)).ToArray());
        var provider = new LabelCommercialDataProvider(context.Object, authorizer.Object, fonts.Object, items.Object,
            Mock.Of<ISalesPresentationPriceReader>(MockBehavior.Strict), Mock.Of<ILabelLogoSource>(MockBehavior.Strict),
            new ZXingLabelBarcodeEncoder());
        return await provider.ResolveAsync(new(LabelContext.Items, definition,
            [new(Guid.NewGuid(), Guid.NewGuid(), null, null, 1)]), default);
    }

    [Theory]
    [InlineData("https://example.test", "QR")]
    [InlineData("0012345678905", "Other")]
    [InlineData("0012345678904", "EAN13")]  // dígito verificador inválido
    [InlineData("001234567890", "EAN13")]   // longitud distinta: nunca se completa
    [InlineData("1234567A", "EAN8")]
    [InlineData("CAFÉ-ÑANDÚ", "Code128")]
    [InlineData("INT-\u0007", "Internal")]
    public async Task Rejects_incompatible_symbology_or_content_during_commercial_resolution(string value, string type)
    {
        var result = await Resolve(value, type);
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().StartWith("Fila 1: Código de barras incompatible con etiquetas:");
    }

    [Theory]
    [InlineData("0012345678905", "EAN13")]
    [InlineData("96385074", "EAN8")]
    [InlineData("ABC-123", "Code128")]
    [InlineData("INT-6f1c2d4e-0b7a-4c55-9a3e-2f1d0c9b8a77", "Internal")]
    public async Task Accepts_compatible_codes_exactly_as_registered(string value, string type)
    {
        var result = await Resolve(value, type);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Rows.Single().Data.Barcode.Should().Be(new LabelBarcodeData(value, type));
    }

    [Fact]
    public async Task Template_without_barcode_does_not_validate_the_registered_code()
    {
        var result = await Resolve("https://example.test", "QR", Rectangle);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Rows.Single().Data.Barcode.Should().BeNull();
    }
}
