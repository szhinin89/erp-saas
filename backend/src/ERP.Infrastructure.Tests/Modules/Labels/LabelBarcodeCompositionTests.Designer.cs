using System.Globalization;
using System.Text.Json;
using ERP.Application.Common;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Infrastructure.Labels;
using FluentAssertions;
using Moq;
namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>
/// LABELS-UX-02: la compatibilidad que el diseñador informa coincide con el resultado real del motor
/// (codificador ZXing, medidor Skia y compositor), con las muestras ficticias EAN-13, EAN-8 y Code 128.
/// </summary>
public sealed partial class LabelBarcodeCompositionTests
{
    private static readonly LabelFontCatalog Fonts = new();
    private static LabelComposer Composer() => new(Fonts, Measurer, Encoder);
    private const string BarcodeId = "33333333-3333-4333-8333-333333333333";

    private static LabelDesignerBarcodeCheckHandler CheckHandler()
    {
        var context = new Mock<IOperationalContext>();
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
        return new(context.Object, Fonts, Composer(), Encoder);
    }

    private static string Mm(decimal v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Design(decimal width, decimal height, decimal boxWidth, decimal boxHeight, bool showText,
        decimal x = 0, decimal y = 0, string extra = "") =>
        $$"""{"schemaVersion":1,"widthMm":{{Mm(width)}},"heightMm":{{Mm(height)}},"elements":[{"id":"{{BarcodeId}}","type":"Barcode","xMm":{{Mm(x)}},"yMm":{{Mm(y)}},"widthMm":{{Mm(boxWidth)}},"heightMm":{{Mm(boxHeight)}},"field":"barcode.value","showText":{{(showText ? "true" : "false")}}}{{extra}}]}""";

    /// <summary>Resultado del motor real: la misma composición del preview del diseñador.</summary>
    private static bool EngineComposes(string json, int dpi, string type, string? value = null)
    {
        try
        {
            Composer().Compose(new(json, new("Muestra", false, JsonDocument.Parse(json).RootElement.GetProperty("widthMm").GetDecimal(),
                JsonDocument.Parse(json).RootElement.GetProperty("heightMm").GetDecimal(), 0, 0, 0, 0, 1, 1, 0, 0),
                new("Preview", dpi), [new(Guid.NewGuid(), 1, LabelDesignerSamples.Product(LabelDesignerSamples.Barcode(type, value, Encoder)))], IssueScope: LabelIssueScope.Element));
            return true;
        }
        catch (DomainRuleViolationException) { return false; }
    }

    private static LabelDesignerBarcodeCheckDto Check(string json, int dpi, string type, string? value = null) =>
        CheckHandler().Handle(new(json, dpi, type, value), default).GetAwaiter().GetResult().Value!;

    public static TheoryData<decimal, decimal, decimal, decimal> Scenarios => new()
    {
        { 20, 20, 20, 20 },
        { 30, 20, 30, 20 },
        { 45, 30, 42, 26 },
        { 60, 40, 60, 40 },
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void La_compatibilidad_informada_coincide_con_el_motor_real(decimal width, decimal height, decimal boxWidth, decimal boxHeight)
    {
        foreach (var dpi in new[] { 203, 300 })
        foreach (var type in new[] { "EAN13", "EAN8", "Code128" })
        foreach (var showText in new[] { true, false })
        {
            var json = Design(width, height, boxWidth, boxHeight, showText);
            var result = Check(json, dpi, type).Elements.Should().ContainSingle().Subject;
            var because = $"{width}×{height}, caja {boxWidth}×{boxHeight}, {dpi} DPI, {type}, texto {showText}";
            result.Compatible.Should().Be(EngineComposes(json, dpi, type), because);
            result.Available.Should().Be(new LabelSizeDto(boxWidth, boxHeight));

            // Exacto al centésimo: el mínimo compone y un centésimo menos en cualquier eje no.
            var required = result.Required;
            if (required.WidthMm <= width && required.HeightMm <= height)
            {
                EngineComposes(Design(width, height, required.WidthMm, required.HeightMm, showText), dpi, type).Should().BeTrue(because);
                EngineComposes(Design(width, height, required.WidthMm - 0.01m, required.HeightMm, showText), dpi, type).Should().BeFalse(because);
                EngineComposes(Design(width, height, required.WidthMm, required.HeightMm - 0.01m, showText), dpi, type).Should().BeFalse(because);
                result.Adjustment.Should().Be(new LabelBoxDto(0, 0, required.WidthMm, required.HeightMm), because);
                result.AdjustmentBlocker.Should().BeNull();
            }
            else
            {
                result.Compatible.Should().BeFalse(because);
                result.Adjustment.Should().BeNull(because);
                result.AdjustmentBlocker.Should().Be("LabelTooSmall", because);
            }
        }
    }

    [Theory]
    [InlineData(203, "EAN13", false, 42.42, 26.00)]
    [InlineData(300, "EAN13", false, 38.27, 23.46)]
    [InlineData(203, "EAN8", false, 30.41, 20.74)]
    [InlineData(300, "EAN8", false, 27.44, 18.71)]
    public void El_minimo_sin_texto_es_el_simbolo_del_codificador(int dpi, string type, bool showText, double w, double h)
    {
        var check = Check(Design(60, 40, 60, 40, showText), dpi, type);
        check.MinimumWithoutText.Should().Be(new LabelSizeDto((decimal)w, (decimal)h));
        check.MinimumWithText.WidthMm.Should().BeGreaterThanOrEqualTo((decimal)w);
        check.MinimumWithText.HeightMm.Should().BeGreaterThan((decimal)h, "el texto legible ocupa una línea bajo las barras");
        check.SampleBarcodeType.Should().Be(type);
    }

    [Fact]
    public void Etiqueta_45x30_con_elemento_42x26_no_admite_EAN13_a_203_DPI_y_el_ajuste_lo_corrige()
    {
        var json = Design(45, 30, 42, 26, true, x: 1.5m, y: 2);
        var result = Check(json, 203, "EAN13").Elements.Single();
        result.Compatible.Should().BeFalse();
        EngineComposes(json, 203, "EAN13").Should().BeFalse();
        var fit = result.Adjustment!;
        (fit.XMm + fit.WidthMm).Should().BeLessThanOrEqualTo(45);
        (fit.YMm + fit.HeightMm).Should().BeLessThanOrEqualTo(30);
        EngineComposes(Design(45, 30, fit.WidthMm, fit.HeightMm, true, fit.XMm, fit.YMm), 203, "EAN13").Should().BeTrue();
    }

    [Fact]
    public void El_ajuste_no_invade_otros_elementos_ni_los_mueve()
    {
        // Un texto justo debajo de la caja actual: el alto mínimo lo invadiría.
        var text = $$""",{"id":"44444444-4444-4444-8444-444444444444","type":"Text","xMm":0,"yMm":28,"widthMm":60,"heightMm":8,"text":"Precio","fontFamily":"{{Fonts.Families.First()}}","fontSizePt":8,"alignment":"Left","bold":false,"overflow":"Reject"}""";
        var blocked = Check(Design(60, 40, 50, 20, true, extra: text), 203, "EAN13").Elements.Single();
        blocked.Compatible.Should().BeFalse();
        blocked.Adjustment.Should().BeNull();
        blocked.AdjustmentBlocker.Should().Be("Overlap");

        var free = Check(Design(60, 40, 50, 20, false, extra: text), 300, "EAN8").Elements.Single();
        free.Adjustment.Should().NotBeNull("con espacio suficiente el tamaño mínimo cabe sin mover el texto");
    }

    [Fact]
    public void Preview_del_disenador_nombra_el_elemento_y_la_generacion_la_fila_y_el_producto()
    {
        var json = Design(30, 20, 30, 20, true);
        var designer = () => Composer().Compose(new(json, new("Muestra", false, 30, 20, 0, 0, 0, 0, 1, 1, 0, 0), new("Preview", 203),
            [new(Guid.NewGuid(), 1, LabelDesignerSamples.Product(LabelDesignerSamples.Barcode("EAN13", null, Encoder)))], IssueScope: LabelIssueScope.Element));
        designer.Should().Throw<DomainRuleViolationException>()
            .WithMessage("Código de barras 1: el código de barras necesita más espacio. A 203 DPI requiere al menos *× * mm y su espacio mide 30.00 × 20.00 mm.*")
            .Which.Message.Should().NotContain("Fila");

        var operational = () => Composer().Compose(new(json, new("Rollo", true, 30, 20, 0, 0, 0, 0, 1, 1, 0, 0), new("PDF", 203),
            [new(Guid.NewGuid(), 1, new(ProductName: "Arroz 1 kg", Barcode: new("7861234567898", "EAN13")))]));
        operational.Should().Throw<DomainRuleViolationException>().WithMessage("Fila 1 («Arroz 1 kg»): el código de barras necesita más espacio.*");
    }

    [Fact]
    public void El_tipo_de_ejemplo_no_admitido_se_rechaza()
    {
        FluentActions.Invoking(() => LabelDesignerSamples.Barcode("QR", null, Encoder)).Should().Throw<DomainRuleViolationException>();
        new LabelDesignerBarcodeCheckValidator().Validate(new LabelDesignerBarcodeCheckCommand(Design(60, 40, 60, 40, true), 203, "QR")).IsValid.Should().BeFalse();
        new LabelDesignerPreviewValidator().Validate(new LabelDesignerPreviewCommand(Design(60, 40, 60, 40, true), 203)).IsValid.Should().BeTrue("EAN13 es el predeterminado");
    }

    // ── Código de ejemplo propio de Code 128 (LABELS-UX-02): verificación y PDF con el mismo valor ──────────

    private static LabelDesignerPreviewHandler PreviewHandler()
    {
        var context = new Mock<IOperationalContext>();
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.TenantId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.CompanyId).Returns(Guid.NewGuid());
        context.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
        return new(context.Object, Fonts, Encoder, Composer(), new QuestPdfLabelRenderer(), new LabelJobSlots());
    }

    /// <summary>Preview PDF real: true si se genera, false si el motor rechaza el código por espacio.</summary>
    private static bool PreviewRenders(string json, int dpi, string type, string? value)
    {
        try
        {
            var pdf = PreviewHandler().Handle(new(json, dpi, type, value), default).GetAwaiter().GetResult().Value!;
            System.Text.Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");
            return true;
        }
        catch (DomainRuleViolationException ex) when (ex.Message.Contains("necesita más espacio")) { return false; }
    }

    [Theory]
    [InlineData(20, 20, "1234")]
    [InlineData(30, 20, "123456")]
    [InlineData(30, 20, "12345678")]
    [InlineData(32, 25, "123456")]
    [InlineData(32, 25, "12345678")]
    public void Code128_numerico_cabe_en_etiquetas_pequenas_y_el_PDF_coincide(decimal width, decimal height, string value)
    {
        foreach (var dpi in new[] { 203, 300 })
        foreach (var showText in new[] { true, false })
        {
            var because = $"{width}×{height}, {value}, {dpi} DPI, texto {showText}";
            var check = Check(Design(width, height, width, height, showText), dpi, "Code128", value);
            check.SampleValue.Should().Be(value, "verificación y preview usan el mismo valor");
            var fit = check.Elements.Single();
            fit.Compatible.Should().BeTrue(because);
            PreviewRenders(Design(width, height, width, height, showText), dpi, "Code128", value).Should().BeTrue(because);

            // Añadir en pequeño: la caja mínima informada cabe, compone y el ajuste no sale de la etiqueta.
            var minimum = showText ? check.MinimumWithText : check.MinimumWithoutText;
            var placed = Design(width, height, minimum.WidthMm, minimum.HeightMm, showText);
            Check(placed, dpi, "Code128", value).Elements.Single().Compatible.Should().BeTrue(because);
            PreviewRenders(placed, dpi, "Code128", value).Should().BeTrue(because);
            PreviewRenders(Design(width, height, minimum.WidthMm - 0.01m, minimum.HeightMm, showText), dpi, "Code128", value).Should().BeFalse(because);
        }
    }

    [Fact]
    public void Ejemplo_alfanumerico_que_excede_el_espacio_es_incompatible_igual_que_el_PDF()
    {
        foreach (var dpi in new[] { 203, 300 })
        {
            var json = Design(30, 20, 30, 20, true);
            var fit = Check(json, dpi, "Code128", "SKU-MUESTRA-2026").Elements.Single();
            fit.Compatible.Should().BeFalse();
            fit.AdjustmentBlocker.Should().Be("LabelTooSmall");
            PreviewRenders(json, dpi, "Code128", "SKU-MUESTRA-2026").Should().BeFalse();
            // El mismo diseño con un código numérico corto es compatible: la incompatibilidad era del ejemplo.
            Check(json, dpi, "Code128", "1234").Elements.Single().Compatible.Should().BeTrue();
        }
    }

    [Fact]
    public void Ajuste_en_etiqueta_pequena_con_ejemplo_compatible_no_invade_otros_elementos()
    {
        var name = $$""",{"id":"44444444-4444-4444-8444-444444444444","type":"Text","xMm":0,"yMm":0,"widthMm":20,"heightMm":4,"text":"Arroz","fontFamily":"{{Fonts.Families.First()}}","fontSizePt":6,"alignment":"Left","bold":false,"overflow":"Truncate"}""";
        var json = Design(20, 20, 15, 6, true, x: 0, y: 5, extra: name);
        var fit = Check(json, 203, "Code128", "1234").Elements.Single();
        fit.Compatible.Should().BeFalse();
        var box = fit.Adjustment!;
        box.YMm.Should().BeGreaterThanOrEqualTo(4, "no invade el texto superior");
        PreviewRenders(Design(20, 20, box.WidthMm, box.HeightMm, true, box.XMm, box.YMm, name), 203, "Code128", "1234").Should().BeTrue();
    }

    [Theory]
    [InlineData("Code128", "Añejo")]
    [InlineData("EAN13", "5901234123457")]
    public void Codigo_de_ejemplo_invalido_se_rechaza_con_el_codificador_oficial(string type, string value)
    {
        var json = Design(60, 40, 60, 40, true);
        FluentActions.Invoking(() => Check(json, 203, type, value)).Should().Throw<DomainRuleViolationException>()
            .WithMessage(type == "Code128" ? "Código de ejemplo no válido: *Code 128*" : "*solo puede editarse para Code 128*");
        FluentActions.Invoking(() => PreviewHandler().Handle(new(json, 203, type, value), default).GetAwaiter().GetResult())
            .Should().Throw<DomainRuleViolationException>();
        new LabelDesignerBarcodeCheckValidator().Validate(new LabelDesignerBarcodeCheckCommand(json, 203, "Code128", "")).IsValid.Should().BeFalse();
        new LabelDesignerPreviewValidator().Validate(new LabelDesignerPreviewCommand(json, 203, "Code128", new string('1', 101))).IsValid.Should().BeFalse();
    }
}
