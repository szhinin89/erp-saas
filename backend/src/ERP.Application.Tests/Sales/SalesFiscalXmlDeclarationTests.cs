using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using ERP.Application.Common.Services;
using ERP.Application.Modules.ElectronicDocuments.Services;
using ERP.Application.Modules.ElectronicDocuments.XmlBuilders;
using ERP.Application.Modules.Ride.Parsers;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Constants;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Services.ElectronicDocuments;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// ADR-053 etapa 5 — XML de Factura y Nota de Crédito de extremo a extremo: dominio (importes
/// persistidos) → proveedor de datos → builder → XSD oficial embebido → lectura de los importes
/// declarados. Verifica RC-06 (precioTotalSinImpuesto neto), RC-07 (descuento real y coherente),
/// RC-13 (base del IRBPNR en unidades) y RC-14 (base del IVA con ICE), y el cuadre entre detalle,
/// resumen tributario, total y valores persistidos. La validación XSD no es aceptación tributaria.
/// </summary>
public sealed class SalesFiscalXmlDeclarationTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid EmissionPointId = Guid.NewGuid();

    // ── Construcción de documentos (como en producción: motor del documento) ──

    private sealed record LineSpec(
        decimal Quantity,
        decimal UnitPrice,
        string VatCode = "4",
        decimal VatRate = 15m,
        decimal DiscountPct = 0m,
        Action<SalesInvoiceDetail>? Special = null,
        decimal ConversionFactor = 1m,
        string? Description = null,
        string? Sku = null
    );

    private static SalesInvoice AuthorizedInvoice(decimal? globalDiscountPct, params LineSpec[] specs)
    {
        var invoice = SalesInvoice.CreateDraft(
            TenantId,
            CompanyId,
            BranchId,
            CustomerId,
            CustomerSnapshot.Create("Cliente XML", "1710034065", "05"),
            invoiceNumber: "001-001-000000123",
            issueDate: new DateOnly(2026, 12, 1),
            createdBy: UserId,
            paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(),
            sriPaymentMethodCode: "01",
            emissionPointId: EmissionPointId,
            emissionType: EmissionType.Electronic
        );
        var lines = specs
            .Select(
                (s, i) =>
                {
                    var line = SalesInvoiceDetail.Create(
                        invoice.Id,
                        TenantId,
                        s.Description ?? $"Producto {i + 1}",
                        s.Quantity,
                        s.UnitPrice,
                        s.VatCode,
                        s.ConversionFactor == 1m ? "UNIT" : "CAJA",
                        discountPct: s.DiscountPct,
                        snapshotSku: s.Sku ?? $"SKU-{i + 1}",
                        conversionFactor: s.ConversionFactor,
                        baseUomCode: "UNIT"
                    );
                    line.ApplyTaxes(s.VatCode, s.VatRate, $"IVA {s.VatRate}%", null, 0m, null);
                    s.Special?.Invoke(line);
                    return line;
                }
            )
            .ToList();
        invoice.ReplaceLines(lines, SalesTestFiscalScale.Maximum, UserId);
        if (globalDiscountPct is { } pct)
            invoice.ApplyGlobalDiscount(pct, SalesTestFiscalScale.Maximum, UserId);
        invoice.ReplacePayments(
            [SalesInvoicePayment.Create(invoice.Id, TenantId, Guid.NewGuid(), "01", "Efectivo", invoice.GrandTotal)],
            UserId
        );
        invoice.Authorize(UserId);
        return invoice;
    }

    private static SalesInvoice AuthorizedInvoice(params LineSpec[] specs) => AuthorizedInvoice(null, specs);

    private static int _creditNoteSequence;

    /// <summary>Devolución autorizada de (línea, cantidad) contra el saldo dejado por <paramref name="previous"/>.</summary>
    private static SalesReturn AuthorizedReturn(
        SalesInvoice invoice,
        IReadOnlyList<SalesReturn> previous,
        params (int LineIndex, decimal Quantity)[] specs
    )
    {
        var salesReturn = SalesReturn.CreateDraft(
            TenantId,
            CompanyId,
            invoice.Id,
            CustomerId,
            $"DEV-{Guid.NewGuid():N}"[..14],
            "Devolución XML",
            UserId
        );
        foreach (var (index, quantity) in specs)
        {
            var original = invoice.Lines[index];
            var returned = previous
                .SelectMany(r => r.Lines)
                .Concat(salesReturn.Lines)
                .Where(l => l.OriginalInvoiceDetailId == original.Id)
                .Aggregate(FiscalLineBalance.None, (sum, l) => sum.Plus(l.FiscalBalance));
            salesReturn.AddLine(
                SalesReturnDetail.Create(
                    salesReturn.Id,
                    TenantId,
                    original,
                    invoice.DeclaredBalance(original),
                    returned,
                    quantity
                ),
                UserId
            );
        }
        salesReturn.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(salesReturn.Id, TenantId, SalesReturnRefundMethod.Cash, salesReturn.GrandTotal),
            UserId
        );
        salesReturn.Authorize(UserId);
        salesReturn.SetCreditNoteDocumentNumber(
            $"001-001-{Interlocked.Increment(ref _creditNoteSequence):D9}"
        );
        return salesReturn;
    }

    // ── Pipeline: proveedor → builder → XSD oficial ─────────────────────

    private sealed class Pipeline
    {
        private readonly Mock<ISalesInvoiceRepository> _invoices = new();
        private readonly Mock<ISalesReturnRepository> _returns = new();
        private readonly Mock<IEmissionPointRepository> _emissionPoints = new();
        private readonly Mock<IEstablishmentRepository> _establishments = new();
        private readonly Mock<ICompanyRepository> _companies = new();
        private readonly Mock<ISriSettingsRepository> _sriSettings = new();
        private readonly Mock<ISriDocTypeCatalogResolver> _docTypes = new();
        private readonly Mock<IPaymentMethodRepository> _paymentMethods = new();
        private readonly Mock<ICompanyClock> _clock = new();

        public Pipeline()
        {
            var establishment = Establishment.Create(TenantId, BranchId, CompanyId, "001", "Matriz", "Av. Principal 123", null, true, UserId);
            var emissionPoint = EmissionPoint.Create(TenantId, CompanyId, establishment.Id, "001", "PE-001", EmissionType.Electronic, true, UserId);
            typeof(EmissionPoint).GetProperty(nameof(EmissionPoint.Establishment))!.SetValue(emissionPoint, establishment);
            _emissionPoints.Setup(r => r.GetByIdAsync(EmissionPointId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(emissionPoint);
            _establishments.Setup(r => r.GetMainByCompanyAsync(TenantId, CompanyId, It.IsAny<CancellationToken>())).ReturnsAsync(establishment);
            _companies
                .Setup(r => r.GetByIdForTenantAsync(CompanyId, TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Company.CreateManaged(TenantId, "1790012345001", "Empresa XML S.A.", createdBy: UserId));
            _sriSettings
                .Setup(r => r.GetByCompanyIdAsync(CompanyId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(SriSettings.Create(TenantId, CompanyId, 1, 1, "https://celcer.sri.gob.ec/ws?wsdl", UserId));
            _docTypes.Setup(r => r.IsActiveElectronicDocTypeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _paymentMethods.Setup(r => r.ListAsync(TenantId, It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
            _clock
                .Setup(c => c.LocalDateAsync(CompanyId, TenantId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DateOnly(2026, 12, 1));
        }

        /// <summary>B04 — catálogo de formas de cobro que resuelve el proveedor (crédito y su código SRI).</summary>
        public Pipeline WithPaymentMethods(params PaymentMethod[] methods)
        {
            _paymentMethods.Setup(r => r.ListAsync(TenantId, It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(methods);
            return this;
        }

        public async Task<XDocument> InvoiceXmlAsync(SalesInvoice invoice)
        {
            _invoices.Setup(r => r.GetByIdAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
            var data = await new SalesInvoiceElectronicDocumentDataProvider(
                _invoices.Object,
                _emissionPoints.Object,
                _establishments.Object,
                _companies.Object,
                _sriSettings.Object,
                _docTypes.Object,
                _paymentMethods.Object
            ).GetDataAsync(new ElectronicDocumentSourceReference(TenantId, CompanyId, invoice.Id));
            data.IsSuccess.Should().BeTrue(data.Error);
            var xml = new InvoiceXmlBuilder(new SriTaxCategoryCodeResolver()).Build(data.Value!);
            xml.IsSuccess.Should().BeTrue(xml.Error);
            ValidateAgainstOfficialXsd(xml.Value!.Xml, ElectronicDocumentType.Invoice);
            return XDocument.Parse(xml.Value.Xml);
        }

        public async Task<ERP.Application.Common.Result<ERP.Application.Modules.ElectronicDocuments.DTOs.ElectronicDocumentData>> InvoiceDataAsync(SalesInvoice invoice)
        {
            _invoices.Setup(r => r.GetByIdAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
            return await new SalesInvoiceElectronicDocumentDataProvider(
                _invoices.Object,
                _emissionPoints.Object,
                _establishments.Object,
                _companies.Object,
                _sriSettings.Object,
                _docTypes.Object,
                _paymentMethods.Object
            ).GetDataAsync(new ElectronicDocumentSourceReference(TenantId, CompanyId, invoice.Id));
        }

        public async Task<XDocument> CreditNoteXmlAsync(SalesInvoice invoice, SalesReturn salesReturn)
        {
            _invoices.Setup(r => r.GetByIdAsync(TenantId, invoice.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
            _returns.Setup(r => r.GetByIdAsync(TenantId, salesReturn.Id, It.IsAny<CancellationToken>())).ReturnsAsync(salesReturn);
            var data = await new SalesReturnCreditNoteDataProvider(
                _returns.Object,
                _invoices.Object,
                _emissionPoints.Object,
                _establishments.Object,
                _companies.Object,
                _sriSettings.Object,
                _docTypes.Object,
                _clock.Object
            ).GetDataAsync(new ElectronicDocumentSourceReference(TenantId, CompanyId, salesReturn.Id));
            data.IsSuccess.Should().BeTrue(data.Error);
            var xml = new CreditNoteXmlBuilder(new SriTaxCategoryCodeResolver()).Build(data.Value!);
            xml.IsSuccess.Should().BeTrue(xml.Error);
            ValidateAgainstOfficialXsd(xml.Value!.Xml, ElectronicDocumentType.CreditNote);
            return XDocument.Parse(xml.Value.Xml);
        }
    }

    private static void ValidateAgainstOfficialXsd(string xml, ElectronicDocumentType type)
    {
        var schemaSet = new EmbeddedXmlSchemaProvider(NullLogger<EmbeddedXmlSchemaProvider>.Instance)
            .GetSchemaSetAsync(type, "1.1.0")
            .GetAwaiter()
            .GetResult();
        schemaSet.Should().NotBeNull();
        var errors = new List<string>();
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemaSet! };
        settings.ValidationEventHandler += (_, e) => errors.Add(e.Message);
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read()) { }
        errors.Should().BeEmpty();
    }

    // ── Lectura y cuadre del XML ────────────────────────────────────────

    private static decimal Dec(XElement e, string name) =>
        decimal.Parse(e.Element(name)!.Value, CultureInfo.InvariantCulture);

    private sealed record DeclaredTax(string Codigo, string CodigoPorcentaje, decimal Tarifa, decimal Base, decimal Valor);

    private sealed record DeclaredDetail(decimal Cantidad, decimal Precio, decimal Descuento, decimal PrecioTotal, List<DeclaredTax> Impuestos);

    private static List<DeclaredDetail> Details(XDocument xml) =>
        xml.Descendants("detalle")
            .Select(d => new DeclaredDetail(
                Dec(d, "cantidad"),
                Dec(d, "precioUnitario"),
                Dec(d, "descuento"),
                Dec(d, "precioTotalSinImpuesto"),
                d.Element("impuestos")!
                    .Elements("impuesto")
                    .Select(i => new DeclaredTax(
                        i.Element("codigo")!.Value,
                        i.Element("codigoPorcentaje")!.Value,
                        Dec(i, "tarifa"),
                        Dec(i, "baseImponible"),
                        Dec(i, "valor")
                    ))
                    .ToList()
            ))
            .ToList();

    private static List<(string Codigo, string CodigoPorcentaje, decimal Base, decimal Valor)> Summary(XDocument xml) =>
        xml.Descendants("totalImpuesto")
            .Select(t => (t.Element("codigo")!.Value, t.Element("codigoPorcentaje")!.Value, Dec(t, "baseImponible"), Dec(t, "valor")))
            .ToList();

    /// <summary>Detalle ↔ resumen ↔ totales cuadran exactamente; el total declarado es el persistido.</summary>
    private static void AssertSquares(XDocument xml, decimal persistedTotal, bool invoice)
    {
        var details = Details(xml);
        var summary = Summary(xml);
        var header = xml.Root!.Element(invoice ? "infoFactura" : "infoNotaCredito")!;
        var totalSinImpuestos = Dec(header, "totalSinImpuestos");
        var importeTotal = Dec(header, invoice ? "importeTotal" : "valorModificacion");

        details.Sum(d => d.PrecioTotal).Should().Be(totalSinImpuestos);
        if (invoice)
            details.Sum(d => d.Descuento).Should().Be(Dec(header, "totalDescuento"));
        foreach (var group in details.SelectMany(d => d.Impuestos).GroupBy(t => (t.Codigo, t.CodigoPorcentaje)))
        {
            var declared = summary.Single(s => s.Codigo == group.Key.Codigo && s.CodigoPorcentaje == group.Key.CodigoPorcentaje);
            group.Sum(t => t.Valor).Should().Be(declared.Valor);
            group.Sum(t => t.Base).Should().Be(declared.Base);
        }
        summary.Should().HaveCount(details.SelectMany(d => d.Impuestos).Select(t => (t.Codigo, t.CodigoPorcentaje)).Distinct().Count());
        (totalSinImpuestos + summary.Sum(s => s.Valor)).Should().Be(importeTotal);
        importeTotal.Should().Be(persistedTotal);
    }

    /// <summary>
    /// ADR-053 etapa 6A — el RIDE representa fielmente el XML: total, total sin impuestos, descuento,
    /// líneas e impuestos consolidados son los declarados (total factura = total XML = total RIDE).
    /// </summary>
    private static void AssertRideMatches(XDocument xml, bool invoice)
    {
        IRideXmlParser parser = invoice ? new InvoiceRideXmlParser() : new CreditNoteRideXmlParser();
        var ride = parser.Parse(xml.ToString(SaveOptions.DisableFormatting));
        ride.IsSuccess.Should().BeTrue(ride.Error);
        var model = ride.Value!;
        var header = xml.Root!.Element(invoice ? "infoFactura" : "infoNotaCredito")!;
        var details = Details(xml);

        model.Header.GrandTotal.Should().Be(Dec(header, invoice ? "importeTotal" : "valorModificacion"));
        model.Header.SubtotalWithoutTax.Should().Be(Dec(header, "totalSinImpuestos"));
        model.Header.TotalDiscount.Should().Be(details.Sum(d => d.Descuento));
        model.Lines.Select(l => (l.Quantity, l.UnitPrice, l.Discount, l.Subtotal))
            .Should()
            .Equal(details.Select(d => (d.Cantidad, d.Precio, d.Descuento, d.PrecioTotal)));
        model.TaxSummary.Select(s => (s.TaxCode, s.TaxPercentageCode, s.TaxableBase, s.TaxAmount))
            .Should()
            .Equal(Summary(xml));
    }

    /// <summary>RC-07 (factura): descuento declarado = r2(cantidad × precio) − precio total sin impuestos.</summary>
    private static void AssertInvoiceDiscountCoherence(XDocument xml)
    {
        foreach (var d in Details(xml))
            (Math.Round(d.Cantidad * d.Precio, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero) - d.Descuento)
                .Should()
                .Be(d.PrecioTotal);
    }

    // ── Casos obligatorios ──────────────────────────────────────────────

    [Fact]
    public async Task Precio_2_4348_declara_base_2_43_IVA_0_37_total_2_80_en_factura_y_NC_total()
    {
        var invoice = AuthorizedInvoice(new LineSpec(1m, 2.4348m));
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var detail = Details(xml).Single();
        (detail.Precio, detail.Descuento, detail.PrecioTotal).Should().Be((2.4348m, 0m, 2.43m));
        detail.Impuestos.Should().ContainSingle(t => t.Codigo == "2" && t.Base == 2.43m && t.Valor == 0.37m);
        AssertSquares(xml, 2.80m, invoice: true);
        AssertInvoiceDiscountCoherence(xml);
        AssertRideMatches(xml, invoice: true);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m)));
        Details(nc).Single().Should().BeEquivalentTo(detail, "la NC total reproduce exactamente la factura");
        AssertSquares(nc, 2.80m, invoice: false);
        AssertRideMatches(nc, invoice: false);
    }

    [Fact]
    public async Task Dos_lineas_de_0_10_declaran_IVA_consolidado_0_03_en_factura_y_NC()
    {
        var invoice = AuthorizedInvoice(new LineSpec(1m, 0.10m), new LineSpec(1m, 0.10m));
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        Details(xml).Select(d => d.Impuestos.Single().Valor).Should().Equal(0.02m, 0.01m);
        Summary(xml).Should().ContainSingle(s => s.Valor == 0.03m && s.Base == 0.20m);
        AssertSquares(xml, 0.23m, invoice: true);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m), (1, 1m)));
        Summary(nc).Should().ContainSingle(s => s.Valor == 0.03m);
        AssertSquares(nc, 0.23m, invoice: false);
        AssertRideMatches(xml, invoice: true);
        AssertRideMatches(nc, invoice: false);
    }

    [Fact]
    public async Task Descuento_de_linea_declara_el_descuento_real_y_el_precio_total_neto()
    {
        var invoice = AuthorizedInvoice(new LineSpec(3m, 10m, DiscountPct: 10m));
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var detail = Details(xml).Single();
        (detail.Descuento, detail.PrecioTotal).Should().Be((3.00m, 27.00m));
        detail.Impuestos.Single().Should().Be(new DeclaredTax("2", "4", 15.00m, 27.00m, 4.05m));
        Dec(xml.Root!.Element("infoFactura")!, "totalSinImpuestos").Should().Be(27.00m, "RC-06: neto de descuento");
        Dec(xml.Root.Element("infoFactura")!, "totalDescuento").Should().Be(3.00m);
        AssertSquares(xml, 31.05m, invoice: true);
        AssertInvoiceDiscountCoherence(xml);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m)));
        var returned = Details(nc).Single();
        (returned.Descuento, returned.PrecioTotal).Should().Be((1.00m, 9.00m));
        AssertSquares(nc, 10.35m, invoice: false);
        AssertRideMatches(xml, invoice: true);
        AssertRideMatches(nc, invoice: false); // RIDE de NC: TOTAL DESCUENTO 1.00, antes 0.00 fijo
    }

    [Fact]
    public async Task Descuento_global_cuadra_en_factura_y_NC()
    {
        var invoice = AuthorizedInvoice(5m, new LineSpec(1m, 19.99m), new LineSpec(3m, 0.35m));
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        Details(xml).Select(d => (d.Descuento, d.PrecioTotal)).Should().Equal((1.00m, 18.99m), (0.05m, 1.00m));
        AssertSquares(xml, invoice.GrandTotal, invoice: true);
        AssertInvoiceDiscountCoherence(xml);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m), (1, 3m)));
        AssertSquares(nc, invoice.GrandTotal, invoice: false);
    }

    [Fact]
    public async Task Cantidad_fraccionaria_con_descuento_cuadra_en_factura_y_NC_parciales()
    {
        var invoice = AuthorizedInvoice(new LineSpec(2.5m, 1.99m, DiscountPct: 3.5m));
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var detail = Details(xml).Single();
        (detail.Cantidad, detail.Descuento, detail.PrecioTotal).Should().Be((2.5m, 0.18m, 4.80m));
        detail.Impuestos.Single().Valor.Should().Be(0.72m);
        AssertSquares(xml, 5.52m, invoice: true);
        AssertInvoiceDiscountCoherence(xml);

        var first = AuthorizedReturn(invoice, [], (0, 0.75m));
        var second = AuthorizedReturn(invoice, [first], (0, 1.75m));
        AssertSquares(await pipeline.CreditNoteXmlAsync(invoice, first), first.GrandTotal, invoice: false);
        AssertSquares(await pipeline.CreditNoteXmlAsync(invoice, second), second.GrandTotal, invoice: false);
        (first.GrandTotal + second.GrandTotal).Should().Be(5.52m);
    }

    [Fact]
    public async Task Tarifas_distintas_se_declaran_por_codigoPorcentaje()
    {
        var invoice = AuthorizedInvoice(
            new LineSpec(1m, 10m, "4", 15m),
            new LineSpec(1m, 10m, "5", 5m),
            new LineSpec(1m, 10m, "0", 0m)
        );

        var xml = await new Pipeline().InvoiceXmlAsync(invoice);

        Summary(xml)
            .Should()
            .BeEquivalentTo(new[] { ("2", "0", 10.00m, 0.00m), ("2", "4", 10.00m, 1.50m), ("2", "5", 10.00m, 0.50m) });
        AssertSquares(xml, 32.00m, invoice: true);
    }

    [Fact]
    public async Task ICE_porcentual_declara_la_base_del_IVA_con_ICE_RC_14()
    {
        var invoice = AuthorizedInvoice(
            new LineSpec(1m, 10m, Special: l => l.ApplyTaxes("4", 15m, "IVA 15%", "3031", 75m, "ICE"))
        );
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var taxes = Details(xml).Single().Impuestos;
        taxes.Should().ContainSingle(t => t.Codigo == "3" && t.Base == 10.00m && t.Valor == 7.50m);
        taxes.Should().ContainSingle(t => t.Codigo == "2" && t.Base == 17.50m && t.Valor == 2.63m);
        AssertSquares(xml, 20.13m, invoice: true);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m)));
        Details(nc).Single().Impuestos.Should().ContainSingle(t => t.Codigo == "2" && t.Base == 17.50m);
        AssertSquares(nc, 20.13m, invoice: false);
        AssertRideMatches(xml, invoice: true);
        AssertRideMatches(nc, invoice: false);
    }

    [Fact]
    public async Task ICE_especifico_declara_su_valor_unitario_y_la_base_del_IVA_con_ICE()
    {
        var invoice = AuthorizedInvoice(
            new LineSpec(
                3m,
                5m,
                Special: l => l.ApplyTaxes("4", 15m, "IVA 15%", "3053", 0m, "ICE", SriTaxCalculationType.Specific, 0.16m)
            )
        );
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var taxes = Details(xml).Single().Impuestos;
        taxes.Should().ContainSingle(t => t.Codigo == "3" && t.Tarifa == 0.16m && t.Base == 15.00m && t.Valor == 0.48m);
        taxes.Should().ContainSingle(t => t.Codigo == "2" && t.Base == 15.48m && t.Valor == 2.32m);
        AssertSquares(xml, 17.80m, invoice: true);

        var first = AuthorizedReturn(invoice, [], (0, 2m));
        var second = AuthorizedReturn(invoice, [first], (0, 1m));
        AssertSquares(await pipeline.CreditNoteXmlAsync(invoice, first), first.GrandTotal, invoice: false);
        AssertSquares(await pipeline.CreditNoteXmlAsync(invoice, second), second.GrandTotal, invoice: false);
        (first.TotalIce + second.TotalIce).Should().Be(0.48m);
    }

    [Fact]
    public async Task IRBPNR_declara_como_base_las_unidades_de_la_operacion_original_RC_13()
    {
        // 2 cajas × 6 unidades = 12 botellas; IRBPNR 0.02 por botella = 0.24. El IVA no incluye IRBPNR.
        var invoice = AuthorizedInvoice(
            new LineSpec(
                2m,
                6m,
                ConversionFactor: 6m,
                Special: l => l.ApplyIrbpnr("5001", "IRBPNR", SriTaxCalculationType.Specific, 0.02m)
            )
        );
        var pipeline = new Pipeline();

        var xml = await pipeline.InvoiceXmlAsync(invoice);
        var taxes = Details(xml).Single().Impuestos;
        taxes.Should().ContainSingle(t => t.Codigo == "5" && t.Tarifa == 0.02m && t.Base == 12.00m && t.Valor == 0.24m);
        taxes.Should().ContainSingle(t => t.Codigo == "2" && t.Base == 12.00m && t.Valor == 1.80m);
        AssertSquares(xml, 14.04m, invoice: true);

        var nc = await pipeline.CreditNoteXmlAsync(invoice, AuthorizedReturn(invoice, [], (0, 1m)));
        Details(nc).Single().Impuestos.Should().ContainSingle(t => t.Codigo == "5" && t.Base == 6.00m && t.Valor == 0.12m);
        AssertSquares(nc, 7.02m, invoice: false);
        AssertRideMatches(xml, invoice: true);
        AssertRideMatches(nc, invoice: false);
    }

    [Theory]
    [InlineData("0.333333", "1.15", "0.33|0.34|0.33")]
    [InlineData("0.335", "1.16", "0.34|0.34|0.33")]
    public async Task NC_parciales_sucesivas_liquidan_exactamente_la_factura(
        string unitPrice,
        string total,
        string bases
    )
    {
        var invoiceTotal = decimal.Parse(total, CultureInfo.InvariantCulture);
        var expectedBases = bases.Split('|').Select(b => decimal.Parse(b, CultureInfo.InvariantCulture));
        var invoice = AuthorizedInvoice(new LineSpec(3m, decimal.Parse(unitPrice, CultureInfo.InvariantCulture)));
        var pipeline = new Pipeline();
        AssertSquares(await pipeline.InvoiceXmlAsync(invoice), invoiceTotal, invoice: true);

        var returns = new List<SalesReturn>();
        var declared = new List<DeclaredDetail>();
        for (var i = 0; i < 3; i++)
        {
            var nc = AuthorizedReturn(invoice, returns, (0, 1m));
            returns.Add(nc);
            var xml = await pipeline.CreditNoteXmlAsync(invoice, nc);
            AssertSquares(xml, nc.GrandTotal, invoice: false);
            AssertRideMatches(xml, invoice: false);
            declared.Add(Details(xml).Single());
        }

        declared.Select(d => d.PrecioTotal).Should().Equal(expectedBases);
        declared.Should().OnlyContain(d => d.Precio == invoice.Lines[0].UnitPrice, "el precio unitario original se conserva");
        declared.Should().OnlyContain(d => d.Descuento == 0m, "sin descuentos ficticios");
        returns.Sum(r => r.GrandTotal).Should().Be(invoiceTotal);
    }

    [Fact]
    public async Task NC_parcial_documenta_la_diferencia_con_cantidad_por_precio_independiente_N5()
    {
        var invoice = AuthorizedInvoice(new LineSpec(3m, 0.333333m));
        var first = AuthorizedReturn(invoice, [], (0, 1m));
        var second = AuthorizedReturn(invoice, [first], (0, 1m));

        var detail = Details(await new Pipeline().CreditNoteXmlAsync(invoice, second)).Single();

        // r2(1 × 0.333333) − 0 = 0.33, pero la NC declara 0.34: asignación del saldo (ADR-053 §15).
        Math.Round(detail.Cantidad * detail.Precio, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero).Should().Be(0.33m);
        detail.PrecioTotal.Should().Be(0.34m);
    }

    // ── Documentos históricos ───────────────────────────────────────────

    [Fact]
    public async Task Factura_historica_declara_sus_importes_persistidos_sin_recalcular()
    {
        // Fixture controlado: importes del cálculo anterior (IVA por línea 0.02 + 0.02 = 0.04)
        // persistidos antes de emitir. El XML los declara tal cual; nunca recalcula 0.03.
        var invoice = SalesInvoice.CreateDraft(
            TenantId, CompanyId, BranchId, CustomerId,
            CustomerSnapshot.Create("Cliente XML", "1710034065", "05"),
            invoiceNumber: "001-001-000000124",
            issueDate: new DateOnly(2026, 11, 1),
            createdBy: UserId,
            paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(),
            sriPaymentMethodCode: "01",
            emissionPointId: EmissionPointId,
            emissionType: EmissionType.Electronic
        );
        var lines = Enumerable.Range(1, 2)
            .Select(i =>
            {
                var line = SalesInvoiceDetail.Create(invoice.Id, TenantId, $"Producto {i}", 1m, 0.10m, "4", "UNIT", snapshotSku: $"SKU-{i}");
                line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
                return line;
            })
            .ToList();
        invoice.ReplaceLines(lines, SalesTestFiscalScale.Maximum, UserId);
        foreach (var line in invoice.Lines)
        {
            var vat = line.Taxes.Single();
            typeof(SalesInvoiceDetailTax).GetProperty(nameof(SalesInvoiceDetailTax.TaxAmount))!.SetValue(vat, 0.02m);
            typeof(SalesInvoiceDetail).GetProperty(nameof(SalesInvoiceDetail.VatAmount))!.SetValue(line, 0.02m);
        }
        invoice.ReplacePayments(
            [SalesInvoicePayment.Create(invoice.Id, TenantId, Guid.NewGuid(), "01", "Efectivo", 0.24m)],
            UserId
        );
        invoice.Authorize(UserId);

        var xml = await new Pipeline().InvoiceXmlAsync(invoice);

        Details(xml).Select(d => d.Impuestos.Single().Valor).Should().Equal(0.02m, 0.02m);
        Summary(xml).Should().ContainSingle(s => s.Valor == 0.04m);
        AssertSquares(xml, 0.24m, invoice: true);
    }

    [Fact]
    public async Task Importe_exacto_persistido_se_declara_por_la_proyeccion_sin_alterarlo()
    {
        // ADR-053: una línea persiste importes exactos (aquí un descuento de 6 decimales); lo declarado
        // es la proyección del documento, que debe cuadrar con los totales autorizados persistidos.
        var invoice = AuthorizedInvoice(new LineSpec(3m, 10m));
        typeof(SalesInvoiceDetail)
            .GetProperty(nameof(SalesInvoiceDetail.DiscountAmount))!
            .SetValue(invoice.Lines[0], 0.004567m);

        var data = await new Pipeline().InvoiceDataAsync(invoice);

        data.IsSuccess.Should().BeTrue();
        var detail = data.Value!.Details.Single();
        (detail.Discount, detail.PriceTotalWithoutTax).Should().Be((0.00m, 30.00m), "r2(Σ bruto exacto 30.004567) − base declarada");
        invoice.Lines[0].DiscountAmount.Should().Be(0.004567m, "la proyección no modifica el importe exacto persistido");
    }

    // ── SALES-RETURN-CUSTOMER-ADVANCE-01 (B04): anticipos aplicados en el XML oficial ─────────

    /// <summary>
    /// Factura autorizada (IVA 15 %) que aplica un anticipo con la forma de pago SRI congelada
    /// <paramref name="advanceCode"/>. <paramref name="advance"/> null = todo el total; la deuda
    /// comercial (método Crédito con cuota a 30 días) es el restante.
    /// </summary>
    private static SalesInvoice AdvanceInvoice(
        decimal unitPrice,
        decimal? advance,
        decimal cash,
        string advanceCode,
        PaymentMethod? creditMethod = null,
        PaymentMethod? cashMethod = null
    )
    {
        var invoice = SalesInvoice.CreateDraft(
            TenantId, CompanyId, BranchId, CustomerId,
            CustomerSnapshot.Create("Cliente XML", "1710034065", "05"),
            invoiceNumber: "001-001-000000124", issueDate: new DateOnly(2026, 12, 1), createdBy: UserId,
            paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), creditMethod is null ? "Contado" : "Crédito", 1, creditMethod is null ? 0 : 30),
            cashSessionId: Guid.NewGuid(), sriPaymentMethodCode: "01", emissionPointId: EmissionPointId,
            emissionType: EmissionType.Electronic);
        var line = SalesInvoiceDetail.Create(invoice.Id, TenantId, "Producto 1", 1m, unitPrice, "4", "UNIT", snapshotSku: "SKU-1");
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        invoice.ReplaceLines([line], SalesTestFiscalScale.Maximum, UserId);

        var advanced = advance ?? invoice.GrandTotal;
        var credit = invoice.GrandTotal - advanced - cash;
        var payments = new List<SalesInvoicePayment>();
        if (cash > 0m)
            payments.Add(cashMethod is null
                ? SalesInvoicePayment.Create(invoice.Id, TenantId, Guid.NewGuid(), "01", "Efectivo", cash)
                : SalesInvoicePayment.Create(invoice.Id, TenantId, cashMethod.Id, cashMethod.Code, cashMethod.Name, cash));
        if (credit > 0m)
        {
            payments.Add(SalesInvoicePayment.Create(invoice.Id, TenantId, creditMethod!.Id, creditMethod.Code, creditMethod.Name, credit));
            invoice.ReplacePaymentSchedule([(1, invoice.IssueDate.AddDays(30), credit, null)], credit);
        }
        invoice.ReplacePayments(payments, UserId);
        invoice.ReplaceAdvanceApplications([(Guid.NewGuid(), advanced)], UserId);
        invoice.Authorize(UserId, cash, advanceSriPaymentMethodCode: advanceCode);
        return invoice;
    }

    private static List<(string FormaPago, decimal Total, string? Plazo)> XmlPayments(XDocument xml) =>
        xml.Root!.Element("infoFactura")!.Element("pagos")!.Elements("pago")
            .Select(p => (
                p.Element("formaPago")!.Value,
                decimal.Parse(p.Element("total")!.Value, CultureInfo.InvariantCulture),
                p.Element("plazo")?.Value))
            .ToList();

    [Fact]
    public async Task B04_XML_de_factura_cubierta_totalmente_con_anticipos_declara_solo_el_anticipo()
    {
        var invoice = AdvanceInvoice(100m, advance: null, cash: 0m, advanceCode: "19");

        var xml = await new Pipeline().InvoiceXmlAsync(invoice);

        var payments = XmlPayments(xml);
        payments.Should().ContainSingle().Which.Should().Be(("19", 115m, (string?)null));
        AssertSquares(xml, 115m, invoice: true);
        payments.Sum(p => p.Total).Should().Be(invoice.GrandTotal);
    }

    [Fact]
    public async Task B04_XML_con_anticipo_cobro_y_credito_declara_cada_forma_y_plazo_solo_para_la_deuda()
    {
        var credit = PaymentMethod.Create(TenantId, "CRED", "Crédito", false, true, 2, UserId, sriPaymentMethodCode: "20");
        var cashMethod = PaymentMethod.Create(TenantId, "EFE", "Efectivo", false, false, 1, UserId, sriPaymentMethodCode: "01");
        var invoice = AdvanceInvoice(100m, advance: 50m, cash: 30m, advanceCode: "19", creditMethod: credit, cashMethod: cashMethod);

        var xml = await new Pipeline().WithPaymentMethods(credit, cashMethod).InvoiceXmlAsync(invoice);

        var payments = XmlPayments(xml);
        payments.Should().Contain(("01", 30m, (string?)null));
        payments.Should().Contain(("19", 50m, (string?)null));
        payments.Where(p => p.Plazo is not null).Should().ContainSingle()
            .Which.Should().Be(("20", 35m, "30"), "el plazo se proyecta solo sobre la deuda comercial real");
        AssertSquares(xml, 115m, invoice: true);
        payments.Sum(p => p.Total).Should().Be(invoice.GrandTotal);
    }

    [Fact]
    public async Task B04_XML_conserva_el_codigo_historico_de_anticipos_aunque_cambie_la_configuracion()
    {
        // La factura congeló "19" al confirmarse; después la empresa configura "20" (vigente y activo
        // para futuras confirmaciones). Regenerar el comprobante (reintento) sigue declarando "19".
        var invoice = AdvanceInvoice(100m, advance: null, cash: 0m, advanceCode: "19");
        var settings = new Mock<IOrgConfigResolver>();
        settings.Setup(r => r.GetValueAsync(OrgScope.Company, CompanyId,
                OrgSettingKeys.Sales.CustomerAdvanceSriPaymentMethodCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync("20");
        var catalog = new Mock<ERP.Domain.Modules.SriCatalogs.Interfaces.ISriCatalogLookupRepository>();
        catalog.Setup(r => r.PaymentMethodCodeExistsActiveAsync("20", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var advances = ERP.Application.Tests.TestSupport.SalesCustomerAdvanceTestDoubles.With(
            Mock.Of<ERP.Domain.Modules.Finance.Interfaces.ICustomerAdvanceRepository>(), settings.Object, catalog.Object);
        var nextInvoice = AdvanceDraft(100m);
        (await advances.ResolveSriPaymentMethodCodeAsync(nextInvoice, CancellationToken.None)).Code
            .Should().Be("20", "la configuración nueva rige las confirmaciones futuras");

        var pipeline = new Pipeline();
        var first = await pipeline.InvoiceXmlAsync(invoice);
        var regenerated = await pipeline.InvoiceXmlAsync(invoice);

        XmlPayments(first).Single().FormaPago.Should().Be("19");
        XmlPayments(regenerated).Single().FormaPago.Should().Be("19");
        invoice.AdvanceSriPaymentMethodCode.Should().Be("19");
    }

    /// <summary>Borrador electrónico con un anticipo seleccionado (aún sin confirmar).</summary>
    private static SalesInvoice AdvanceDraft(decimal unitPrice)
    {
        var draft = SalesInvoice.CreateDraft(
            TenantId, CompanyId, BranchId, CustomerId,
            CustomerSnapshot.Create("Cliente XML", "1710034065", "05"),
            invoiceNumber: "DRAFT-B04", issueDate: new DateOnly(2026, 12, 2), createdBy: UserId,
            paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            cashSessionId: Guid.NewGuid(), emissionPointId: EmissionPointId, emissionType: EmissionType.Electronic);
        var line = SalesInvoiceDetail.Create(draft.Id, TenantId, "Producto 1", 1m, unitPrice, "4", "UNIT", snapshotSku: "SKU-1");
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        draft.ReplaceLines([line], SalesTestFiscalScale.Maximum, UserId);
        draft.ReplaceAdvanceApplications([(Guid.NewGuid(), draft.GrandTotal)], UserId);
        return draft;
    }

    [Theory]
    [InlineData(299)]
    [InlineData(300)]
    public async Task El_XML_declara_la_descripcion_extensa_completa_y_el_SKU_en_codigoPrincipal(int length)
    {
        const string sku = "SKU-NOMBRE-EXTENSO-000025";
        var description = string.Concat(Enumerable.Repeat("Ñandú café ", 30))[..(length - 1)] + "Z";
        var invoice = AuthorizedInvoice(new LineSpec(1m, 10m, Description: description, Sku: sku));

        var detail = (await new Pipeline().InvoiceXmlAsync(invoice)).Descendants("detalle").Single();

        detail.Element("descripcion")!.Value.Should().Be(description);
        detail.Element("codigoPrincipal")!.Value.Should().Be(sku);
    }
}
