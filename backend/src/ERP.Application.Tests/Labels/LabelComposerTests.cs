using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;
using FluentAssertions;
namespace ERP.Application.Tests.Labels;

public sealed class LabelComposerTests
{
    private static readonly LabelPrintProfile Profile = new("PDF", 203);
    private static readonly PaperDefinition Roll = new("Rollo", true, 54, 34, 2, 1, 2, 3, 1, 1, 0, 0);
    private static readonly PaperDefinition Sheet = new("A4", false, 210, 297, 5, 7, 5, 7, 3, 4, 2.5m, 3.25m);
    private static readonly LabelProductData Full = new("Café molido", "SKU-1", "Marca", "Caja", 12.50m,
        new(3.5m, "$"), new("0012345678905", "EAN13"));

    /// <summary>Métrica determinista: 1 mm por carácter y 4 mm por línea.</summary>
    private sealed class FixedMeasurer : ILabelTextMeasurer
    {
        public string DefaultFamily => "TestFont";
        public int Calls { get; private set; }
        public Action? OnMeasure { get; init; }
        public LabelFontMetrics Metrics(LabelTextStyle style) => new(3, 4);
        public decimal WidthMm(string text, LabelTextStyle style) { Calls++; OnMeasure?.Invoke(); return text.Length; }
    }
    private sealed class FakeEncoder : ILabelBarcodeEncoder
    {
        public List<LabelBarcodeRequest> Requests { get; } = [];
        public LabelBarcodeSymbol Encode(LabelBarcodeRequest request)
        {
            Requests.Add(request);
            return new(request.Data.Value, request.Dpi, 2, 113, 11, 7, [new(11, 1)]);
        }
        public void Validate(LabelBarcodeData data) { }
        public LabelBarcodeMinimum Minimum(LabelBarcodeData data, int dpi) => new(1, 1);
    }
    private sealed class Fonts : ILabelFontCatalog { public IReadOnlyCollection<string> Families => ["TestFont"]; }

    private static int nextId;
    private static string Element(string type, string extra, string box = "\"xMm\":1,\"yMm\":1,\"widthMm\":40,\"heightMm\":12") =>
        $$"""{"id":"{{new Guid(++nextId, 0, 0, new byte[8])}}","type":"{{type}}",{{box}}{{extra}}}""";
    private static string Text(string source, string overflow = "Reject", string alignment = "Left",
        string box = "\"xMm\":1,\"yMm\":1,\"widthMm\":40,\"heightMm\":12") =>
        Element("Text", $",{source},\"fontFamily\":\"TestFont\",\"fontSizePt\":8,\"alignment\":\"{alignment}\",\"bold\":false,\"overflow\":\"{overflow}\"", box);
    private static string Field(string name, string overflow = "Reject") => Text($"\"field\":\"{name}\"", overflow);
    private static string Barcode(bool text = false) => Element("Barcode", $",\"field\":\"barcode.value\",\"showText\":{(text ? "true" : "false")}");
    private static string Json(params string[] elements) =>
        $$"""{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{{string.Join(',', elements)}}]}""";

    private static LabelRow Row(int copies = 1, LabelProductData? data = null) => new(Guid.NewGuid(), copies, data ?? Full);
    private static LabelComposition Compose(string json, IReadOnlyList<LabelRow> rows, PaperDefinition? paper = null,
        LabelLogo? logo = null, ILabelTextMeasurer? measurer = null, ILabelBarcodeEncoder? encoder = null, CancellationToken ct = default) =>
        new LabelComposer(new Fonts(), measurer ?? new FixedMeasurer(), encoder ?? new FakeEncoder())
            .Compose(new(json, paper ?? Roll, Profile, rows, logo), ct);
    private static T Only<T>(LabelComposition c) where T : LabelGraphic =>
        c.Pages[0].Labels[0].Drawing.Graphics.Should().ContainSingle().Which.Should().BeOfType<T>().Subject;

