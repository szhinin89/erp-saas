using System.Xml.Linq;
using System.Xml.Schema;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Application.Modules.ElectronicDocuments.Services;
using ERP.Application.Modules.ElectronicDocuments.XmlBuilders;
using ERP.Application.Modules.Ride.Parsers;
using ERP.Application.Modules.Ride.Templates;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Ride.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Infrastructure.Codes;
using ERP.Infrastructure.Codes.Barcodes;
using ERP.Infrastructure.Ride.Barcodes;
using ERP.Infrastructure.Ride.Qr;
using ERP.Infrastructure.Ride.Rendering;
using ERP.Infrastructure.Services.ElectronicDocuments;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ERP.Application.Tests.Sales;

public sealed partial class SalesInvoiceElectronicDocumentDataProviderTests
{
    private static (SalesInvoice Invoice, PaymentMethod[] Methods) CorrectionInvoice(string scenario, int days = 0)
    {
        var invoice = SalesInvoice.CreateDraft(TenantId, CompanyId, BranchId, CustomerId,
            CustomerSnapshot.Create("CLIENTE FICTICIO", "1710034065", "05"), "001-001-000000090",
            new DateOnly(2026, 12, 1), UserId, PaymentTermSnapshot.Create(PaymentTermId, "Crédito", 2, 15),
            CashSessionId, EmissionType.Electronic, emissionPointId: EmissionPointId, sriPaymentMethodCode: "20");
        var line = SalesInvoiceDetail.Create(invoice.Id, TenantId, "Producto de prueba", 1m, 100m, "0", "UNIT", snapshotSku: "TEST");
        line.ApplyTaxes("0", 0m, "IVA 0%", null, 0m, null);
        invoice.ReplaceLines([line], SalesTestFiscalScale.Maximum, UserId);
        var first = PaymentMethod.Create(TenantId, "CREDITO-A", "Crédito A", false, true, 1, UserId, sriPaymentMethodCode: "19");
        var second = PaymentMethod.Create(TenantId, "CREDITO-B", "Crédito B", false, true, 2, UserId, sriPaymentMethodCode: "20");
        var split = scenario == "different-codes";
        invoice.ReplacePayments(split
            ? [SalesInvoicePayment.Create(invoice.Id, TenantId, first.Id, first.Code, first.Name, 40m),
               SalesInvoicePayment.Create(invoice.Id, TenantId, second.Id, second.Code, second.Name, 60m)]
            : [SalesInvoicePayment.Create(invoice.Id, TenantId, second.Id, second.Code, second.Name, 100m)], UserId);
        if (scenario != "no-schedule")
            invoice.ReplacePaymentSchedule([(1, invoice.IssueDate.AddDays(days), 50m, null),
                (2, invoice.IssueDate.AddDays(30), 50m, null)]);
        invoice.Authorize(UserId, cashApplied: 0m);
        return (invoice, scenario == "missing-method" ? [] : [first, second]);
    }

