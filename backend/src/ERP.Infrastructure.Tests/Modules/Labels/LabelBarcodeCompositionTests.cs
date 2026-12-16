using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Infrastructure.Labels;
using FluentAssertions;
using SkiaSharp;
using ZXing;
using ZXing.Common;
namespace ERP.Infrastructure.Tests.Modules.Labels;

/// <summary>Adaptadores reales de Labels: geometría del símbolo y decodificación del modelo gráfico rasterizado.</summary>
public sealed partial class LabelBarcodeCompositionTests
{
    private static readonly ZXingLabelBarcodeEncoder Encoder = new();
    private static readonly SkiaLabelTextMeasurer Measurer = new();
    private const string InternalGuid = "0f8fad5b-d9cb-469f-a165-70867728950e";

    private static LabelBarcodeSymbol Encode(string value, string type, decimal width = 200, decimal height = 40, int dpi = 203) =>
        Encoder.Encode(new(new(value, type), width, height, dpi));

    [Theory]
    [InlineData("0012345678905", "EAN13", 203, BarcodeFormat.EAN_13)]
    [InlineData("0012345678905", "EAN13", 300, BarcodeFormat.EAN_13)]
    [InlineData("7861234567898", "EAN13", 203, BarcodeFormat.EAN_13)]
    [InlineData("00123457", "EAN8", 203, BarcodeFormat.EAN_8)]
    [InlineData("00123457", "EAN8", 300, BarcodeFormat.EAN_8)]
    [InlineData("000123", "Code128", 203, BarcodeFormat.CODE_128)]
    [InlineData("ABC-123 xyz~", "Code128", 300, BarcodeFormat.CODE_128)]
    [InlineData(InternalGuid, "Internal", 203, BarcodeFormat.CODE_128)]
    [InlineData(InternalGuid, "Internal", 300, BarcodeFormat.CODE_128)]
    public void La_etiqueta_compuesta_se_decodifica_con_el_contenido_exacto(string value, string type, int dpi, BarcodeFormat format)
    {
        var json = """
            {"schemaVersion":1,"widthMm":140,"heightMm":40,"elements":[
            {"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":0,"yMm":0,"widthMm":140,"heightMm":40,"strokeMm":0.5},
            {"id":"22222222-2222-2222-2222-222222222222","type":"Barcode","xMm":3.33,"yMm":5.55,"widthMm":130,"heightMm":32,"field":"barcode.value","showText":true}]}
            """;
        var composition = new LabelComposer(new LabelFontCatalog(), Measurer, Encoder).Compose(new(json,
            new("Rollo", true, 140, 40, 0, 0, 0, 0, 1, 1, 0, 0), new("PDF", dpi),
            [new(Guid.NewGuid(), 1, new(Barcode: new(value, type)))]));

        var result = Decode(composition, dpi);
        result.Should().NotBeNull();
        result!.Text.Should().Be(value);
        result.BarcodeFormat.Should().Be(format);
        var barcode = composition.Pages[0].Labels[0].Drawing.Graphics.OfType<LabelBarcodeGraphic>().Single();
        barcode.Text!.Lines.Should().ContainSingle().Which.Text.Should().Be(value);
    }

    [Theory]
    [InlineData("0012345678905", "EAN13", 11, 95, 7)]
    [InlineData("00123457", "EAN8", 7, 67, 7)]
    [InlineData("000123", "Code128", 10, 68, 10)]
    public void Reserva_zonas_de_silencio_y_usa_modulos_enteros(string value, string type, int left, int bars, int right)
    {
        foreach (var dpi in new[] { 203, 300 })
        {
            var symbol = Encode(value, type, dpi: dpi);
            (symbol.LeftQuietModules, symbol.RightQuietModules, symbol.TotalModules).Should().Be((left, right, left + bars + right));
            symbol.Bars[0].StartModule.Should().Be(left);
            (symbol.Bars[^1].StartModule + symbol.Bars[^1].WidthModules).Should().Be(left + bars);
            symbol.WidthMm.Should().Be(symbol.TotalModules * symbol.ModuleDots * 25.4m / dpi);
            symbol.ToMm(1).Should().BeInRange(type == "Code128" ? 0.19m : 0.264m, 0.66m);
        }
    }

    /// <summary>Medidas mínimas esperadas, en mm redondeadas hacia arriba al centésimo.</summary>
    [Theory]
    [InlineData("0012345678905", "EAN13", 203, 3, 42.42, 26.00)]
    [InlineData("0012345678905", "EAN13", 300, 4, 38.27, 23.46)]
    [InlineData("00123457", "EAN8", 203, 3, 30.41, 20.74)]
    [InlineData("00123457", "EAN8", 300, 4, 27.44, 18.71)]
    public void EAN_respeta_ancho_y_altura_minimos_segun_el_modulo(string value, string type, int dpi, int dots, double w, double h)
    {
        var (width, height) = ((decimal)w, (decimal)h);
        Encode(value, type, width, height, dpi).ModuleDots.Should().Be(dots);
        Rejects(() => Encode(value, type, width - 0.01m, height, dpi), "*no cabe*");
        Rejects(() => Encode(value, type, width, height - 0.01m, dpi), "*no cabe*");
    }

    [Theory]
    [InlineData(200, 100, 5)] // tope de 0,66 mm
    [InlineData(200, 34.66, 4)] // el ancho admite 5 puntos, la altura solo 4
    [InlineData(56.56, 100, 4)] // la altura admite 5 puntos, el ancho solo 4
    [InlineData(56.55, 100, 3)]
    public void EAN_elige_el_mayor_modulo_que_cumple_ancho_y_altura(double width, double height, int dots) =>
        Encode("0012345678905", "EAN13", (decimal)width, (decimal)height).ModuleDots.Should().Be(dots);

