using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Services;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Domain.Tests.Labels;

public sealed class LabelDefaultsTests
{
    [Theory]
    [InlineData(203)] [InlineData(300)]
    public void Pdf_profile_is_validated_and_integrated(int dpi)
    {
        var profile = new LabelPrintProfile(" PDF ", dpi);
        Assert.Equal("PDF", profile.Name); Assert.Equal(dpi, profile.Dpi);
        Assert.Throws<DomainRuleViolationException>(() => new LabelPrintProfile("PDF", 600));
        Assert.Throws<DomainRuleViolationException>(() => new LabelPrintProfile(" ", dpi));
    }
    [Fact]
    public void Names_follow_catalog_normalization()
    {
        Assert.Equal("etiqueta de cafe", LabelNameNormalizer.Normalize("  Etiqueta  de CAF\u00c9  "));
    }
    [Fact]
    public void Defaults_require_current_publication_scope_and_compatible_geometry()
    {
        var tenant = Guid.NewGuid(); var company = Guid.NewGuid(); var actor = Guid.NewGuid();
        var definition = LabelTemplateDefinition.Parse("""{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":1,"yMm":1,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""", []);
        var (t, v) = LabelTemplate.Create(tenant, company, "A", definition, actor);
        var p = LabelPaperFormat.Create(tenant, company, "P", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
        var profile = new LabelPrintProfile("PDF", 203);
        Assert.Throws<DomainRuleViolationException>(() => LabelContextDefault.Create(LabelContext.Central, t, v, p, profile, actor));
        t.Publish(v, [], actor);
        var d = LabelContextDefault.Create(LabelContext.Central, t, v, p, profile, actor);
        d.ValidateReferences(t, v, p);
        Assert.Throws<DomainRuleViolationException>(() => LabelContextDefault.Create((LabelContext)999, t, v, p, profile, actor));
        var foreign = LabelPaperFormat.Create(tenant, Guid.NewGuid(), "P", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
        Assert.Throws<DomainRuleViolationException>(() => d.Assign(t, v, foreign, profile, actor));
        t.Deactivate(actor);
        Assert.Throws<DomainRuleViolationException>(() => d.ValidateReferences(t, v, p));
        Assert.Equal(p.Id, d.PaperFormatId);
    }
    [Fact]
    public void Clearing_keeps_the_row_and_assigning_again_reactivates_it()
    {
        var tenant = Guid.NewGuid(); var company = Guid.NewGuid(); var actor = Guid.NewGuid();
        var definition = LabelTemplateDefinition.Parse("""{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":1,"yMm":1,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""", []);
        var (t, v) = LabelTemplate.Create(tenant, company, "A", definition, actor);
        t.Publish(v, [], actor);
        var p = LabelPaperFormat.Create(tenant, company, "P", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
        var d = LabelContextDefault.Create(LabelContext.Items, t, v, p, new LabelPrintProfile("PDF", 203), actor);
        Assert.True(d.IsActive);
        Assert.Throws<DomainRuleViolationException>(() => d.Clear(Guid.Empty));
        d.Clear(actor);
        Assert.False(d.IsActive);
        Assert.Equal(t.Id, d.TemplateId);
        Assert.Throws<DomainRuleViolationException>(() => d.Clear(actor));
        d.Assign(t, v, p, new LabelPrintProfile("PDF", 300), actor);
        Assert.True(d.IsActive); Assert.Equal(300, d.Dpi);
    }
}
