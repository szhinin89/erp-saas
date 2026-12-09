using System.Xml.Linq;
using System.Xml.Schema;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Application.Modules.ElectronicDocuments.XmlBuilders;
using ERP.Application.Modules.Ride.Parsers;
using ERP.Application.Modules.Ride.Services;
using ERP.Application.Modules.Ride.Templates;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Ride.ValueObjects;
using ERP.Infrastructure.Ride.Rendering;
using ERP.Infrastructure.Ride.Rendering.Sections;
using ERP.Infrastructure.Services.ElectronicDocuments;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using QuestPDF.Fluent;
using SkiaSharp;

namespace ERP.Infrastructure.Tests.Ride;

[Collection("RideGoldenRendering")]
public sealed class RideReconciliationTests
{
    private static ElectronicDocumentData Data(bool creditNote = false, bool credit = false, int count = 4)
    {
        var quantities = creditNote ? new[] { 1m, 1m, 1m, 0.5m } : new[] { 1m, 2m, 1m, 0.5m };
        var presentations = new[] { "UNIT", "CAJA × 6 UNIT", "CAJA × 12 UNIT", "KG" };
        var lines = Enumerable.Range(0, count).Select(i => new ElectronicDocumentDetailLine(
            i % 4 == 3 ? "SKU-FRACCION" : "SKU-PRODUCTO", i == 3 ? "Descripción comercial personalizada — fracción permitida" :
                "Producto de prueba con descripción comercial conservada y suficientemente larga para comprobar el ajuste de texto",
            quantities[i % 4], 10m, 0m, quantities[i % 4] * 10m,
            [new("VAT", "0", quantities[i % 4] * 10m, 0m, 0m)],
            [new("Presentación", presentations[i % 4])])).ToList();
        var total = lines.Sum(l => l.PriceTotalWithoutTax);
        return new(new("1", "1", creditNote ? "04" : "01", "001", "Dirección de prueba", "001", "000000001", new(2026, 12, 1)),
            new("1790012345001", "EMPRESA DEMOSTRACIÓN", "Marca de prueba", "Matriz de prueba", null, true),
            new("05", "1710034065", "CLIENTE FICTICIO", "Dirección ficticia", null), lines,
            [new("VAT", "0", total, 0m)], new(total, 0m, 0m, total, "USD"),
            creditNote ? [] : credit ? [new("01", total / 2, null, null), new("20", total / 4, 15, "dias"), new("20", total / 4, 45, "dias")]
                : [new("01", total, null, null)], [],
            creditNote ? "Devolución parcial de la venta" : null,
            creditNote ? new("01", "001-001-000000050", new(2026, 11, 30)) : null);
    }

    private static (string Xml, InvoiceRideDocumentLayout Layout) Compose(ElectronicDocumentData data, bool logo)
    {
        var resolver = new Mock<ISriTaxCategoryCodeResolver>();
        resolver.Setup(r => r.Resolve("VAT")).Returns("2");
        var isNote = data.Emission.DocTypeCode == "04";
        var result = isNote ? new CreditNoteXmlBuilder(resolver.Object).Build(data) : new InvoiceXmlBuilder(resolver.Object).Build(data);
        result.IsSuccess.Should().BeTrue(result.Error);
        var xml = result.Value!.Xml;
        var schema = new EmbeddedXmlSchemaProvider(NullLogger<EmbeddedXmlSchemaProvider>.Instance)
            .GetSchemaSetAsync(isNote ? ElectronicDocumentType.CreditNote : ElectronicDocumentType.Invoice, "1.1.0").GetAwaiter().GetResult();
        var errors = new List<string>();
        XDocument.Parse(xml).Validate(schema!, (_, e) => errors.Add(e.Message));
        errors.Should().BeEmpty();
        var parsed = isNote ? new CreditNoteRideXmlParser().Parse(xml) : new InvoiceRideXmlParser().Parse(xml);
        parsed.IsSuccess.Should().BeTrue(parsed.Error);
        parsed.Value!.Lines.Select(l => l.Description).Should().Equal(data.Details.Select(l => l.Description));
        parsed.Value.Lines.Select(l => l.Subtotal).Should().Equal(data.Details.Select(l => l.PriceTotalWithoutTax));
        parsed.Value.Header.GrandTotal.Should().Be(data.Totals!.GrandTotal);
        parsed.Value.Lines.Select(l => l.AdditionalDetails.Single().Value).Should().Equal(data.Details.Select(l => l.AdditionalDetails!.Single().Value));
        var model = parsed.Value.WithPaymentMethodNames(new Dictionary<string, string> { ["01"] = "SIN UTILIZACIÓN DEL SISTEMA FINANCIERO", ["20"] = "OTROS CON UTILIZACIÓN DEL SISTEMA FINANCIERO" });
        return (xml, new(model, logo ? RideBranding.Create(logoStoragePath: "test-logo.png") : RideBranding.Empty(), new(6, 6)));
    }