    [Fact]
    public void Code128_conserva_su_altura_minima_propia()
    {
        Encode("000123", "Code128", height: 5m).ModuleDots.Should().BePositive();
        Rejects(() => Encode("000123", "Code128", height: 4.99m), "*no cabe*");
        Rejects(() => Encode(InternalGuid, "Internal", height: 5m), "*no cabe*");
    }

    [Fact]
    public void Interno_largo_que_no_cabe_se_rechaza_sin_acortarlo() =>
        Rejects(() => Encode(InternalGuid, "Internal", width: 50), "*no cabe*");

    [Theory]
    [InlineData("0012345678906", "EAN13")] // dígito verificador incorrecto
    [InlineData("001234567890", "EAN13")] // ZXing lo completaría
    [InlineData("00012345678905", "EAN13")]
    [InlineData(" 012345678905", "EAN13")]
    [InlineData("٠٠١٢٣٤٥٦٧٨٩٠٥", "EAN13")]
    [InlineData("00123456", "EAN8")]
    [InlineData("0012345", "EAN8")]
    [InlineData("0012345678905", "EAN8")]
    [InlineData("NIÑO", "Code128")]
    [InlineData("niño", "Code128")] // ZXing codificaría «ñ» como FNC
    [InlineData("A\tB", "Internal")]
    [InlineData("", "Code128")]
    [InlineData("0012345678905", "QR")]
    [InlineData("0012345678905", "Other")]
    [InlineData("0012345678905", "ean13")]
    public void Contenido_o_tipo_incompatible_se_rechaza(string value, string type) => Rejects(() => Encode(value, type), "*");

    [Fact]
    public void Admite_la_longitud_maxima_del_catalogo_de_Items()
    {
        var value = string.Concat(Enumerable.Repeat("0123456789", 10));
        Encode(value, "Internal").Value.Should().Be(value);
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(8, true)]
    [InlineData(7.25, false)]
    [InlineData(7.25, true)]
    public void La_medicion_de_texto_es_fisica_y_proporcional(double size, bool bold)
    {
        var small = new LabelTextStyle(Measurer.DefaultFamily, (decimal)size, bold);
        var large = small with { SizePt = 2 * small.SizePt };
        foreach (var text in new[] { "Etiqueta", "Etiqueta áéñ", "$ 123.45", "WiWi ilil" })
            Measurer.WidthMm(text, large).Should().BeApproximately(2 * Measurer.WidthMm(text, small), 0.01m);
        Measurer.WidthMm("", small).Should().Be(0);
        var metrics = Measurer.Metrics(small);
        metrics.AscentMm.Should().BePositive().And.BeLessThan(metrics.LineHeightMm);
        metrics.LineHeightMm.Should().BeInRange(2.5m, 5m);
        Measurer.Metrics(large).AscentMm.Should().BeApproximately(2 * metrics.AscentMm, 0.01m);
        Measurer.Metrics(large).LineHeightMm.Should().BeApproximately(2 * metrics.LineHeightMm, 0.01m);
        new LabelFontCatalog().Families.Should().Contain(Measurer.DefaultFamily);
    }

    private static void Rejects(Action act, string message) =>
        act.Should().Throw<DomainRuleViolationException>().WithMessage(message);

    /// <summary>Rasteriza el modelo a la resolución del perfil, sin reescalar, y lo decodifica.</summary>
    private static Result? Decode(LabelComposition composition, int dpi)
    {
        float Px(decimal mm) => (float)(mm * dpi / 25.4m);
        using var bitmap = new SKBitmap(new SKImageInfo((int)Math.Ceiling(Px(composition.PageWidthMm)),
            (int)Math.Ceiling(Px(composition.PageHeightMm)), SKColorType.Bgra8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var fill = new SKPaint { Color = SKColors.Black, IsAntialias = false };
        foreach (var label in composition.Pages[0].Labels)
        foreach (var graphic in label.Drawing.Graphics)
        {
            void Fill(decimal x, decimal y, decimal w, decimal h) => canvas.DrawRect(
                SKRect.Create(Px(label.XMm + x), Px(label.YMm + y), Px(w), Px(h)), fill);
            var box = graphic.Box;
            if (graphic is LabelRectangleGraphic r)
            {
                Fill(box.XMm, box.YMm, box.WidthMm, r.StrokeMm);
                Fill(box.XMm, box.YMm + box.HeightMm - r.StrokeMm, box.WidthMm, r.StrokeMm);
                Fill(box.XMm, box.YMm, r.StrokeMm, box.HeightMm);
                Fill(box.XMm + box.WidthMm - r.StrokeMm, box.YMm, r.StrokeMm, box.HeightMm);
            }
            else if (graphic is LabelBarcodeGraphic { Symbol: var s, Text: var text })
            {
                foreach (var bar in s.Bars)
                    Fill(box.XMm + s.ToMm(bar.StartModule), box.YMm, s.ToMm(bar.WidthModules), box.HeightMm);
                using var typeface = SKTypeface.FromFamilyName(text!.Style.FontFamily);
                using var font = new SKFont(typeface, Px(text.Style.SizePt * 25.4m / 72m));
                foreach (var line in text.Lines)
                    canvas.DrawText(line.Text, Px(line.XMm), Px(line.BaselineYMm), font, fill);
            }
        }
        canvas.Flush();
        var source = new RGBLuminanceSource(bitmap.Bytes, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.BGRA32);
        return new BarcodeReaderGeneric { Options = new DecodingOptions { TryHarder = true,
            PossibleFormats = [BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.CODE_128] } }.Decode(source);
    }
}