    [Fact]
    public void Hoja_llena_filas_conserva_orden_y_deja_parcial_la_ultima_pagina()
    {
        LabelRow[] rows = [Row(5), Row(1), Row(8)];
        var result = Compose(Json(Field("product.name")), rows, Sheet);

        result.LabelCount.Should().Be(14);
        (result.PageWidthMm, result.PageHeightMm).Should().Be((210m, 297m));
        result.Pages.Select(p => p.Labels.Count).Should().Equal(12, 2);
        result.Pages.SelectMany(p => p.Labels).Select(l => l.Drawing.SelectionId).Should()
            .Equal(rows.SelectMany(r => Enumerable.Repeat(r.SelectionId, r.Copies)));
        var first = result.Pages[0].Labels;
        (first[0].XMm, first[0].YMm).Should().Be((5m, 7m));
        (first[1].XMm, first[1].YMm).Should().Be((57.5m, 7m));
        (first[2].XMm, first[2].YMm).Should().Be((110m, 7m));
        (first[3].XMm, first[3].YMm).Should().Be((5m, 40.25m));
        (first[11].XMm, first[11].YMm).Should().Be((110m, 106.75m));
        (result.Pages[1].Labels[1].XMm, result.Pages[1].Labels[1].YMm).Should().Be((57.5m, 7m));
        first.Should().OnlyContain(l => l.Drawing.WidthMm == 50 && l.Drawing.HeightMm == 30, "sin escalado");
        first[0].Drawing.Should().BeSameAs(first[4].Drawing, "las copias no multiplican el dibujo");
    }

    [Fact]
    public void Rollo_emite_una_etiqueta_por_pagina_con_el_tamano_declarado()
    {
        var result = Compose(Json(Field("product.name")), [Row(3)]);
        result.Pages.Should().HaveCount(3).And.OnlyContain(p => p.Labels.Count == 1);
        (result.PageWidthMm, result.PageHeightMm).Should().Be((54m, 34m));
        (result.Pages[2].Labels[0].XMm, result.Pages[2].Labels[0].YMm).Should().Be((2m, 1m));
    }

    [Fact]
    public void Etiqueta_que_no_cabe_en_el_papel_se_rechaza_sin_escalar()
    {
        var act = () => Compose(Json(Field("product.name")), [Row()], Roll with { WidthMm = 53.99m });
        act.Should().Throw<DomainRuleViolationException>().WithMessage("*no cabe en el formato*");
    }

    [Fact]
    public void Admite_exactamente_los_limites_aprobados()
    {
        var rows = Enumerable.Range(0, 200).Select(_ => Row(5)).ToArray();
        Compose(Json(Field("product.name")), rows).Pages.Should().HaveCount(1000);
    }

    [Fact]
    public void Los_limites_se_rechazan_antes_de_componer()
    {
        var measurer = new FixedMeasurer();
        var json = Json(Field("product.name"));
        LabelRow[][] invalid =
        [
            [], [Row(0)], [Row(5), Row(-1)], [Row(1000), Row(1)], [Row(int.MaxValue), Row(int.MaxValue)],
            [.. Enumerable.Range(0, 201).Select(_ => Row())],
        ];
        foreach (var rows in invalid)
            FluentActions.Invoking(() => Compose(json, rows, measurer: measurer)).Should().Throw<DomainRuleViolationException>();
        var elements = Json([.. Enumerable.Range(0, 51).Select(_ => Field("product.name"))]);
        FluentActions.Invoking(() => Compose(elements, [Row()], measurer: measurer)).Should().Throw<DomainRuleViolationException>();
        measurer.Calls.Should().Be(0);
    }

    [Fact]
    public void Propaga_la_cancelacion_previa_y_durante_la_composicion()
    {
        using var before = new CancellationTokenSource();
        before.Cancel();
        FluentActions.Invoking(() => Compose(Json(Field("product.name")), [Row()], ct: before.Token))
            .Should().Throw<OperationCanceledException>();

        using var during = new CancellationTokenSource();
        var measurer = new FixedMeasurer { OnMeasure = during.Cancel };
        FluentActions.Invoking(() => Compose(Json(Field("product.name")), [Row(), Row(), Row()], measurer: measurer, ct: during.Token))
            .Should().Throw<OperationCanceledException>();
        measurer.Calls.Should().BeLessThan(4, "se detiene en la primera fila");
    }

