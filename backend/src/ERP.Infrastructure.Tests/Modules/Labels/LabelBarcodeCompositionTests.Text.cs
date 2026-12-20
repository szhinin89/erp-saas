using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using FluentAssertions;
namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>
/// LABELS-UX-02: compatibilidad tipográfica del diseñador. La verificación usa LabelTextLayout y las métricas del
/// servidor (SkiaLabelTextMeasurer) con los datos de muestra; debe coincidir con el preview PDF real.
/// </summary>
public sealed partial class LabelBarcodeCompositionTests
{
    /// <summary>Arial cuando el servidor la publica (caso del propietario); si no, la predeterminada del runtime.</summary>
    private static string TextFont => Fonts.Families.Contains("Arial") ? "Arial" : Measurer.DefaultFamily;

    private static string TextDoc(decimal width, decimal height, params (string Source, decimal X, decimal Y, decimal W, decimal H, decimal Pt, string Overflow)[] texts) =>
        $$"""{"schemaVersion":1,"widthMm":{{Mm(width)}},"heightMm":{{Mm(height)}},"elements":[{{string.Join(',', texts.Select((t, i) =>
            $$"""{"id":"{{new Guid(i + 1, 7, 7, [0x80, 0, 0, 0, 0, 0, 0, 0])}}","type":"Text","xMm":{{Mm(t.X)}},"yMm":{{Mm(t.Y)}},"widthMm":{{Mm(t.W)}},"heightMm":{{Mm(t.H)}},{{t.Source}},"fontFamily":"{{TextFont}}","fontSizePt":{{Mm(t.Pt)}},"alignment":"Left","bold":false,"overflow":"{{t.Overflow}}"}"""))}}]}""";

    private const string Name = "\"field\":\"product.name\"";
    private const string Price = "\"field\":\"price.final\"";

    /// <summary>Resultado del preview PDF real: Fits, Truncated (aviso TruncatedText) u Overflow (rechazo).</summary>
    private static string PreviewTextOutcome(string json)
    {
        try
        {
            var result = PreviewHandler().Handle(new(json, 203), default).GetAwaiter().GetResult().Value!;
            return result.Notices.Any(n => n.Code == LabelNoticeCode.TruncatedText) ? "Truncated" : "Fits";
        }
        catch (DomainRuleViolationException ex) when (ex.Message.Contains("no cabe") || ex.Message.Contains("no admite ni un carácter"))
        {
            ex.Message.Should().StartWith("Texto 1:", "el diseñador nombra el elemento, nunca la fila");
            return "Overflow";
        }
    }

    private static LabelDesignerTextDto TextCheck(string json) => Check(json, 203, "EAN13").Texts.Single();

    [Theory]
    [InlineData("Truncate")]
    [InlineData("Wrap")]
    [InlineData("Reject")]
    public void Caso_real_32x25_nombre_28x3_a_8_pt_no_cabe_y_el_PDF_lo_rechaza(string overflow)
    {
        var json = TextDoc(32, 25, (Name, 2, 1, 28, 3, 8, overflow));
        var fit = TextCheck(json);
        fit.Status.Should().Be("Overflow", "una línea de 8 pt mide más de 3 mm de alto");
        fit.LineHeightMm.Should().BeGreaterThan(3);
        fit.Available.Should().Be(new LabelSizeDto(28, 3));
        PreviewTextOutcome(json).Should().Be("Overflow");

        // Corrección indicada: alto de una línea a 8 pt, o letra menor; el motor lo acepta.
        PreviewTextOutcome(TextDoc(32, 25, (Name, 2, 1, 28, fit.LineHeightMm, 8, overflow))).Should().NotBe("Overflow");
        var smaller = TextDoc(32, 25, (Name, 2, 1, 28, 3, 6, overflow));
        TextCheck(smaller).Status.Should().Be(PreviewTextOutcome(smaller));
    }

    public static TheoryData<string, decimal, decimal, decimal, string> TextCases => new()
    {
        { Name, 50, 6, 8, "Reject" },     // compatible
        { Name, 10, 6, 8, "Reject" },     // desborda a lo ancho
        { Name, 10, 6, 8, "Truncate" },   // truncamiento permitido
        { Name, 1, 6, 8, "Truncate" },    // ni un carácter cabe
        { Name, 15, 20, 8, "Wrap" },      // salto de línea compatible
        { Name, 15, 4, 8, "Wrap" },       // salto de línea sin alto suficiente
        { Price, 20, 6, 10, "Reject" },   // precio compatible
        { Price, 6, 6, 10, "Reject" },    // precio incompatible: nunca se trunca
    };

    [Theory]
    [MemberData(nameof(TextCases))]
    public void La_compatibilidad_del_texto_coincide_con_el_PDF_y_su_medida_requerida_es_exacta(string source, decimal width, decimal height, decimal pt, string overflow)
    {
        var json = TextDoc(60, 40, (source, 0, 0, width, height, pt, overflow));
        var fit = TextCheck(json);
        fit.Status.Should().Be(PreviewTextOutcome(json));
        fit.Overflow.Should().Be(overflow);
        if (fit.Status != "Overflow")
            return;
        // La medida requerida informada compone el texto completo, sin cambiar letra ni política.
        var w = Math.Min(60, fit.Required.WidthMm);
        var h = Math.Min(40, fit.Required.HeightMm);
        if (fit.Required.WidthMm <= 60 && fit.Required.HeightMm <= 40)
            PreviewTextOutcome(TextDoc(60, 40, (source, 0, 0, w, h, pt, overflow))).Should().Be("Fits");
    }

    [Fact]
    public void Salto_de_linea_informa_las_lineas_y_el_alto_de_todas()
    {
        var fit = TextCheck(TextDoc(60, 40, (Name, 0, 0, 15, 4, 8, "Wrap")));
        fit.Status.Should().Be("Overflow");
        fit.Lines.Should().BeGreaterThan(1);
        fit.Required.WidthMm.Should().Be(15, "en Wrap el ancho no cambia");
        fit.Required.HeightMm.Should().BeGreaterThanOrEqualTo(fit.Lines * fit.LineHeightMm - 0.01m * fit.Lines);
    }

    [Fact]
    public void El_precio_no_admite_truncar_ni_en_la_verificacion()
    {
        FluentActions.Invoking(() => TextCheck(TextDoc(60, 40, (Price, 0, 0, 6, 6, 10, "Truncate"))))
            .Should().Throw<DomainRuleViolationException>().WithMessage("*precio*");
    }

    [Fact]
    public void Texto_fijo_y_varios_textos_en_una_sola_verificacion()
    {
        var json = TextDoc(60, 40, ("\"text\":\"Oferta\"", 0, 0, 30, 6, 8, "Reject"), (Name, 0, 10, 10, 6, 8, "Truncate"));
        var texts = Check(json, 203, "EAN13").Texts;
        texts.Select(t => t.Status).Should().Equal("Fits", "Truncated");
        texts.Select(t => t.ElementId).Should().OnlyHaveUniqueItems();
    }
}