    private static Mocks CorrectionMocks(SalesInvoice invoice, PaymentMethod[] methods)
    {
        var m = new Mocks();
        m.SeedHappyPath(invoice);
        m.PaymentMethodRepo.Setup(r => r.ListAsync(TenantId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(methods);
        return m;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public async Task COR01_provider_xml_xsd_parser_and_ride_keep_original_days(int days)
    {
        var (invoice, methods) = CorrectionInvoice("single-code", days);
        var dueDates = invoice.PaymentSchedules.Select(s => s.DueDate).ToArray();
        var result = await CorrectionMocks(invoice, methods).BuildProvider().GetDataAsync(new(TenantId, CompanyId, invoice.Id));
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Payments.Select(p => p.Term).Should().Equal(days, 30);
        var resolver = Mock.Of<ISriTaxCategoryCodeResolver>(r => r.Resolve("VAT") == "2");
        var built = new InvoiceXmlBuilder(resolver).Build(result.Value);
        built.IsSuccess.Should().BeTrue(built.Error);
        var doc = XDocument.Parse(built.Value!.Xml);
        doc.Descendants("plazo").Select(p => p.Value).Should().Equal(days.ToString(System.Globalization.CultureInfo.InvariantCulture), "30");
        var schemas = await new EmbeddedXmlSchemaProvider(NullLogger<EmbeddedXmlSchemaProvider>.Instance)
            .GetSchemaSetAsync(ElectronicDocumentType.Invoice, "1.1.0");
        var errors = new List<string>();
        doc.Validate(schemas!, (_, e) => errors.Add(e.Message));
        errors.Should().BeEmpty();
        var parsed = new InvoiceRideXmlParser().Parse(built.Value.Xml);
        parsed.IsSuccess.Should().BeTrue(parsed.Error);
        parsed.Value!.Payments.Select(p => p.Term).Should().Equal(days, 30);
        var layout = new InvoiceRideDocumentLayout(parsed.Value, RideBranding.Empty(), new(6, 6));
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var renderer = new QuestPdfRideRenderer(
            new RideQrCodeGenerator(new QrCodeGenerator(NullLogger<QrCodeGenerator>.Instance)),
            new RideBarcodeGenerator(new Code128BarcodeGenerator(NullLogger<Code128BarcodeGenerator>.Instance)),
            Mock.Of<IFileStorage>());
        var pdf = await renderer.RenderAsync(layout);
        pdf.Length.Should().BeGreaterThan(1000);
        invoice.PaymentSchedules.Select(s => s.DueDate).Should().Equal(dueDates);
        invoice.GrandTotal.Should().Be(100m);
        invoice.Payments.Sum(p => p.Amount).Should().Be(100m);
        if (Environment.GetEnvironmentVariable("RIDE_CORRECTIONS_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            await File.WriteAllTextAsync(Path.Combine(output, $"plazo-{days}.xml"), built.Value.Xml);
            await File.WriteAllBytesAsync(Path.Combine(output, $"plazo-{days}.pdf"), pdf);
        }
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(15, true)]
    public void COR01_ride_payment_guard_accepts_nonnegative_terms(int days, bool accepted)
    {
        var create = () => RidePaymentInfo.Create("20", 100m, days, "dias");
        if (accepted) create.Should().NotThrow();
        else create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task COR01_negative_due_date_and_xml_term_are_rejected()
    {
        var (invoice, methods) = CorrectionInvoice("single-code", 15);
        var m = CorrectionMocks(invoice, methods);
        var valid = await m.BuildProvider().GetDataAsync(new(TenantId, CompanyId, invoice.Id));
        valid.IsSuccess.Should().BeTrue(valid.Error);
        var data = valid.Value! with { Payments = [new ElectronicDocumentPayment("20", 100m, -1, "dias")] };
        var built = new InvoiceXmlBuilder(Mock.Of<ISriTaxCategoryCodeResolver>(r => r.Resolve("VAT") == "2")).Build(data);
        var errors = new List<string>();
        var schemas = await new EmbeddedXmlSchemaProvider(NullLogger<EmbeddedXmlSchemaProvider>.Instance)
            .GetSchemaSetAsync(ElectronicDocumentType.Invoice, "1.1.0");
        XDocument.Parse(built.Value!.Xml).Validate(schemas!, (_, e) => errors.Add(e.Message));
        errors.Should().NotBeEmpty();
        new InvoiceRideXmlParser().Parse(built.Value.Xml).IsSuccess.Should().BeFalse();
        typeof(SalesPaymentSchedule).GetProperty(nameof(SalesPaymentSchedule.DueDate))!
            .SetValue(invoice.PaymentSchedules.First(), invoice.IssueDate.AddDays(-1));
        (await m.BuildProvider().GetDataAsync(new(TenantId, CompanyId, invoice.Id))).IsSuccess.Should().BeFalse();
    }

    [Theory]
    [InlineData("different-codes")]
    [InlineData("no-schedule")]
    [InlineData("missing-method")]
    public async Task COR02_original_payment_rows_remain_emittable_without_fabricated_terms(string scenario)
    {
        var (invoice, methods) = CorrectionInvoice(scenario, 15);
        var result = await CorrectionMocks(invoice, methods).BuildProvider().GetDataAsync(new(TenantId, CompanyId, invoice.Id));
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Payments.Select(p => p.Amount).Should().Equal(invoice.Payments.Select(p => p.Amount));
        result.Value!.Payments.Select(p => p.PaymentMethodCode).Should().Equal(invoice.Payments.Select(p =>
            methods.SingleOrDefault(m => m.Id == p.PaymentMethodId)?.SriPaymentMethodCode ?? invoice.SriPaymentMethodCode));
        result.Value!.Payments.Should().OnlyContain(p => p.Term == null && p.TimeUnit == null);
        var built = new InvoiceXmlBuilder(Mock.Of<ISriTaxCategoryCodeResolver>(r => r.Resolve("VAT") == "2")).Build(result.Value);
        built.IsSuccess.Should().BeTrue(built.Error);
        var errors = new List<string>();
        var schemas = await new EmbeddedXmlSchemaProvider(NullLogger<EmbeddedXmlSchemaProvider>.Instance)
            .GetSchemaSetAsync(ElectronicDocumentType.Invoice, "1.1.0");
        XDocument.Parse(built.Value!.Xml).Validate(schemas!, (_, e) => errors.Add(e.Message));
        errors.Should().BeEmpty();
        if (Environment.GetEnvironmentVariable("RIDE_CORRECTIONS_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            await File.WriteAllTextAsync(Path.Combine(output, "corrected-" + scenario + ".xml"), built.Value.Xml);
        }
    }
}