    [Theory]
    [InlineData("product.name", "Café molido")]
    [InlineData("product.sku", "SKU-1")]
    [InlineData("product.brand", "Marca")]
    [InlineData("presentation.name", "Caja")]
    [InlineData("presentation.baseQuantity", "12.5")]
    [InlineData("price.final", "$3.50")]
    public void Resuelve_cada_campo_autorizado(string field, string expected) =>
        Only<LabelTextGraphic>(Compose(Json(Field(field)), [Row()])).Lines.Should().ContainSingle().Which.Text.Should().Be(expected);

    [Fact]
    public void Precio_cero_es_valido_y_un_importe_fuera_de_escala_se_rechaza()
    {
        var json = Json(Field("price.final"));
        Only<LabelTextGraphic>(Compose(json, [Row(data: Full with { FinalPrice = new(0, "$") })])).Lines[0].Text.Should().Be("$0.00");
        foreach (var amount in new[] { 1.005m, -1m })
            FluentActions.Invoking(() => Compose(json, [Row(data: Full with { FinalPrice = new(amount, "$") })]))
                .Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Precio_o_barcode_requerido_ausente_impide_el_trabajo_e_identifica_la_fila()
    {
        FluentActions.Invoking(() => Compose(Json(Field("price.final")), [Row(), Row(data: Full with { FinalPrice = null })]))
            .Should().Throw<DomainRuleViolationException>().WithMessage("Fila 2:*precio*");
        foreach (var missing in new LabelBarcodeData?[] { null, new(" ", "Code128") })
            FluentActions.Invoking(() => Compose(Json(Barcode()), [Row(data: Full with { Barcode = missing })]))
                .Should().Throw<DomainRuleViolationException>().WithMessage("Fila 1:*código de barras*");
    }

    [Fact]
    public void Precio_y_barcode_ausentes_no_afectan_a_una_plantilla_que_no_los_usa() =>
        Compose(Json(Field("product.name")), [Row(data: new(ProductName: "A"))]).Notices.Should().BeEmpty();

    [Fact]
    public void Campo_descriptivo_vacio_avisa_una_vez_por_fila_y_no_dibuja()
    {
        var row = Row(3, Full with { Brand = " " });
        var result = Compose(Json(Field("product.brand")), [Row(), row]);
        result.Notices.Should().ContainSingle().Which.Should().Match<LabelNotice>(n =>
            n.Code == LabelNoticeCode.EmptyField && n.SelectionId == row.SelectionId);
        result.Pages[1].Labels[0].Drawing.Graphics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Left", 1)] [InlineData("Center", 19)] [InlineData("Right", 37)]
    public void Alinea_horizontalmente_y_situa_la_linea_base(string alignment, int x)
    {
        var line = Only<LabelTextGraphic>(Compose(Json(Text("\"text\":\"ABCD\"", alignment: alignment)), [Row()])).Lines[0];
        (line.XMm, line.BaselineYMm).Should().Be((x, 4m));
    }

    [Fact]
    public void Wrap_divide_sin_perder_contenido_y_rechaza_si_excede_la_altura()
    {
        LabelComposition Wrap(string height) => Compose(Json(Text("\"text\":\"uno dos tres abcdefghijkl\"", "Wrap",
            box: $"\"xMm\":1,\"yMm\":1,\"widthMm\":10,\"heightMm\":{height}")), [Row()]);
        Only<LabelTextGraphic>(Wrap("16")).Lines.Select(l => l.Text).Should().Equal("uno dos", "tres", "abcdefghij", "kl");
        FluentActions.Invoking(() => Wrap("15.99")).Should().Throw<DomainRuleViolationException>().WithMessage("*no cabe*");
    }

    [Fact]
    public void Truncate_marca_el_corte_con_aviso_y_no_avisa_si_cabe()
    {
        const string box = "\"xMm\":1,\"yMm\":1,\"widthMm\":10,\"heightMm\":4";
        LabelComposition Truncate(string text) => Compose(Json(Text($"\"text\":\"{text}\"", "Truncate", box: box)), [Row(), Row()]);
        var result = Truncate("producto largo");
        Only<LabelTextGraphic>(result).Lines.Should().ContainSingle().Which.Text.Should().Be("producto…");
        result.Notices.Should().ContainSingle("el texto fijo se compone una sola vez")
            .Which.Should().Match<LabelNotice>(n => n.Code == LabelNoticeCode.TruncatedText && n.SelectionId == null);
        Truncate("diez letra").Notices.Should().BeEmpty();
        Only<LabelTextGraphic>(Truncate("12345678😀😀")).Lines[0].Text.Should().Be("12345678…", "no separa pares sustitutos");
    }

    [Fact]
    public void Reject_no_recorta_el_precio()
    {
        var data = Full with { FinalPrice = new(1234567890123456789012345678.00m, "$") };
        var json = Json(Text("\"field\":\"price.final\"", box: "\"xMm\":1,\"yMm\":1,\"widthMm\":10,\"heightMm\":12"));
        FluentActions.Invoking(() => Compose(json, [Row(data: data)])).Should().Throw<DomainRuleViolationException>()
            .WithMessage("Fila 1:*no cabe*");
    }

    [Fact]
    public void Lineas_y_rectangulos_conservan_geometria_y_orden_de_pintura()
    {
        const string box = "\"xMm\":2,\"yMm\":3,\"widthMm\":20,\"heightMm\":5";
        var graphics = Compose(Json(
            Element("Rectangle", ",\"strokeMm\":0.5", box),
            Element("Line", ",\"strokeMm\":1,\"orientation\":\"Horizontal\"", box),
            Element("Line", ",\"strokeMm\":1,\"orientation\":\"Vertical\"", box)), [Row()]).Pages[0].Labels[0].Drawing.Graphics;
        graphics[0].Should().BeOfType<LabelRectangleGraphic>().Which.Should().Match<LabelRectangleGraphic>(r =>
            r.Box == new LabelBox(2, 3, 20, 5) && r.StrokeMm == 0.5m);
        graphics[1].Box.Should().Be(new LabelBox(2, 5, 20, 1));
        graphics[2].Box.Should().Be(new LabelBox(11.5m, 3, 1, 5));
    }

    [Fact]
    public void Logo_se_ajusta_en_proporcion_y_centrado_o_avisa_una_vez_si_falta()
    {
        var json = Json(Element("Logo", "", "\"xMm\":10,\"yMm\":5,\"widthMm\":20,\"heightMm\":10"));
        Only<LabelImageGraphic>(Compose(json, [Row()], logo: new(new byte[] { 1 }, 400, 100))).Box.Should().Be(new LabelBox(10, 7.5m, 20, 5));
        Only<LabelImageGraphic>(Compose(json, [Row()], logo: new(new byte[] { 1 }, 100, 200))).Box.Should().Be(new LabelBox(17.5m, 5, 5, 10));
        var without = Compose(json, [Row(), Row()]);
        without.Notices.Should().ContainSingle().Which.Code.Should().Be(LabelNoticeCode.MissingLogo);
        without.Pages[0].Labels[0].Drawing.Graphics.Should().BeEmpty();
    }

    [Fact]
    public void Barcode_reserva_el_texto_legible_centra_el_simbolo_y_se_codifica_una_vez_por_fila()
    {
        var encoder = new FakeEncoder();
        var result = Compose(Json(Barcode(text: true)), [Row(4)], encoder: encoder);
        encoder.Requests.Should().ContainSingle().Which.Should().Be(
            new LabelBarcodeRequest(new("0012345678905", "EAN13"), 40, 8, 203));
        var graphic = result.Pages[0].Labels[0].Drawing.Graphics.Should().ContainSingle().Which.Should().BeOfType<LabelBarcodeGraphic>().Subject;
        graphic.Box.XMm.Should().Be(1 + (40 - graphic.Symbol.WidthMm) / 2);
        graphic.Box.HeightMm.Should().Be(8);
        graphic.Text!.Lines.Should().ContainSingle().Which.Should().Be(new LabelTextLine("0012345678905", 14.5m, 12));
        Only<LabelBarcodeGraphic>(Compose(Json(Barcode()), [Row()])).Text.Should().BeNull();
    }

    [Fact]
    public void Fuente_no_instalada_al_generar_se_rechaza()
    {
        var json = Json(Field("product.name")).Replace("TestFont", "Otra", StringComparison.Ordinal);
        FluentActions.Invoking(() => Compose(json, [Row()])).Should().Throw<DomainRuleViolationException>();
    }
}
