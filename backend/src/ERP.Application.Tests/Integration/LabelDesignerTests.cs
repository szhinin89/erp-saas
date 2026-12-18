using ERP.Application.Common;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using Moq;

namespace ERP.Application.Tests.Integration;

public sealed class LabelDesignerTests
{
    private const string Logo = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Logo","xMm":0,"yMm":0,"widthMm":10,"heightMm":10}]}""";
    private readonly Mock<ILabelFontCatalog> fonts = new();
    private readonly Mock<IOperationalContext> context = new();
    private readonly Mock<ILabelPdfRenderer> renderer = new();
    public LabelDesignerTests()
    {
        fonts.SetupGet(x => x.Families).Returns(["Zeta", "Alpha"]);
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.TenantId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.CompanyId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
    }
    private LabelDesignerPreviewHandler Handler() => new(context.Object, fonts.Object, Mock.Of<ILabelBarcodeEncoder>(),
        new LabelComposer(fonts.Object, Mock.Of<ILabelTextMeasurer>(), Mock.Of<ILabelBarcodeEncoder>()), renderer.Object, new());

    [Fact]
    public async Task Fonts_are_the_runtime_catalog_in_ordinal_order()
    {
        var result = await new LabelFontsHandler(fonts.Object).Handle(new(), default);
        Assert.Equal(new[] { "Alpha", "Zeta" }, result.Value);
    }
    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    public async Task Preview_uses_one_exact_label_and_preserves_notices(int dpi)
    {
        LabelComposition? captured = null;
        renderer.Setup(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>()))
            .Callback<LabelComposition, CancellationToken>((value, _) => captured = value).Returns([1, 2]);
        var result = await Handler().Handle(new(Logo, dpi), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(50, captured!.PageWidthMm); Assert.Equal(30, captured.PageHeightMm);
        Assert.Single(captured.Pages); Assert.Single(captured.Pages[0].Labels);
        Assert.Equal(0, captured.Pages[0].Labels[0].XMm); Assert.Equal(0, captured.Pages[0].Labels[0].YMm);
        Assert.Equal(LabelNoticeCode.MissingLogo, Assert.Single(result.Value!.Notices).Code);
    }
    [Theory]
    [InlineData("{}", 203)]
    [InlineData(Logo, 204)]
    public async Task Invalid_definition_or_dpi_never_reaches_renderer(string definition, int dpi)
    {
        await Assert.ThrowsAsync<DomainRuleViolationException>(() => Handler().Handle(new(definition, dpi), default));
        renderer.Verify(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task Requires_operating_context_and_propagates_cancellation()
    {
        context.SetupGet(x => x.HasCompany).Returns(false);
        await Assert.ThrowsAsync<DomainRuleViolationException>(() => Handler().Handle(new(Logo, 203), default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Handler().Handle(new(Logo, 203), new CancellationToken(true)));
    }
    [Fact]
    public void Concurrent_limit_is_partitioned_and_releases_slots()
    {
        var slots = new LabelJobSlots(); var tenant = Guid.NewGuid(); var company = Guid.NewGuid(); var user = Guid.NewGuid();
        using var a = slots.Acquire(tenant, company, user);
        using var b = slots.Acquire(tenant, company, user);
        Assert.Throws<DomainRuleViolationException>(() => slots.Acquire(tenant, company, user));
        using var other = slots.Acquire(tenant, Guid.NewGuid(), user);
        a.Dispose(); a.Dispose();
        using var replacement = slots.Acquire(tenant, company, user);
    }
}
