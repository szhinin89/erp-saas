using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Infrastructure.Labels;
using FluentAssertions;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace ERP.Infrastructure.Tests.Modules.Labels;

public sealed partial class LabelBarcodeCompositionTests
{
    private static byte[] Pdf(LabelComposition composition)
    {
        // Misma configuración de pruebas existente; no acredita licencia comercial.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        return new QuestPdfLabelRenderer().Render(composition);
    }

    [Theory]
    [InlineData(210, 297, false)]
    [InlineData(173.45, 129.12, false)]
    [InlineData(105, 55, true)]
    public void Pdf_conserva_dimensiones_copias_distribucion_y_pagina_parcial(double width, double height, bool roll)
    {
        var json = """
            {"schemaVersion":1,"widthMm":40,"heightMm":20,"elements":[
            {"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":0,"yMm":0,"widthMm":40,"heightMm":20,"strokeMm":1}]}
            """;
        var composition = new LabelComposer(new LabelFontCatalog(), Measurer, Encoder).Compose(new(json,
            new("Papel", roll, (decimal)width, (decimal)height, 5, 7, 3, 4, roll ? 1 : 2, roll ? 1 : 2, 3, 4),
            new("PDF", 203), [new(Guid.NewGuid(), 5, new())]));
        var bytes = Pdf(composition);
        var boxes = Regex.Matches(Encoding.Latin1.GetString(bytes), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
        boxes.Count.Should().Be(roll ? 5 : 2);
        foreach (Match box in boxes)
        {
            // Skia PDF de QuestPDF 2025.4.0 redondea MediaBox hacia arriba a 1/4 pt;
            // el contenido vectorial mantiene sus coordenadas originales, sin escala.
            double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture).Should().BeApproximately(width * 72 / 25.4, 0.25);
            double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture).Should().BeApproximately(height * 72 / 25.4, 0.25);
        }
        for (var page = 0; page < composition.Pages.Count; page++)
        {
            using var raster = LabelPdfRaster.Read(bytes, 203, page);
            foreach (var label in composition.Pages[page].Labels)
                IsBlack(raster, label.XMm + 0.4m, label.YMm + 0.4m, 203).Should().BeTrue();
            // La celda no usada de la última hoja permanece vacía.
            if (!roll && page == 1)
                IsBlack(raster, 48.4m, 7.4m, 203).Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("0012345678905", "EAN13", 203)]
    [InlineData("0012345678905", "EAN13", 300)]
    [InlineData("00123457", "EAN8", 203)]
    [InlineData("00123457", "EAN8", 300)]
    [InlineData("000123 ABC", "Code128", 203)]
    [InlineData("000123 ABC", "Code128", 300)]
    [InlineData(InternalGuid, "Internal", 203)]
    [InlineData(InternalGuid, "Internal", 300)]
    public void Decodifica_el_PDF_real_rasterizado_sin_reescalar(string value, string type, int dpi)
    {
        var json = """
            {"schemaVersion":1,"widthMm":140,"heightMm":40,"elements":[
            {"id":"22222222-2222-2222-2222-222222222222","type":"Barcode","xMm":3.33,"yMm":5.55,"widthMm":130,"heightMm":32,"field":"barcode.value","showText":true}]}
            """;
        var composition = new LabelComposer(new LabelFontCatalog(), Measurer, Encoder).Compose(new(json,
            new("Rollo", true, 140, 40, 0, 0, 0, 0, 1, 1, 0, 0), new("PDF", dpi),
            [new(Guid.NewGuid(), 1, new(Barcode: new(value, type)))]));
        var bytes = Pdf(composition);
        using var raster = LabelPdfRaster.Read(bytes, dpi);
        var result = new BarcodeReaderGeneric { Options = new DecodingOptions { TryHarder = true,
            PossibleFormats = [BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.CODE_128] } }
            .Decode(new RGBLuminanceSource(raster.Bytes, raster.Width, raster.Height, RGBLuminanceSource.BitmapFormat.BGRA32));
        result.Should().NotBeNull();
        result!.Text.Should().Be(value);
    }

