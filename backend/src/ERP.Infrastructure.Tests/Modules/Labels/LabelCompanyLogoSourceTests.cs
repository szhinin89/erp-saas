using ERP.Application.Common.Interfaces;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Infrastructure.Labels;
using FluentAssertions;
using Moq;
using SkiaSharp;

namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>LABELS-L3-C.1 — logotipo solo desde la marca oficial y el almacenamiento autorizado.</summary>
public sealed class LabelCompanyLogoSourceTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Company = Guid.NewGuid();
    private readonly Mock<ICompanyBrandingResolver> branding = new();
    private readonly Mock<IFileStorage> storage = new(MockBehavior.Strict);

    private LabelCompanyLogoSource Source(string? path)
    {
        branding.Setup(x => x.GetAsync(Tenant, Company, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyBrandingSettings(path, null, null, null, null));
        return new(branding.Object, storage.Object);
    }

    [Fact]
    public async Task Without_configured_or_stored_logo_returns_null()
    {
        (await Source(null).GetAsync(Tenant, Company, default)).Should().BeNull();
        storage.Setup(x => x.GetAsync("branding/missing.png", It.IsAny<CancellationToken>())).ReturnsAsync((Stream?)null);
        (await Source("branding/missing.png").GetAsync(Tenant, Company, default)).Should().BeNull();
    }

    [Fact]
    public async Task Reads_the_stored_image_with_its_real_pixel_size()
    {
        using var bitmap = new SKBitmap(30, 12);
        using var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();
        storage.Setup(x => x.GetAsync("branding/logo.png", It.IsAny<CancellationToken>())).ReturnsAsync(() => new MemoryStream(bytes));

        var logo = await Source("branding/logo.png").GetAsync(Tenant, Company, default);

        logo!.WidthPx.Should().Be(30);
        logo.HeightPx.Should().Be(12);
        logo.Content.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public async Task Rejects_content_that_is_not_an_image()
    {
        storage.Setup(x => x.GetAsync("branding/logo.png", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream("<svg/>"u8.ToArray()));
        await FluentActions.Awaiting(() => Source("branding/logo.png").GetAsync(Tenant, Company, default))
            .Should().ThrowAsync<DomainRuleViolationException>();
    }
}