    [Theory]
    [InlineData("01-presentaciones", false, false, true, false, 4)]
    [InlineData("02-contado", false, false, true, false, 1)]
    [InlineData("03-mixto-cuotas", false, true, true, false, 4)]
    [InlineData("04-sin-logo", false, false, false, false, 4)]
    [InlineData("05-multipagina", false, false, true, false, 70)]
    [InlineData("06-nota-credito-parcial", true, false, true, false, 2)]
    [InlineData("07-logo-vertical", false, false, true, true, 4)]
    public async Task Xml_and_ride_preserve_declared_values_and_render(string name, bool note, bool credit, bool logo, bool vertical, int count)
    {
        var (xml, layout) = Compose(Data(note, credit, count), logo);
        layout.PaymentsApplicable.Should().Be(!note);
        if (note) xml.Should().NotContain("<pagos>");
        var files = new Mock<IFileStorage>();
        using var bitmap = new SKBitmap(vertical ? 100 : 420, vertical ? 280 : 100);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.DarkSlateBlue, TextSize = 30, IsAntialias = true };
            canvas.DrawRect(4, 4, bitmap.Width - 8, bitmap.Height - 8, paint);
            paint.Color = SKColors.White;
            canvas.DrawText("ZH", 20, 60, paint);
        }
        using var image = SKImage.FromBitmap(bitmap);
        var png = image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        files.Setup(f => f.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(png));
        var renderer = new QuestPdfRideRenderer(RideQrCodeGeneratorTestFactory.Create(), RideBarcodeGeneratorTestFactory.Create(), files.Object);
        var pdf = await renderer.RenderAsync(layout);
        pdf.Length.Should().BeGreaterThan(1000);
        if (Environment.GetEnvironmentVariable("RIDE_RECONCILIATION_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            await File.WriteAllBytesAsync(Path.Combine(output, name + ".pdf"), pdf);
            await File.WriteAllTextAsync(Path.Combine(output, name + ".xml"), xml);
        }
    }

    [Fact]
    public void Historical_auxiliary_codes_are_preserved_and_only_empty_columns_are_omitted()
    {
        foreach (var note in new[] { false, true })
        {
            var (xml, _) = Compose(Data(creditNote: note), false);
            var doc = XDocument.Parse(xml);
            var detail = doc.Descendants("detalle").First();
            detail.Elements().First().AddAfterSelf(new XElement(note ? "codigoAdicional" : "codigoAuxiliar", "AUX-HISTORICO"));
            var parsed = note ? new CreditNoteRideXmlParser().Parse(doc.ToString()) : new InvoiceRideXmlParser().Parse(doc.ToString());
            parsed.IsSuccess.Should().BeTrue(parsed.Error);
            parsed.Value!.Lines.First().AuxiliaryCode.Should().Be("AUX-HISTORICO");
            var layout = new InvoiceRideDocumentLayout(parsed.Value, RideBranding.Empty(), new(6, 6));
            var svg = string.Join("", Document.Create(c => c.Page(p => p.Content().Element(x => LinesSection.Compose(x, layout)))).GenerateSvg());
            var text = string.Concat(XDocument.Parse(svg).Descendants()
                .Where(e => e.Name.LocalName == "text")
                .Select(e => e.Value));
            var normalizedText = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", string.Empty);
            normalizedText.Should().Contain("Cod.Auxiliar");
            normalizedText.Should().Contain("AUX-HISTORICO");
        }
    }

    [Fact]
    public void Historical_xml_without_additional_details_never_invents_a_presentation()
    {
        foreach (var note in new[] { false, true })
        {
            var (xml, _) = Compose(Data(creditNote: note), false);
            var doc = XDocument.Parse(xml);
            doc.Descendants("detallesAdicionales").Remove();
            var parsed = note ? new CreditNoteRideXmlParser().Parse(doc.ToString()) : new InvoiceRideXmlParser().Parse(doc.ToString());
            parsed.IsSuccess.Should().BeTrue(parsed.Error);
            parsed.Value!.Lines.Should().OnlyContain(l => l.AdditionalDetails.Count == 0);
        }
    }

    [Fact]
    public void Non_applicable_payment_section_emits_no_content()
    {
        var (_, layout) = Compose(Data(creditNote: true), false);
        var svg = string.Join("", Document.Create(c => c.Page(p => p.Content().Element(x => PaymentsSection.Compose(x, layout)))).GenerateSvg());
        svg.Should().NotContain("Sin formas de pago").And.NotContain("Forma de pago");
    }

    [Theory]
    [InlineData(4, 10)]
    [InlineData(1, 301)]
    public void Additional_detail_xsd_limits_are_enforced_before_xml(int count, int length)
    {
        var data = Data();
        data = data with { Details = [data.Details[0] with { AdditionalDetails = Enumerable.Range(0, count).Select(i => new ElectronicDocumentAdditionalField("Campo", new string('x', length))).ToList() }] };
        var resolver = Mock.Of<ISriTaxCategoryCodeResolver>(r => r.Resolve("VAT") == "2");
        new InvoiceXmlBuilder(resolver).Build(data).IsSuccess.Should().BeFalse();
        new CreditNoteXmlBuilder(resolver).Build(data with { Reason = "Prueba", ModifiedDocument = new("01", "001-001-000000050", new(2026, 11, 30)) }).IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void Physical_identity_changes_with_every_fingerprint_component()
    {
        var hasher = new RideContentHasher();
        var company = Guid.NewGuid();
        string Key(string xml = "xml", string template = "t", string branding = "b", string renderer = "r", string spec = "s") =>
            RidePipeline.BuildStorageVersion(company, xml, template, branding, renderer, spec, hasher);
        var original = Key();
        new[] { Key(xml: "new"), Key(template: "new"), Key(branding: "new"), Key(renderer: "new"), Key(spec: "new"),
            RidePipeline.BuildStorageVersion(Guid.NewGuid(), "xml", "t", "b", "r", "s", hasher) }.Should().OnlyContain(k => k != original);
        Key().Should().Be(original);
    }
}
