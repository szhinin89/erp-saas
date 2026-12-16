using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;

namespace ERP.Domain.Tests.Labels;

public sealed class LabelDomainTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly string[] Fonts = ["TestFont"];
    private const string TextId = "11111111-1111-1111-1111-111111111111";
    private const string OtherId = "22222222-2222-2222-2222-222222222222";

    private static string TextElement(string field = "product.name", string overflow = "Wrap") =>
        $$"""{"id":"{{TextId}}","type":"Text","xMm":1,"yMm":1,"widthMm":30,"heightMm":6,"field":"{{field}}","fontFamily":"TestFont","fontSizePt":10,"alignment":"Left","bold":false,"overflow":"{{overflow}}"}""";

    private static string Json(string elements, string width = "50") =>
        $$"""{"schemaVersion":1,"widthMm":{{width}},"heightMm":30,"elements":[{{elements}}]}""";

    private static LabelTemplateDefinition Definition() => LabelTemplateDefinition.Parse(Json(TextElement()), Fonts);

    [Fact]
    public void Publicar_editar_y_publicar_de_nuevo_conserva_la_version_anterior()
    {
        var (template, first) = LabelTemplate.Create(Tenant, Company, "Producto", Definition(), Actor);
        Assert.False(template.CanGenerateWith(first));
        template.Publish(first, Fonts, Actor);
        Assert.True(template.CanGenerateWith(first));
        Assert.Throws<DomainRuleViolationException>(() => template.UpdateDraft(first, Definition(), Actor));
        var second = template.CreateDraft(first, Fonts, Actor);
        Assert.Equal(2, second.VersionNumber);
        Assert.Throws<DomainRuleViolationException>(() => template.CreateDraft(first, Fonts, Actor));
        template.UpdateDraft(second, LabelTemplateDefinition.Parse(Json(TextElement(), "60"), Fonts), Actor);
        template.Publish(second, Fonts, Actor);
        Assert.Equal(50m, first.WidthMm);
        Assert.Equal(60m, second.WidthMm);
        Assert.True(first.IsPublished);
        Assert.False(template.CanGenerateWith(first));
        Assert.True(template.CanGenerateWith(second));
        template.Deactivate(Actor);
        Assert.False(template.CanGenerateWith(second));
    }

    [Fact]
    public void Rechaza_version_ajena_incluso_de_la_misma_empresa()
    {
        var (template, _) = LabelTemplate.Create(Tenant, Company, "A", Definition(), Actor);
        var (_, other) = LabelTemplate.Create(Tenant, Company, "B", Definition(), Actor);
        Assert.Throws<DomainRuleViolationException>(() => template.Publish(other, Fonts, Actor));
        var (_, foreign) = LabelTemplate.Create(Tenant, Guid.NewGuid(), "C", Definition(), Actor);
        Assert.Throws<DomainRuleViolationException>(() => template.Publish(foreign, Fonts, Actor));
    }

    [Fact]
    public void Duplicar_crea_identidad_y_borrador_independientes()
    {
        var (template, draft) = LabelTemplate.Create(Tenant, Company, "A", Definition(), Actor);
        template.Publish(draft, Fonts, Actor);
        var (copy, copyDraft) = template.Duplicate(draft, "Copia", Fonts, Actor);
        Assert.NotEqual(template.Id, copy.Id);
        Assert.NotEqual(draft.Id, copyDraft.Id);
        Assert.Equal(copy.Id, copyDraft.TemplateId);
        Assert.False(copyDraft.IsPublished);
        Assert.Null(copy.CurrentPublishedVersionId);
        Assert.Equal(draft.DefinitionJson, copyDraft.DefinitionJson);
    }

    [Fact]
    public void Borrador_vacio_permitido_pero_no_publicable()
    {
        var (template, draft) = LabelTemplate.Create(Tenant, Company, "A",
            LabelTemplateDefinition.Parse(Json(""), Fonts), Actor);
        Assert.Throws<DomainRuleViolationException>(() => template.Publish(draft, Fonts, Actor));
        Assert.False(draft.IsPublished);
        Assert.Null(template.CurrentPublishedVersionId);
    }

    [Theory]
    [InlineData("9.99")]
    [InlineData("50.001")]
    [InlineData("501")]
    public void Rechaza_dimensiones_invalidas(string width) =>
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(Json(TextElement(), width), Fonts));

    [Fact]
    public void Rechaza_propiedades_desconocidas_y_duplicadas()
    {
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(
            Json(TextElement()).Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"script\":\"x\""), Fonts));
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(
            Json(TextElement()).Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1"), Fonts));
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(Json(TextElement("secret.cost")), Fonts));
    }

    [Fact]
    public void Rechaza_fuente_no_autorizada_y_elemento_fuera_de_caja()
    {
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(Json(TextElement()), ["Otro"]));
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(
            Json(TextElement().Replace("\"xMm\":1", "\"xMm\":45")), Fonts));
    }

    [Fact]
    public void Protege_precio_y_codigo_de_barras_contra_recorte_y_solapamiento()
    {
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(Json(TextElement("price.final", "Truncate")), Fonts));
        var barcode = $$"""{"id":"{{OtherId}}","type":"Barcode","xMm":2,"yMm":2,"widthMm":30,"heightMm":10,"field":"barcode.value","showText":true}""";
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(Json(TextElement() + "," + barcode), Fonts));
    }

    [Fact]
    public void Permite_marco_decorativo_sin_invadir_el_precio()
    {
        var rectangle = $$"""{"id":"{{OtherId}}","type":"Rectangle","xMm":0,"yMm":0,"widthMm":50,"heightMm":30,"strokeMm":0.2}""";
        var result = LabelTemplateDefinition.Parse(Json(TextElement("price.final", "Reject") + "," + rectangle), Fonts);
        Assert.Equal(50m, result.WidthMm);
    }

    [Theory]
    [InlineData("\u0301")]
    [InlineData("Etiqueta\0")]
    public void Rechaza_nombres_invalidos_sin_mutar_registros(string name)
    {
        var definition = Definition();
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplate.Create(Tenant, Company, name, definition, Actor));
        var (template, _) = LabelTemplate.Create(Tenant, Company, "Original", definition, Actor);
        Assert.Throws<DomainRuleViolationException>(() => template.Rename(name, Actor));
        Assert.Equal("Original", template.Name);
        Assert.Equal("original", template.NormalizedName);
        Assert.Throws<DomainRuleViolationException>(() => LabelPaperFormat.Create(
            Tenant, Company, name, true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, Actor));
        var paper = LabelPaperFormat.Create(Tenant, Company, "Original", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, Actor);
        Assert.Throws<DomainRuleViolationException>(() => paper.Update(name, true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, Actor));
        Assert.Equal("Original", paper.Name);
        Assert.Equal("original", paper.NormalizedName);
    }

    [Fact]
    public void Rechaza_nulo_en_texto_fijo_antes_de_persistir_jsonb()
    {
        var json = Json(TextElement().Replace("\"field\":\"product.name\"", "\"text\":\"Etiqueta\\u0000\""));
        Assert.Throws<DomainRuleViolationException>(() => LabelTemplateDefinition.Parse(json, Fonts));
    }

    [Fact]
    public void Rechaza_nulo_en_nombre_de_perfil_pdf() =>
        Assert.Throws<DomainRuleViolationException>(() => new LabelPrintProfile("PDF\0", 203));

    [Fact]
    public void Papel_valida_cuadricula_y_aislamiento()
    {
        var (_, draft) = LabelTemplate.Create(Tenant, Company, "A", Definition(), Actor);
        var paper = LabelPaperFormat.Create(Tenant, Company, "A4", false, 210, 297, 5, 5, 5, 5, 3, 5, 2, 2, Actor);
        paper.EnsureCompatible(draft);
        Assert.Throws<DomainRuleViolationException>(() => LabelPaperFormat.Create(
            Tenant, Company, "Rollo", true, 50, 30, 0, 0, 0, 0, 2, 1, 0, 0, Actor));
        var tooSmall = LabelPaperFormat.Create(Tenant, Company, "Pequeño", true, 40, 30, 0, 0, 0, 0, 1, 1, 0, 0, Actor);
        Assert.Throws<DomainRuleViolationException>(() => tooSmall.EnsureCompatible(draft));
        var foreign = LabelPaperFormat.Create(Tenant, Guid.NewGuid(), "Ajeno", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, Actor);
        Assert.Throws<DomainRuleViolationException>(() => foreign.EnsureCompatible(draft));
    }
}