    [Fact]
    public void Pdf_conserva_texto_precio_logo_figuras_y_orden_de_pintura()
    {
        using var logoBitmap = new SKBitmap(20, 10);
        logoBitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(logoBitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var style = new LabelTextStyle(Measurer.DefaultFamily, 12, true);
        LabelGraphic[] graphics = [
            new LabelTextGraphic(Guid.NewGuid(), new(5, 5, 80, 15), style,
                [new("Etiqueta áéñ", 5, 10), new("$ 123.45", 5, 16)]),
            new LabelImageGraphic(Guid.NewGuid(), new(60, 5, 20, 10), new(png.ToArray(), 20, 10)),
            new LabelLineGraphic(Guid.NewGuid(), new(5, 22, 30, 0.5m)),
            new LabelRectangleGraphic(Guid.NewGuid(), new(40, 22, 15, 10), 0.5m),
            // Pintado después: el rojo cubre el centro de esta caja negra.
            new LabelLineGraphic(Guid.NewGuid(), new(60, 22, 20, 10)),
            new LabelImageGraphic(Guid.NewGuid(), new(65, 24, 10, 5), new(png.ToArray(), 20, 10))];
        var drawing = new LabelDrawing(Guid.NewGuid(), 100, 40, graphics);
        var bytes = Pdf(new(100, 40, 1, [new([new(0, 0, drawing)])], []));
        using var raster = LabelPdfRaster.Read(bytes, 300);
        IsBlack(raster, 10, 22.2m, 300).Should().BeTrue();
        IsBlack(raster, 40.2m, 25, 300).Should().BeTrue();
        IsBlack(raster, 45, 25, 300).Should().BeFalse();
        Pixel(raster, 70, 26, 300).Red.Should().BeGreaterThan(200);
        Pixel(raster, 70, 10, 300).Red.Should().BeGreaterThan(200);
        var logoPixel = Pixel(raster, 70, 10, 300);
        ((int)logoPixel.Red - logoPixel.Green).Should().BeGreaterThan(150);
        ((int)logoPixel.Red - logoPixel.Blue).Should().BeGreaterThan(150);
        // Referencia independiente del renderizador: DrawText de Skia a 1.000 pt escalado por el canvas,
        // con las líneas base de L2-A, contra los bytes PDF rasterizados.
        using var expected = new SKBitmap(raster.Width, raster.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(expected))
        using (var typeface = SKTypeface.FromFamilyName(style.FontFamily, SKFontStyle.Bold))
        using (var font = new SKFont(typeface, 1000) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None })
        using (var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true })
        {
            canvas.Clear(SKColors.White);
            foreach (var line in ((LabelTextGraphic)graphics[0]).Lines)
            {
                var glyphs = typeface.GetGlyphs(line.Text);
                ((decimal)font.MeasureText(glyphs) * style.SizePt / 1000m * 25.4m / 72m)
                    .Should().BeApproximately(Measurer.WidthMm(line.Text, style), 0.01m);
                for (var i = 0; i < glyphs.Length; i++)
                {
                    if (char.IsWhiteSpace(line.Text[i])) continue;
                    using var outline = font.GetGlyphPath(glyphs[i]);
                    (outline is { IsEmpty: false }).Should().BeTrue("la fuente '{0}' debe tener contorno para '{1}'", typeface.FamilyName, line.Text[i]);
                }
                canvas.Save();
                canvas.Translate((float)(line.XMm * 300 / 25.4m), (float)(line.BaselineYMm * 300 / 25.4m));
                canvas.Scale((float)style.SizePt / 1000 * 300 / 72);
                canvas.DrawText(line.Text, 0, 0, font, paint);
                canvas.Restore();
            }
        }
        // Presencia por región: distingue texto ausente de texto desplazado.
        InkPixels(raster, 5, 6, 55, 11.4m, 300).Should().BeGreaterThan(100, "el nombre debe estar pintado (fuente '{0}')", style.FontFamily);
        InkPixels(raster, 5, 11.8m, 55, 17.2m, 300).Should().BeGreaterThan(100, "el precio debe estar pintado (fuente '{0}')", style.FontFamily);
        var expectedInk = 0;
        var matchingInk = 0;
        for (var y = 0; y < 20 * 300 / 25.4; y++)
        for (var x = 0; x < 55 * 300 / 25.4; x++)
            if (expected.GetPixel(x, y).Red < 100)
            {
                expectedInk++;
                if (raster.GetPixel(x, y).Red < 160) matchingInk++;
            }
        expectedInk.Should().BeGreaterThan(500);
        ((double)matchingInk / expectedInk).Should().BeGreaterThan(0.90);
    }

    [Fact]
    public void Pdf_rechaza_cancelacion_y_composicion_invalida_sin_devolver_artefacto()
    {
        var renderer = new QuestPdfLabelRenderer();
        var empty = new LabelComposition(100, 40, 0, [], []);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        ((Action)(() => renderer.Render(empty, cancelled.Token))).Should().Throw<OperationCanceledException>();
        ((Action)(() => renderer.Render(empty))).Should().Throw<DomainRuleViolationException>();
        var drawing = new LabelDrawing(Guid.NewGuid(), 101, 40, []);
        ((Action)(() => Pdf(new(100, 40, 1, [new([new(0, 0, drawing)])], []))))
            .Should().Throw<DomainRuleViolationException>();
    }

    private static SKColor Pixel(SKBitmap bitmap, decimal x, decimal y, int dpi) =>
        bitmap.GetPixel((int)(x * dpi / 25.4m), (int)(y * dpi / 25.4m));
    private static bool IsBlack(SKBitmap bitmap, decimal x, decimal y, int dpi) => Pixel(bitmap, x, y, dpi).Red < 80;
    private static int InkPixels(SKBitmap bitmap, decimal left, decimal top, decimal right, decimal bottom, int dpi)
    {
        var count = 0;
        for (var y = (int)(top * dpi / 25.4m); y < (int)(bottom * dpi / 25.4m); y++)
        for (var x = (int)(left * dpi / 25.4m); x < (int)(right * dpi / 25.4m); x++)
            if (bitmap.GetPixel(x, y).Red < 160) count++;
        return count;
    }

    [Fact]
    public void Pdf_aplica_presupuesto_y_cancelacion_durante_la_generacion()
    {
        var drawing = new LabelDrawing(Guid.NewGuid(), 100, 40, []);
        var composition = new LabelComposition(100, 40, 1, [new([new(0, 0, drawing)])], []);
        var timed = new QuestPdfLabelRenderer(new LabelTestClock());
        ((Action)(() => timed.Render(composition))).Should().Throw<TimeoutException>();
        using var cancelled = new CancellationTokenSource();
        var renderer = new QuestPdfLabelRenderer(new LabelTestClock(cancelled));
        ((Action)(() => renderer.Render(composition, cancelled.Token))).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void Pdf_limita_la_salida_a_20_MB_incluso_en_escrituras_parciales()
    {
        var type = typeof(QuestPdfLabelRenderer).Assembly.GetType("ERP.Infrastructure.Labels.LabelPdfOutputStream")!;
        using var stream = (Stream)Activator.CreateInstance(type, (Action)(() => { }))!;
        var block = new byte[1_000_000];
        for (var i = 0; i < 20; i++) stream.Write(block);
        stream.Length.Should().Be(20_000_000);
        ((Action)(() => stream.Write([1]))).Should().Throw<DomainRuleViolationException>();
        stream.Length.Should().Be(20_000_000);
    }

    [Fact]
    public void Pdf_genera_mil_copias_y_rechaza_logotipo_corrupto_o_sobredimensionado()
    {
        var drawing = new LabelDrawing(Guid.NewGuid(), 100, 40,
            [new LabelRectangleGraphic(Guid.NewGuid(), new(0, 0, 100, 40), 0.5m)]);
        var composition = new LabelComposition(100, 40, 1000,
            Enumerable.Range(0, 1000).Select(_ => new LabelPage([new(0, 0, drawing)])).ToArray(), []);
        var watch = Stopwatch.StartNew();
        var bytes = Pdf(composition);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
        bytes.Length.Should().BeLessThanOrEqualTo(20_000_000);
        Regex.Matches(Encoding.Latin1.GetString(bytes), @"/MediaBox\s*\[").Count.Should().Be(1000);
        foreach (var logo in new[] { new LabelLogo(new byte[] { 1, 2, 3 }, 20, 10), new LabelLogo(new byte[] { 1 }, 5000, 5000) })
        {
            var invalid = drawing with { Graphics = [new LabelImageGraphic(Guid.NewGuid(), new(0, 0, 100, 40), logo)] };
            ((Action)(() => Pdf(new(100, 40, 1, [new([new(0, 0, invalid)])], []))))
                .Should().Throw<DomainRuleViolationException>();
        }
    }

    private sealed class LabelTestClock(CancellationTokenSource? cancel = null) : TimeProvider
    {
        private long calls;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp()
        {
            var current = Interlocked.Increment(ref calls);
            if (current == 4) cancel?.Cancel();
            return cancel is null ? current * 6 : current;
        }
    }
}

/// <summary>Rasteriza los bytes PDF. Usa Poppler instalado o Windows.Data.Pdf del sistema; no instala herramientas.</summary>
internal static class LabelPdfRaster
{
    public static SKBitmap Read(byte[] pdf, int dpi, int page = 0)
    {
        var directory = Path.Combine(Path.GetTempPath(), "labels-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var input = Path.Combine(directory, "input.pdf");
            var output = Path.Combine(directory, "page.png");
            File.WriteAllBytes(input, pdf);
            ProcessStartInfo start;
            if (OperatingSystem.IsWindows())
            {
                // Windows PowerShell incluye la proyección WinRT, sin referencia NuGet adicional.
                var script = """
                    $ErrorActionPreference='Stop'
                    Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class LabelDpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern uint GetDpiForSystem(); }'
                    $null=[LabelDpi]::SetProcessDPIAware()
                    $displayDpi=[LabelDpi]::GetDpiForSystem()
                    Add-Type -AssemblyName System.Runtime.WindowsRuntime
                    $null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
                    $null=[Windows.Data.Pdf.PdfDocument,Windows.Data.Pdf,ContentType=WindowsRuntime]
                    $null=[Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
                    function Await($operation,$type) {
                        $method=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 } | Select-Object -First 1
                        $task=$method.MakeGenericMethod($type).Invoke($null,@($operation))
                        $task.GetAwaiter().GetResult()
                    }
                    $file=Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($env:LABEL_TEST_INPUT)) ([Windows.Storage.StorageFile])
                    $pdf=Await ([Windows.Data.Pdf.PdfDocument]::LoadFromFileAsync($file)) ([Windows.Data.Pdf.PdfDocument])
                    $page=$pdf.GetPage([uint32]$env:LABEL_TEST_PAGE)
                    $options=New-Object Windows.Data.Pdf.PdfPageRenderOptions
                    $options.DestinationWidth=[uint32][Math]::Round([int]$env:LABEL_TEST_WIDTH * 96 / $displayDpi)
                    $options.DestinationHeight=[uint32][Math]::Round([int]$env:LABEL_TEST_HEIGHT * 96 / $displayDpi)
                    $stream=New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
                    $action=$page.RenderToStreamAsync($stream,$options)
                    $method=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and !$_.IsGenericMethod -and $_.GetParameters().Count -eq 1 } | Select-Object -First 1
                    $task=$method.Invoke($null,@($action))
                    $null=$task.GetAwaiter().GetResult()
                    $reader=New-Object Windows.Storage.Streams.DataReader($stream.GetInputStreamAt(0))
                    $null=Await ($reader.LoadAsync([uint32]$stream.Size)) ([uint32])
                    $bytes=New-Object byte[] $stream.Size
                    $reader.ReadBytes($bytes)
                    [IO.File]::WriteAllBytes($env:LABEL_TEST_OUTPUT,$bytes)
                    $reader.Dispose(); $stream.Dispose(); $page.Dispose()
                    """;
                start = new("powershell.exe");
                start.ArgumentList.Add("-NoProfile");
                start.ArgumentList.Add("-EncodedCommand");
                start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
            }
            else
            {
                start = new("pdftoppm");
                foreach (var arg in new[] { "-png", "-singlefile", "-r", dpi.ToString(CultureInfo.InvariantCulture), "-f",
                    (page + 1).ToString(CultureInfo.InvariantCulture), input, Path.Combine(directory, "page") })
                    start.ArgumentList.Add(arg);
            }
            start.Environment["LABEL_TEST_INPUT"] = input;
            start.Environment["LABEL_TEST_OUTPUT"] = output;
            start.Environment["LABEL_TEST_PAGE"] = page.ToString(CultureInfo.InvariantCulture);
            start.Environment["LABEL_TEST_DPI"] = dpi.ToString(CultureInfo.InvariantCulture);
            var box = Regex.Matches(Encoding.Latin1.GetString(pdf), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]")[page];
            var width = (int)Math.Ceiling(double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture) * dpi / 72);
            var height = (int)Math.Ceiling(double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture) * dpi / 72);
            start.Environment["LABEL_TEST_WIDTH"] = width.ToString(CultureInfo.InvariantCulture);
            start.Environment["LABEL_TEST_HEIGHT"] = height.ToString(CultureInfo.InvariantCulture);
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardError = true;
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                throw new TimeoutException("El rasterizador PDF de pruebas no terminó.");
            }
            process.ExitCode.Should().Be(0, errors.GetAwaiter().GetResult());
            if (Environment.GetEnvironmentVariable("LABEL_PDF_SAMPLES") is { Length: > 0 } samples)
            {
                Directory.CreateDirectory(samples);
                File.Copy(input, Path.Combine(samples, "sample.pdf"), overwrite: true);
                File.Copy(output, Path.Combine(samples, "sample.png"), overwrite: true);
            }
            var bitmap = SKBitmap.Decode(output) ?? throw new InvalidOperationException("El PDF no produjo una imagen.");
            bitmap.Width.Should().BeInRange(width - 1, width + 1);
            bitmap.Height.Should().BeInRange(height - 1, height + 1);
            return bitmap;
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
